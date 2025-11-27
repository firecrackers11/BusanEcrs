using SpeedPlayer.Core.Models;
using SpeedPlayer.Pipeline;
using System.Collections.Generic;

namespace SpeedPlayer.Hardware.Controller.Serial;

public sealed class PanelInputAdapter
{
    private readonly StxEtxSerialLink _link;
    private readonly CommandDrivenCore _core;

    // Dictionary는 이제 특수한 경우나 단순 매핑 보조용으로만 씁니다.
    // 복잡한 로직은 OnIo 메서드 내부로 이동했습니다.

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

        if (cmd.HasValue)
        {
            // Sender만 Panel로 표시해서 전송
            _core.Enqueue(cmd.Value with { SenderId = "Panel" });
        }
    }
}