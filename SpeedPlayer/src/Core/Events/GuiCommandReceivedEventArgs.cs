namespace SpeedPlayer.Core.Events;

public class GuiCommandReceivedEventArgs : EventArgs
{
    public GuiCommand Command { get; }
    public int? ChannelNumber { get; }
    public Dictionary<string, object>? Parameters { get; }

    public GuiCommandReceivedEventArgs(
        GuiCommand command,
        int? channelNumber = null,
        Dictionary<string, object>? parameters = null)
    {
        Command = command;
        ChannelNumber = channelNumber;
        Parameters = parameters;
    }
}

public enum GuiCommand
{
    StartRecording,
    StopRecording,
    StartPlayback,
    StopPlayback,
    SwitchToLive,
    SwitchToPlayback,
    Pause,
    Resume,
    Seek
}