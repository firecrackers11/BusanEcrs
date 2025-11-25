using SpeedPlayer.Core.Events;

namespace SpeedPlayer.Core.Models;

/// <summary>
/// 전체 시스템 상태 정보
/// </summary>
public class SystemState
{
    public SystemMode CurrentMode { get; set; }
    public DateTime LastModeChangeAt { get; set; }
    public Dictionary<int, ChannelStatusInfo> Channels { get; set; } = new();
    public bool IsRecording { get; set; }
    public DateTime Timestamp { get; set; }

    public SystemState()
    {
        Timestamp = DateTime.UtcNow;
    }
}

/// <summary>
/// 개별 채널 상태 정보
/// </summary>
public class ChannelStatusInfo
{
    public int ChannelNumber { get; set; }
    public ChannelState PlaybackState { get; set; }
    public ChannelEnabledState EnabledState { get; set; }
    public ChannelSelectionState SelectionState { get; set; }
    public string? CurrentSourceId { get; set; }
    public TimeSpan? CurrentPosition { get; set; }
    public double PlaybackSpeed { get; set; } = 1.0;
}