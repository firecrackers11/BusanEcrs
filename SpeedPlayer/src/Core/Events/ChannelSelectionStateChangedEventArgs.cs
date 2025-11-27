namespace SpeedPlayer.Core.Events;

public class ChannelSelectionStateChangedEventArgs : EventArgs
{
    public int ChannelNumber { get; }
    public bool OldState { get; }
    public bool NewState { get; }
    public DateTime ChangedAt { get; }

    public ChannelSelectionStateChangedEventArgs(
        int channelNumber,
        bool oldState,
        bool newState)
    {
        ChannelNumber = channelNumber;
        OldState = oldState;
        NewState = newState;
        ChangedAt = DateTime.UtcNow;
    }
}