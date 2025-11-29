using SpeedPlayer.Core.Models;
using SpeedPlayer.Shared.Models;

namespace SpeedPlayer.Core.Interfaces;

public interface IUiSink
{
    void OnState(AppStateSnapshot state); // Replace with your real SystemState if you want strong typing
    void OnCommandResult(ControlCommand cmd, ControlResult result);
}
