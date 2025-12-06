using SpeedPlayer.Core.Interfaces;
using SpeedPlayer.Core.Models;
using SpeedPlayer.Hardware.VideoSources.Ndi;
using SpeedPlayer.Hardware.VideoSources.Files;
using System;
using System.Threading.Channels; // 추가: 채널 사용
using SpeedPlayer.Core.Configuration;
using SpeedPlayer.Hardware.Output.Decklink;

namespace SpeedPlayer.Pipeline;

public enum ChannelSourceType
{
    File,
    Live
}

public class VideoChannel : IDisposable
{
    public int ChannelId { get; }

    private readonly ILogger<VideoChannel> _logger;

    public ChannelProfile Profile { get; init; }
    public VideoFilePlayer FilePlayer { get; }
    public NdiReceiver LiveSource { get; }
    private readonly IVideoOutput _sdiOutput;
    
    // --- Tasks ---
    private Task? _playoutTask;
    private Task? _decodingTask; // 추가: 디코딩 전용 태스크
    private CancellationTokenSource? _cts;

    // --- 상태 ---
    private ChannelSourceType _currentSourceType = ChannelSourceType.Live;
    private IVideoSource _activeSource;

    // --- 버퍼 (Channel) ---
    // 메모리 관리를 위해 최대 5~10 프레임 정도만 미리 디코딩하도록 제한 (Bounded)
    private Channel<ImageFrame> _frameBuffer; 
    // 주: object 대신 실제 프레임 타입(ImageFrame 등)을 사용하세요.

    public VideoChannel(ILogger<VideoChannel> logger,
        ChannelProfile channelProfile,
        int id, VideoFilePlayer player, NdiReceiver ndi, IVideoOutput sdiOutput)
    {
        _logger = logger;
        Profile = channelProfile;
        ChannelId = id;
        FilePlayer = player;
        LiveSource = ndi;
        _sdiOutput = sdiOutput;

        FilePlayer.PlayerId = id;
        LiveSource.ChannelId = id;

        _activeSource = LiveSource;
        _cts = new CancellationTokenSource();

        // 채널 생성 (Backpressure 적용: 5프레임 이상 쌓이면 디코딩 잠시 대기)
        _frameBuffer = Channel.CreateBounded<ImageFrame>(new BoundedChannelOptions(1)
        {
            FullMode = BoundedChannelFullMode.Wait,
            SingleReader = true,
            SingleWriter = true
        });
    }

    public void StartOutput()
    {
        _activeSource = LiveSource;

        // 두 개의 루프를 동시에 실행
        _decodingTask = Task.Run(() => DecodingLoopAsync(_cts.Token));
        _playoutTask = Task.Run(() => PlayoutLoopAsync(_cts.Token));

        _sdiOutput.InitializeAsync();
    }

    public void StopOutput()
    {
        if (_cts != null)
        {
            _cts.Cancel();
            // 두 태스크가 모두 끝날 때까지 대기
            Task.WaitAll(new[] { _playoutTask, _decodingTask }.Where(t => t != null).ToArray());
            
            _cts.Dispose();
            _cts = null;
        }
        
        _sdiOutput.StopAsync();
    }

    // --- 스위칭 로직 ---
    public void SwitchToLive()
    {
        if (_currentSourceType != ChannelSourceType.Live)
        {
            SwitchSource(ChannelSourceType.Live, LiveSource);
        }
    }

    public void SwitchToFile()
    {
        if (_currentSourceType != ChannelSourceType.File)
        {
            SwitchSource(ChannelSourceType.File, FilePlayer);
        }
    }

    private void SwitchSource(ChannelSourceType newType, IVideoSource newSource)
    {
        _currentSourceType = newType;
        _activeSource = newSource;
        
        // 중요: 소스가 바뀌면 기존 버퍼에 남아있던 이전 소스의 프레임을 비워야 함
        ClearBuffer(); 
    }

    private void ClearBuffer()
    {
        // 채널에 쌓인 데이터를 비우는 로직 (Reader로 빠르게 소비하여 버림)
        while (_frameBuffer.Reader.TryRead(out var frame))
        {
            // 필요 시 프레임 리소스 해제 (예: _activeSource.ReturnFrame(frame))
            if(frame is IDisposable d) d.Dispose();
        }
    }

    public void Dispose()
    {
        StopOutput();
        FilePlayer.Dispose();
        LiveSource.Dispose();
        _sdiOutput.Dispose();
    }

    // --- [생산자] 디코딩 루프: 미리미리 프레임을 만들어서 버퍼에 넣음 ---
    private async Task DecodingLoopAsync(CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            if (!_activeSource.IsPlaybackReady)
            {
                await Task.Delay(10, token);
                continue;
            }

            try
            {
                // 여기서 디코딩 수행 (시간이 걸려도 됨)
                var frame = _activeSource.GetNextFrame();

                if (frame != null)
                {
                    // 버퍼에 쓰기 (꽉 차있으면 여기서 대기함 - 자동 속도 조절)
                    await _frameBuffer.Writer.WriteAsync(frame, token);
                }
                else
                {
                    // 소스에서 프레임이 안 오면 잠깐 대기
                    await Task.Delay(1, token);
                }
            }
            catch (OperationCanceledException) { break; }
            catch (Exception ex)
            {
                _logger.LogError(ex, "디코딩 루프 오류");
            }
        }
    }

    // --- [소비자] 송출 루프: 버퍼에서 꺼내서 즉시 DeckLink로 전송 ---
    private async Task PlayoutLoopAsync(CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            try
            {
                // 버퍼에서 프레임 읽기 (비동기 대기)
                // 디코딩을 기다리는게 아니라, 이미 완료된 것을 가져옴
                var frame = await _frameBuffer.Reader.ReadAsync(token);

                // DeckLink 버퍼 체크 (Flow Control)
                // DeckLink 내부 버퍼가 꽉 찼다면 여기서 대기해야 함
                // (사용자가 주석 처리했던 코드 활용 권장)
                 // var buffered = await ((DeckLinkVideoOutput)_sdiOutput).GetBufferedFrameCountAsync();
                 // if (buffered > 5) { await Task.Delay(1); }

                bool success = false;
                while (!token.IsCancellationRequested && !success)
                {
                    // DeckLink로 전송 (Non-blocking 권장)
                    success = await _sdiOutput.OutputFrameAsync(frame, token);
                    if (!success) await Task.Delay(1, token);
                }
            }
            catch (OperationCanceledException) { break; }
            catch (Exception ex)
            {
                _logger.LogError(ex, "송출 루프 오류");
            }
        }
    }
}