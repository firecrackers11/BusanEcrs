using SpeedPlayer.Core.Models;
using SpeedPlayer.Pipeline;
using System.Collections.Generic;

namespace SpeedPlayer.Hardware.Controller.Serial;

public sealed class PanelInputAdapter
{
    private readonly StxEtxSerialLink _link;
    private readonly CommandDrivenCore _core;

    public PanelInputAdapter(StxEtxSerialLink link, CommandDrivenCore core)
    {
        _link = link;
        _core = core;

        _link.PayloadReceived += OnIo;
    }

    private void OnIo(byte io)
    {
        // 공용 해석기 사용
        var cmd = DvrProtocolInterpreter.Translate(io);

        if (cmd != null)
        {
            // Sender만 Panel로 표시해서 전송
            _core.Enqueue(cmd with { SenderId = "Panel" });
        }
    }
}