namespace SpeedPlayer.Core.Events;

public class ChannelSelectionStateChangedEventArgs : EventArgs
{
    public int ChannelNumber { get; }
    public ChannelSelectionState OldState { get; }
    public ChannelSelectionState NewState { get; }
    public DateTime ChangedAt { get; }

    public ChannelSelectionStateChangedEventArgs(
        int channelNumber,
        ChannelSelectionState oldState,
        ChannelSelectionState newState)
    {
        ChannelNumber = channelNumber;
        OldState = oldState;
        NewState = newState;
        ChangedAt = DateTime.UtcNow;
    }
}