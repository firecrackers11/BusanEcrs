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