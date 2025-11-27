using SpeedPlayer.Core.Interfaces;
using SpeedPlayer.Core.Models;

namespace SpeedPlayer.Network.Gui;

/// <summary>
/// Stub sink. In real app, push state into Avalonia ViewModel.
/// </summary>
public sealed class GuiSink : IUiSink
{
    public object? LatestState { get; private set; }

    public void OnState(object state)
    {
        LatestState = state;
        // TODO: VM update / INotifyPropertyChanged / dispatcher to UI thread
    }

    public void OnCommandResult(ControlCommand cmd, ControlResult result)
    {
        // TODO: show toast/popup for rejected commands
    }
}
