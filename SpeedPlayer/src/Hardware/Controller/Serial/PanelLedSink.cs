using SpeedPlayer.Core.Interfaces;
using SpeedPlayer.Core.Models;
using SpeedPlayer.Shared.Models;

namespace SpeedPlayer.Hardware.Controller.Serial;

public sealed class PanelLedSink : IUiSink
{
    private readonly StxEtxSerialLink _link;
    private readonly Func<object, byte> _stateToLed;

    public PanelLedSink(StxEtxSerialLink link, Func<object, byte> stateToLed)
    {
        _link = link;
        _stateToLed = stateToLed;
    }

    public void OnState(AppStateSnapshot state)
    {
        byte led = _stateToLed(state);
        _link.SendPayload(led);
    }

    public void OnCommandResult(ControlCommand cmd, ControlResult result)
    {
        // Optional: on reject, blink error LED (if your Arduino supports it)
        // if (!result.Accepted) _link.SendPayload(ERR_LED);
    }
}
