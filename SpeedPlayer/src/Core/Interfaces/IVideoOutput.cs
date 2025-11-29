using SpeedPlayer.Core.Models;

namespace SpeedPlayer.Core.Interfaces;

public interface IVideoOutput : IDisposable
{
    int ChannelNumber { get; }
    bool IsActive { get; }

    Task InitializeAsync(CancellationToken cancellationToken = default);
    Task<bool> OutputFrameAsync(ImageFrame frame, CancellationToken cancellationToken = default);
    void StartPlayback();
    Task StopAsync(CancellationToken cancellationToken = default);
    Task<uint> GetBufferedFrameCountAsync();
    Task<bool> IsBufferedFrameFullAsync();
}