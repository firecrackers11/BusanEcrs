using SpeedPlayer.Core.Models;
using SpeedPlayer.Pipeline;

namespace SpeedPlayer.Network.Gui;

/// <summary>
/// Your Avalonia button/shortcut handlers call this.
/// </summary>
public sealed class GuiInputAdapter
{
    private readonly CommandDrivenCore _core;
    public GuiInputAdapter(CommandDrivenCore core) => _core = core;

    public void Send(ControlCommandId id, int value = 0, int channel = -1)
        => _core.Enqueue(new ControlCommand(id, channel, value, SenderId: "Gui"));
}
