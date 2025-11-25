namespace SpeedPlayer.Core.Events;

public class ChannelEnabledStateChangedEventArgs : EventArgs
{
    public int ChannelNumber { get; }
    public ChannelEnabledState OldState { get; }
    public ChannelEnabledState NewState { get; }
    public string? Reason { get; }
    public DateTime ChangedAt { get; }

    public ChannelEnabledStateChangedEventArgs(
        int channelNumber,
        ChannelEnabledState oldState,
        ChannelEnabledState newState,
        string? reason = null)
    {
        ChannelNumber = channelNumber;
        OldState = oldState;
        NewState = newState;
        Reason = reason;
        ChangedAt = DateTime.UtcNow;
    }
}