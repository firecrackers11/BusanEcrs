namespace SpeedPlayer.Core.Events;

public class ChannelStateChangedEventArgs : EventArgs
{
    public int ChannelNumber { get; }
    public ChannelState OldState { get; }
    public ChannelState NewState { get; }
    public DateTime ChangedAt { get; }

    public ChannelStateChangedEventArgs(
        int channelNumber,
        ChannelState oldState,
        ChannelState newState)
    {
        ChannelNumber = channelNumber;
        OldState = oldState;
        NewState = newState;
        ChangedAt = DateTime.UtcNow;
    }
}

/// <summary>
/// 채널의 재생/제어 상태
/// </summary>
public enum ChannelState
{
    Stopped,
    Playing,
    Paused,
    FastForward,
    Rewind,
    Seeking,
    Error
}

/// <summary>
/// 채널의 활성화/비활성화 상태
/// </summary>
public enum ChannelEnabledState
{
    /// <summary>
    /// 채널 완전 비활성 (하드웨어 초기화 안 함, 인코더 명령 안 보냄)
    /// </summary>
    Disabled,

    /// <summary>
    /// 채널 활성 (정상 동작)
    /// </summary>
    Enabled
}

/// <summary>
/// 채널의 선택 상태 (재생 제어 대상)
/// </summary>
public enum ChannelSelectionState
{
    /// <summary>
    /// 재생 제어 명령에 반응 안 함 (재생은 계속될 수 있음)
    /// </summary>
    Inactive,

    /// <summary>
    /// 재생 제어 명령에 반응함
    /// </summary>
    Active
}

/// <summary>
/// HW Controller 버튼 상태 변경 (GUI 동기화용)
/// </summary>
public class ControllerStateChangedEventArgs : EventArgs
{
    public int? ChannelNumber { get; }
    public ControllerCommand ActiveCommand { get; }
    public ControllerButtonState ButtonState { get; }

    public ControllerStateChangedEventArgs(
        ControllerCommand activeCommand,
        ControllerButtonState buttonState,
        int? channelNumber = null)
    {
        ChannelNumber = channelNumber;
        ActiveCommand = activeCommand;
        ButtonState = buttonState;
    }
}

public enum ControllerButtonState
{
    Pressed,    // LED On
    Released    // LED Off
}