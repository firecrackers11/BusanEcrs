using SpeedPlayer.Core.Events;
using SpeedPlayer.Core.Models;

namespace SpeedPlayer.Core.Interfaces;

public interface IModeManager
{
    SystemMode CurrentMode { get; }

    Task ChangeModeAsync(SystemMode newMode, CancellationToken cancellationToken = default);

    event EventHandler<ModeChangedEventArgs>? ModeChanged;
}