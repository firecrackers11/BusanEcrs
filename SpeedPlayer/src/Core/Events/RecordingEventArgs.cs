namespace SpeedPlayer.Core.Events;

/// <summary>
/// 녹화 시작/중지 등의 이벤트
/// </summary>
public class RecordingEventArgs : EventArgs
{
    public int ChannelNumber { get; }
    public RecordingEventType EventType { get; }
    public string? FilePath { get; }
    public TimeSpan? Duration { get; }

    public RecordingEventArgs(
        int channelNumber,
        RecordingEventType eventType,
        string? filePath = null,
        TimeSpan? duration = null)
    {
        ChannelNumber = channelNumber;
        EventType = eventType;
        FilePath = filePath;
        Duration = duration;
    }
}

public enum RecordingEventType
{
    Started,
    Stopped,
    Paused,
    Resumed,
    Error
}