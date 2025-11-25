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
    private ChannelSourceType _currentSourceType = ChannelSourceType.File;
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

        // 기본 소스 설정
        _activeSource = LiveSource;

        _cts = new CancellationTokenSource();
    }

    public void StartOutput()
    {
        string baseDir = AppContext.BaseDirectory;
        string fullPath = Path.Combine(baseDir, "50.mp4");

        //FilePlayer.LoadFile(fullPath); // 테스트용 파일 로드
        //FilePlayer.Play();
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
        // 초기 버퍼링
        int prerollCount = 2;
        for (int i = 0; i < prerollCount; i++)
        {
            var frame = _activeSource.GetNextFrame();
            if (frame != null)
            {
                // 아직 Playback을 Start하지 않았으므로, 시간은 흐르지 않음.
                // ScheduleVideoFrame만 호출되어 덱링크 내부 큐에 쌓임.
                await _sdiOutput.OutputFrameAsync(frame, token);
            }
        }

        // 2. 버퍼가 찼으니 이제 하드웨어 시계 시작! (이 시점부터 20ms 카운트다운 시작)
        ((DeckLinkVideoOutput)_sdiOutput).StartPlayback();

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
                // 2. 덱링크로 전송 시도
                // (ImageFrame -> VideoFrame 변환이 필요하다면 여기서 수행)
                while (true)
                {
                    bool success = await _sdiOutput.OutputFrameAsync(frame, token);

                    if (success)
                    {
                        break;
                    }
                    await Task.Delay(1, token);
                }

                await Task.Delay(1, token);

                _activeSource.ReturnFrame(frame);
            }
            else
            {
                // 프레임이 없으면 잠시 대기
                await Task.Delay(1, token);
            }
        }
    }

    private async Task BufferFramesAsync(int maxBufferCount, CancellationToken token)
    {
        int minBufferFrames = maxBufferCount;
        _logger.LogInformation("Channel {Channel}: Buffering frames...", ChannelId);

        while (_activeSource.BufferdFramesCount < minBufferFrames && !token.IsCancellationRequested)
        {
            await Task.Delay(10, token);
        }

        _logger.LogInformation("Channel {Channel}: Buffering complete ({Count} frames)",
            ChannelId, _activeSource.BufferdFramesCount);
    }
}