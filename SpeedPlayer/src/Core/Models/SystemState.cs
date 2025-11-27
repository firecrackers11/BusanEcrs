using SpeedPlayer.Core.Events;

namespace SpeedPlayer.Core.Models;

/// <summary>
/// 전체 시스템 상태 정보
/// </summary>
public class SystemState
{
    public SystemMode CurrentMode { get; set; }
    public DateTime LastModeChangeAt { get; set; }
    public Dictionary<int, ChannelStatus> Channels { get; set; } = new();
    public bool IsRecording { get; set; }
    public DateTime Timestamp { get; set; }

    public SystemState()
    {
        Timestamp = DateTime.UtcNow;
    }
}