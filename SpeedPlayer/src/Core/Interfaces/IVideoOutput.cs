using SpeedPlayer.Core.Models;

namespace SpeedPlayer.Core.Interfaces;

public interface IVideoOutput : IDisposable
{
    int ChannelNumber { get; }
    bool IsActive { get; }

    Task InitializeAsync(CancellationToken cancellationToken = default);
    Task OutputFrameAsync(VideoFrame frame, CancellationToken cancellationToken = default);
    Task StopAsync(CancellationToken cancellationToken = default);

    void SetSource(IVideoSource source);
}