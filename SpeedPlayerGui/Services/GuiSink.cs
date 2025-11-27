using System;
using Avalonia.Threading;
using SpeedPlayer.Shared.Models;

namespace SpeedPlayerGui.Services;

/// <summary>
/// Host로부터 상태 업데이트를 받아서 ViewModel에 전달
/// </summary>
public sealed class GuiSink
{
    public event Action<AppStateSnapshot>? StateReceived;
    public AppStateSnapshot? LatestState { get; private set; }

    /// <summary>
    /// 상태 업데이트 수신 (gRPC 스트림에서 호출)
    /// </summary>
    public void OnState(AppStateSnapshot state)
    {
        LatestState = state;

        // UI 스레드에서 이벤트 발생
        Dispatcher.UIThread.Post(() =>
        {
            StateReceived?.Invoke(state);
        });
    }

    /// <summary>
    /// 명령 결과 처리 (선택적)
    /// </summary>
    public void OnCommandResult(ControlCommand command, bool success, string? message = null)
    {
        if (!success)
        {
            // TODO: Toast/Popup 표시
            Console.WriteLine($"명령 실패: {command.CommandId} - {message}");
        }
    }
}
