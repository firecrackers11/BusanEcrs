using SpeedPlayer.Core.Events;
using SpeedPlayer.Core.Models;

namespace SpeedPlayer.Core.Interfaces;

public interface IVideoSource
{
    ImageFrame? GetNextFrame();
    void ReturnFrame(ImageFrame frame);
    int BufferdFramesCount { get; }
}