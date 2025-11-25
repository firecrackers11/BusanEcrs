namespace SpeedPlayer.Core.Models;

public class FrameMetadata
{
    public TimeSpan Timecode { get; set; }
    public int FrameNumber { get; set; }
    public TimeSpan? MarkIn { get; set; }
    public TimeSpan? MarkOut { get; set; }
    // 필요한 다른 메타데이터 필드들...
}