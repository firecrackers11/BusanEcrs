namespace SpeedPlayer.Core.Events;

public class ChannelEnabledStateChangedEventArgs : EventArgs
{
    public int ChannelNumber { get; }
    public bool OldState { get; }
    public bool NewState { get; }
    public string? Reason { get; }
    public DateTime ChangedAt { get; }

    public ChannelEnabledStateChangedEventArgs(
        int channelNumber,
        bool oldState,
        bool newState,
        string? reason = null)
    {
        ChannelNumber = channelNumber;
        OldState = oldState;
        NewState = newState;
        Reason = reason;
        ChangedAt = DateTime.UtcNow;
    }
}