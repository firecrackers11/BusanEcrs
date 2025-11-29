using SpeedPlayer.Core.Models;
using SpeedPlayer.Shared.Models;

namespace SpeedPlayer.Pipeline;

/// <summary>
/// The place where you call your real Player / MultiPlayerController / VideoChannel.
/// CommandDrivenCore remains small and deterministic.
/// </summary>
public interface ICoreBackend
{
    SystemState GetState(); // replace with SystemState for strong typing
    ControlResult CanExecute(ControlCommand cmd, SystemState state);
    Task Execute(ControlCommand cmd);
    void RegisterChannel(ChannelStatus channel);
}
