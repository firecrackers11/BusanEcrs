namespace SpeedPlayer.Core.Events;

/// <summary>
/// 실제 재생 상태 이벤트 (타임코드, 위치 정보 등)
/// </summary>
public class PlaybackEventArgs : EventArgs
{
    public int ChannelNumber { get; }
    public PlaybackEventType EventType { get; }
    public TimeSpan CurrentPosition { get; }
    public TimeSpan? TotalDuration { get; }
    public int CurrentFrame { get; }
    
    /// <summary>
    /// 재생 속도 (1.0 = 정상, 2.0 = 2배속, 0.5 = 0.5배속, -1.0 = 역재생)
    /// </summary>
    public double Speed { get; }

    public PlaybackEventArgs(
        int channelNumber, 
        PlaybackEventType eventType, 
        TimeSpan currentPosition,
        int currentFrame,
        double speed = 1.0,
        TimeSpan? totalDuration = null)
    {
        ChannelNumber = channelNumber;
        EventType = eventType;
        CurrentPosition = currentPosition;
        CurrentFrame = currentFrame;
        Speed = speed;
        TotalDuration = totalDuration;
    }
}

public enum PlaybackEventType
{
    Started,
    Stopped,
    Paused,
    Resumed,
    PositionChanged,   // 타임코드 업데이트용
    Seeked,            
    EndOfFile,
    Error
}