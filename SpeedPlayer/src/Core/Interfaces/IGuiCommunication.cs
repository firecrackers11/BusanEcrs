using SpeedPlayer.Core.Events;
using SpeedPlayer.Core.Models;

namespace SpeedPlayer.Core.Interfaces;

public interface IGuiCommunication : IDisposable
{
    Task StartServerAsync(CancellationToken cancellationToken = default);
    Task StopServerAsync(CancellationToken cancellationToken = default);

    Task BroadcastSystemStateAsync(SystemState state, CancellationToken cancellationToken = default);
    Task BroadcastChannelStateAsync(int channelNumber, ChannelState state, CancellationToken cancellationToken = default);

    /// <summary>
    /// HW Controller 버튼 상태 브로드캐스트 (GUI 미러링용)
    /// </summary>
    Task BroadcastControllerStateAsync(ControllerStateChangedEventArgs state, CancellationToken cancellationToken = default);

    /// <summary>
    /// 재생 정보 브로드캐스트 (타임코드, 위치 등)
    /// </summary>
    Task BroadcastPlaybackStateAsync(PlaybackEventArgs playback, CancellationToken cancellationToken = default);

    event EventHandler<GuiCommandReceivedEventArgs>? CommandReceived;
}