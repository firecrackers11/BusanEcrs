namespace SpeedPlayer.Core.Events;

public class VideoSourceStateChangedEventArgs : EventArgs
{
    public string SourceId { get; }
    public VideoSourceState OldState { get; }
    public VideoSourceState NewState { get; }
    public string? ErrorMessage { get; }

    public VideoSourceStateChangedEventArgs(
        string sourceId,
        VideoSourceState oldState,
        VideoSourceState newState,
        string? errorMessage = null)
    {
        SourceId = sourceId;
        OldState = oldState;
        NewState = newState;
        ErrorMessage = errorMessage;
    }
}

public enum VideoSourceState
{
    Disconnected,
    Connecting,
    Connected,
    Streaming,
    Paused,
    Error
}