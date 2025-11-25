namespace SpeedPlayer.Core.Events;

public class ControllerCommandEventArgs : EventArgs
{
    public ControllerCommand Command { get; }
    public int? ChannelNumber { get; }
    public byte[] RawData { get; }

    public ControllerCommandEventArgs(
        ControllerCommand command,
        byte[] rawData,
        int? channelNumber = null)
    {
        Command = command;
        RawData = rawData;
        ChannelNumber = channelNumber;
    }
}

public enum ControllerCommand
{
    RecordStart,
    RecordStop,
    Play,
    Stop,
    Pause,
    FastForward,
    Rewind,
    MarkIn,
    MarkOut,
    GotoMarkIn,
    GotoMarkOut,
    Emergency
}