namespace SpeedPlayer.Core.Events;

public class EncoderMessageReceivedEventArgs : EventArgs
{
    public int ChannelNumber { get; }
    public EncoderMessageType MessageType { get; }
    public string? Payload { get; }
    public DateTime Timestamp { get; }

    public EncoderMessageReceivedEventArgs(
        int channelNumber,
        EncoderMessageType messageType,
        string? payload = null)
    {
        ChannelNumber = channelNumber;
        MessageType = messageType;
        Payload = payload;
        Timestamp = DateTime.UtcNow;
    }
}

public enum EncoderMessageType
{
    RecordingStarted,
    RecordingStopped,
    RecordingError,
    GameStarted,
    GameEnded,
    StatusUpdate,
    Error
}