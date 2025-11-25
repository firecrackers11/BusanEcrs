using SpeedPlayer.Core.Events;

namespace SpeedPlayer.Core.Interfaces;

public interface IChannelPipeline : IDisposable
{
    int ChannelNumber { get; }

    /// <summary>
    /// 재생 상태 (Playing, Paused, Stopped 등)
    /// </summary>
    ChannelState PlaybackState { get; }

    /// <summary>
    /// 하드웨어 활성화 상태 (Disabled 시 초기화/인코더 명령 제외)
    /// </summary>
    ChannelEnabledState EnabledState { get; }

    /// <summary>
    /// 사용자 제어 대상 선택 상태 (Inactive 시 재생 명령 무시)
    /// </summary>
    ChannelSelectionState SelectionState { get; }

    /// <summary>
    /// 채널이 현재 제어 명령을 받을 수 있는지 (Enabled + Active)
    /// </summary>
    bool CanAcceptCommands { get; }

    // 기본 동작
    Task StartAsync(CancellationToken cancellationToken = default);
    Task StopAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Live ↔ Playback 모드 전환 시 소스 교체
    /// </summary>
    Task SwitchSourceAsync(IVideoSource newSource, CancellationToken cancellationToken = default);

    // 활성화 제어
    Task EnableAsync(CancellationToken cancellationToken = default);
    Task DisableAsync(CancellationToken cancellationToken = default);

    // 선택 제어
    void SetActive(bool isActive);

    // 재생 제어 (Active 채널만 반응)
    Task PlayAsync(CancellationToken cancellationToken = default);
    Task PauseAsync(CancellationToken cancellationToken = default);
    Task FastForwardAsync(double speed = 2.0, CancellationToken cancellationToken = default);
    Task RewindAsync(double speed = -2.0, CancellationToken cancellationToken = default);
    Task SeekAsync(TimeSpan position, CancellationToken cancellationToken = default);

    event EventHandler<ChannelStateChangedEventArgs>? StateChanged;
    event EventHandler<ChannelEnabledStateChangedEventArgs>? EnabledStateChanged;
    event EventHandler<ChannelSelectionStateChangedEventArgs>? SelectionStateChanged;
}