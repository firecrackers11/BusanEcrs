using System;
using SpeedPlayer.Shared.Models;

namespace SpeedPlayerGui.Services;

/// <summary>
/// GUI 입력을 Host로 전송하는 어댑터
/// DvrProtocolInterpreter와 동일한 명령 체계 사용
/// </summary>
public sealed class GuiInputAdapter : IDisposable
{
    private readonly ControllerClient _client;

    public GuiInputAdapter(ControllerClient client)
    {
        _client = client;
    }

    /// <summary>
    /// 명령 전송 (DvrProtocolInterpreter와 호환)
    /// </summary>
    public void Send(ControlCommandId commandId, int intValue = 0)
    {
        var command = new ControlCommand(
            commandId: commandId,
            intValue: intValue,
            senderId: "Gui");

        _client.SendCommand(command);
    }

    /// <summary>
    /// GUI 전용 기능: Seek
    /// </summary>
    public void Seek(long frameNumber)
    {
        var command = new ControlCommand(
            commandId: ControlCommandId.Seek,
            intValue: (int)frameNumber,
            senderId: "Gui");

        _client.SendCommand(command);
    }

    /// <summary>
    /// GUI 전용 기능: Zoom
    /// </summary>
    public void Zoom(double zoomLevel)
    {
        var command = new ControlCommand(
            commandId: ControlCommandId.Zoom,
            intValue: (int)(zoomLevel * 100),
            senderId: "Gui");

        _client.SendCommand(command);
    }

    public void Dispose()
    {
        // ControllerClient는 외부에서 관리
    }
}