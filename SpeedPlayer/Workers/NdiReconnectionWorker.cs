using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SpeedPlayer.Hardware.VideoSources.Ndi;
using SpeedPlayer.Services;
using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using SpeedPlayer.Pipeline;

namespace SpeedPlayer.Workers;

public class NdiReconnectionWorker : BackgroundService
{
    private readonly ILogger<NdiReconnectionWorker> _logger;
    private readonly MultiChannelManager _channelManager;
    private readonly NdiSourceFinder _ndiSourceFinder;

    // 재연결 시도 주기 (예: 3초)
    private readonly TimeSpan _reconnectInterval = TimeSpan.FromSeconds(3);

    public NdiReconnectionWorker(
        ILogger<NdiReconnectionWorker> logger,
        MultiChannelManager channelManager,
        NdiSourceFinder ndiSourceFinder)
    {
        _logger = logger;
        _channelManager = channelManager;
        _ndiSourceFinder = ndiSourceFinder;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("NDI 재연결 워커가 시작되었습니다.");
        _ndiSourceFinder.Initialize();
        
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await CheckAndReconnectAsync(stoppingToken);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "NDI 재연결 작업 중 예외가 발생했습니다.");
            }

            // 다음 주기까지 대기
            await Task.Delay(_reconnectInterval, stoppingToken);
        }
    }

    private async Task CheckAndReconnectAsync(CancellationToken token)
    {
        // 1. 현재 관리 중인 모든 채널을 가져옵니다.
        // (MultiChannelManager에 GetAllChannels() 같은 메서드가 있다고 가정하거나,
        // 내부 리스트를 읽을 수 있어야 합니다.)
        var channels = _channelManager.GetAllChannels();

        // 2. NDI 연결이 끊어진 채널이 있는지 먼저 확인 (불필요한 네트워크 스캔 방지)
        var disconnectedChannels = channels
            .Where(c => !string.IsNullOrEmpty(c.Profile.NdiSourceName) &&
                        !c.LiveSource.IsConnected)
            .ToList();

        if (disconnectedChannels.Count == 0)
        {
            await Task.Delay(1, token);
            // 모든 채널이 정상이면 스캔하지 않고 대기
            return;
        }

        _logger.LogWarning("{Count}개의 채널이 NDI에 연결되지 않았습니다. 소스를 다시 검색합니다.", disconnectedChannels.Count);

        // 3. 네트워크에서 현재 가용한 NDI 소스 목록을 갱신합니다.
        // (인코더가 늦게 켜졌다면 이때 목록에 나타날 것입니다.)
        var currentSources = _ndiSourceFinder.FindSources();

        // 4. 끊어진 채널들에 대해 재연결 시도
        foreach (var channel in disconnectedChannels)
        {
            if (token.IsCancellationRequested) break;

            var targetSourceName = channel.Profile.NdiSourceName;

            var matchingSource = currentSources.FirstOrDefault(s => s.Name == targetSourceName);

            // [변경점 2] 구조체는 null이 될 수 없으므로, 내부 포인터(NamePtr)가 유효한지 확인합니다.
            // NdiNative.cs 정의에 따르면 NamePtr가 IntPtr이므로 초기값은 IntPtr.Zero입니다.
            if (matchingSource.NamePtr != IntPtr.Zero)
            {
                _logger.LogInformation("채널 {ChNum}의 NDI 소스 '{SrcName}'를 찾았습니다. 연결을 시도합니다.",
                    channel.Profile.ChannelNumber, targetSourceName);

                try
                {
                    channel.LiveSource.Connect(matchingSource);
                    _logger.LogInformation("채널 {ChNum} NDI 재연결 성공.", channel.Profile.ChannelNumber);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "채널 {ChNum} NDI 연결 실패", channel.Profile.ChannelNumber);
                }
            }
            else
            {
                // 찾지 못한 경우 (NamePtr가 0임)
                _logger.LogTrace("소스 '{SrcName}'를 아직 찾을 수 없습니다.", targetSourceName);
            }
        }

        await Task.Delay(5000, token);
    }
}
