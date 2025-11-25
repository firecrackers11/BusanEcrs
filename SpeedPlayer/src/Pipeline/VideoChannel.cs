using SpeedPlayer.Core.Interfaces;
using SpeedPlayer.Core.Models;
using SpeedPlayer.Hardware.VideoSources.Ndi;
using SpeedPlayer.Hardware.VideoSources.Files;
using System;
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
public class VideoChannel : IVideoSource, IDisposable
{
    public int ChannelId { get; }

    // --- 소유한 컴포넌트들 ---
    public VideoFilePlayer FilePlayer { get; }
    public NdiReceiver LiveSource { get; }
    private readonly IVideoOutput _sdiOutput; // 가상의 SDI 출력 클래스

    // --- 상태 ---
    private ChannelSourceType _currentSourceType = ChannelSourceType.File;
    private IVideoSource _activeSource;

    public VideoChannel(ILogger<VideoChannel> logger,
        int id, VideoFilePlayer player, NdiReceiver ndi, IVideoOutput sdiOutput)
    {
        ChannelId = id;
        FilePlayer = player;
        LiveSource = ndi;
        _sdiOutput = sdiOutput;

        // 기본 소스 설정
        _activeSource = LiveSource;

        // *** 핵심 연결 ***
        // SDI 카드는 '이 채널(this)'을 소스로 바라봅니다.
        // SDI 카드가 GetNextFrame()을 호출하면 -> Channel.GetNextFrame()이 호출되고
        // -> 내부적으로 _activeSource.GetNextFrame()이 호출됩니다.
        _sdiOutput.SetSource(this);
    }

    // --- 출력 시작/정지 ---
    public void StartOutput()
    {
        _sdiOutput.InitializeAsync();
    }

    public void StopOutput()
    {
        _sdiOutput.StopAsync();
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

    // --- IVideoSource 구현 (SDI 카드가 호출함) ---
    public ImageFrame? GetNextFrame()
    {
        // 현재 활성화된 소스에서 프레임을 가져와서 SDI로 전달
        return _activeSource.GetNextFrame();
    }

    public void ReturnFrame(ImageFrame frame)
    {
        _activeSource.ReturnFrame(frame);
    }

    public void Dispose()
    {
        StopOutput();
        FilePlayer.Dispose();
        LiveSource.Dispose();
        // _sdiOutput.Dispose(); // SDI 카드도 해제
    }
}