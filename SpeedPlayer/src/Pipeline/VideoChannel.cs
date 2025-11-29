using SpeedPlayer.Core.Interfaces;
using SpeedPlayer.Core.Models;
using SpeedPlayer.Hardware.VideoSources.Ndi;
using SpeedPlayer.Hardware.VideoSources.Files;
using System;
using SpeedPlayer.Core.Configuration;
using SpeedPlayer.Hardware.Output.Decklink;

namespace SpeedPlayer.Pipeline;

public enum ChannelSourceType
{
    File,
    Live
}

/// <summary>
/// 입력(File, NDI)과 출력(SDI)을 모두 소유하는 채널 클래스.
/// IVideoSource를 구현하여 SDI 카드가 이 채널을 통해 프레임을 당겨가도록(Pull) 함.
/// </summary>
public class VideoChannel : IDisposable
{
    public int ChannelId { get; }

    private readonly ILogger<VideoChannel> _logger;

    // --- 소유한 컴포넌트들 ---
    public ChannelProfile Profile { get; init; }
    public VideoFilePlayer FilePlayer { get; }
    public NdiReceiver LiveSource { get; }
    private readonly IVideoOutput _sdiOutput; // 가상의 SDI 출력 클래스
    private Task? _outputTask;
    private CancellationTokenSource? _cts;

    // --- 상태 ---
    private ChannelSourceType _currentSourceType = ChannelSourceType.Live;
    private IVideoSource _activeSource;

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

        // 기본 소스 설정
        _activeSource = LiveSource;

        _cts = new CancellationTokenSource();
    }

    public void StartOutput()
    {
        // string baseDir = AppContext.BaseDirectory;
        // string fullPath = Path.Combine(baseDir, "50.mp4");
        // FilePlayer.LoadFile(fullPath); // 테스트용 파일 로드
        // FilePlayer.Play();
        //_activeSource = FilePlayer;
        _activeSource = LiveSource;
        _outputTask = Task.Run(() => PlayoutLoopAsync(_cts.Token));

        _sdiOutput.InitializeAsync();
    }

    public void StopOutput()
    {
        _sdiOutput.StopAsync();

        if (_cts != null)
        {
            _cts.Cancel();
            _outputTask?.Wait();
            _cts.Dispose();
            _cts = null;
        }
    }

    // --- 스위칭 로직 ---
    public void SwitchToLive()
    {
        if (_currentSourceType != ChannelSourceType.Live)
        {
            _currentSourceType = ChannelSourceType.Live;
            _activeSource = LiveSource;
            // 필요하다면 FilePlayer.Pause() 등을 여기서 호출
        }
    }

    public void SwitchToFile()
    {
        if (_currentSourceType != ChannelSourceType.File)
        {
            _currentSourceType = ChannelSourceType.File;
            _activeSource = FilePlayer;
        }
    }

    public void Dispose()
    {
        StopOutput();
        FilePlayer.Dispose();
        LiveSource.Dispose();
        _sdiOutput.Dispose(); // SDI 카드도 해제
    }

    private async Task PlayoutLoopAsync(CancellationToken token)
    {
        while (!_activeSource.IsPlaybackReady)
        {
            await Task.Delay(10, token);
        }

        while (!token.IsCancellationRequested)
        {
            // 덱링크 내부 버퍼가 너무 꽉 차지 않았는지 확인 (Flow Control)
            // var buffered = await ((DeckLinkVideoOutput)_sdiOutput).GetBufferedFrameCountAsync();
            //
            // // 예를 들어 최대 10프레임까지 허용한다면
            // if (buffered > 2)
            // {
            //     await Task.Delay(1, token); // 소비될 때까지 대기
            //     continue;
            // }

            var frame = _activeSource.GetNextFrame();

            if (frame != null)
            {
                try
                {
                    // 2. 덱링크로 전송 시도
                    // (ImageFrame -> VideoFrame 변환이 필요하다면 여기서 수행)
                    while (!token.IsCancellationRequested)
                    {
                        var isBufferedBool = await _sdiOutput.IsBufferedFrameFullAsync();
                        if (isBufferedBool)
                        {
                            await Task.Delay(1, token);
                            continue;
                        };

                        bool success = await _sdiOutput.OutputFrameAsync(frame, token);

                        if (success)
                        {
                            await Task.Delay(1, token);
                            break;
                        }

                        await Task.Delay(1, token);
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "프레임 출력 중 오류 발생");
                }
                finally
                {
                    _activeSource.ReturnFrame(frame);
                }
            }
            else
            {
                // 프레임이 없으면 잠시 대기
                await Task.Delay(1, token);
            }
        }
    }
}