using SpeedPlayer.Core.Models;

namespace SpeedPlayer.Core.Events;

public class ModeChangedEventArgs : EventArgs
{
    public SystemMode OldMode { get; }
    public SystemMode NewMode { get; }
    public DateTime ChangedAt { get; }

    public ModeChangedEventArgs(SystemMode oldMode, SystemMode newMode)
    {
        OldMode = oldMode;
        NewMode = newMode;
        ChangedAt = DateTime.UtcNow;
    }
}