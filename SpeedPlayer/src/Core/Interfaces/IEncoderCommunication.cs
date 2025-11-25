using SpeedPlayer.Core.Events;

namespace SpeedPlayer.Core.Interfaces;

public interface IEncoderCommunication : IDisposable
{
    bool IsConnected { get; }

    Task ConnectAsync(string endpoint, CancellationToken cancellationToken = default);
    Task DisconnectAsync(CancellationToken cancellationToken = default);

    Task SendStartRecordingAsync(int channelNumber, CancellationToken cancellationToken = default);
    Task SendStopRecordingAsync(int channelNumber, CancellationToken cancellationToken = default);
    Task SendGameStartAsync(int channelNumber, CancellationToken cancellationToken = default);
    Task SendGameEndAsync(int channelNumber, CancellationToken cancellationToken = default);

    event EventHandler<EncoderMessageReceivedEventArgs>? MessageReceived;
}