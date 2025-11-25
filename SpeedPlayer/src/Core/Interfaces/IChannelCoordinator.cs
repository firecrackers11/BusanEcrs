using SpeedPlayer.Core.Models;

namespace SpeedPlayer.Core.Interfaces;

public interface IChannelCoordinator
{
    Task StartAllChannelsAsync(CancellationToken cancellationToken = default);
    Task StopAllChannelsAsync(CancellationToken cancellationToken = default);

    IChannelPipeline GetChannel(int channelNumber);

    /// <summary>
    /// 활성화된 채널 목록
    /// </summary>
    IEnumerable<int> GetEnabledChannels();

    /// <summary>
    /// Active(선택된) 채널 목록
    /// </summary>
    IEnumerable<int> GetActiveChannels();

    /// <summary>
    /// 전체 시스템 모드 전환 (Enabled 채널만 소스 변경)
    /// </summary>
    Task SwitchModeAsync(SystemMode mode, CancellationToken cancellationToken = default);

    /// <summary>
    /// Active 채널들에만 재생 명령 전송
    /// </summary>
    Task PlayActiveChannelsAsync(CancellationToken cancellationToken = default);
    Task PauseActiveChannelsAsync(CancellationToken cancellationToken = default);
    Task StopActiveChannelsAsync(CancellationToken cancellationToken = default);
    Task FastForwardActiveChannelsAsync(double speed = 2.0, CancellationToken cancellationToken = default);
    Task RewindActiveChannelsAsync(double speed = -2.0, CancellationToken cancellationToken = default);
    Task SeekActiveChannelsAsync(TimeSpan position, CancellationToken cancellationToken = default);
}