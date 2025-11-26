using SpeedPlayer.Core.Events;
using SpeedPlayer.Core.Models;

namespace SpeedPlayer.Core.Interfaces;

public interface IVideoSource
{
    ImageFrame? GetNextFrame();
    void ReturnFrame(ImageFrame frame);
    bool IsPlaybackReady { get; }
}