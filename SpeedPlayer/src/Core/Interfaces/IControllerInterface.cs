using SpeedPlayer.Core.Events;

public interface IControllerInterface : IDisposable
{
    bool IsConnected { get; }

    Task ConnectAsync(string portName, int baudRate, CancellationToken cancellationToken = default);
    Task DisconnectAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// LED 제어 (GUI 버튼 클릭 시 HW에 피드백)
    /// </summary>
    Task SetButtonLedAsync(ControllerCommand command, bool on, CancellationToken cancellationToken = default);

    event EventHandler<ControllerCommandEventArgs>? CommandReceived;
}