using Microsoft.Extensions.Hosting;
using SpeedPlayer.Pipeline;
using SpeedPlayer.Hardware.VideoSources.Files;
using SpeedPlayer.Hardware.VideoSources.Ndi;
using SpeedPlayer.Hardware.Output.Decklink;
using Microsoft.Extensions.DependencyInjection;
using System;
using System.Threading;
using System.Threading.Tasks;
using SpeedPlayer.Factory;
using Microsoft.Extensions.Options;
using SkiaSharp;
using SpeedPlayer.Core.Configuration;
using SpeedPlayer.Core.Models;
using SpeedPlayer.Hardware.ConerDataMachine;
using SpeedPlayer.Hardware.TextOverlayMachine;

namespace SpeedPlayer.Services;

public class SystemBootstrapper : IHostedService
{
    private readonly AppConfig _appConfig;
    private readonly ILogger<SystemBootstrapper> _logger;
    private readonly MultiChannelManager _channelManager;
    private readonly MultiPlayerController _playerController;
    private readonly VideoChannelFactory _channelFactory;
    private readonly NdiSourceFinder _ndiSourceFinder;
    private List<NdiNative.Source> _ndiSources;
    private CommandDrivenCore _core;
    private ICoreBackend _backend;
    private readonly EncoderServiceImpl _encoderService;
    private CornerDataAdapter _cornerDataAdapter;
    private TextOverlayAdapter _textOverlayAdapter;
    
    public SystemBootstrapper(
        ILogger<SystemBootstrapper> logger,
        IOptions<AppConfig> appConfig,
        MultiChannelManager channelManager,
        MultiPlayerController playerController,
        VideoChannelFactory channelFactory,
        NdiSourceFinder ndiSourceFinder,
        CommandDrivenCore core,
        ICoreBackend backend,
        EncoderServiceImpl encoderService,
        CornerDataAdapter cornerDataAdapter,
        TextOverlayAdapter textOverlayAdapter)
    {
        _appConfig = appConfig.Value;
        _channelManager = channelManager;
        _playerController = playerController;
        _channelFactory = channelFactory;
        _logger = logger;
        _ndiSourceFinder = ndiSourceFinder;
        _core = core;
        _backend = backend;
        _encoderService = encoderService;
        _cornerDataAdapter = cornerDataAdapter;
        _textOverlayAdapter = textOverlayAdapter;
    }

    public Task StartAsync(CancellationToken cancellationToken)
    {
        _logger.LogInformation("시스템 초기화 시작...");

        //_ndiSourceFinder.Initialize();
        //_ndiSources = _ndiSourceFinder.FindSources();

        // 1단계: 채널 생성 및 MultiChannelManager에 등록
        // (여기서 VideoChannel, VideoFilePlayer, NdiReceiver 등이 생성됨)
        InitializeChannels();

        // 3단계: 시스템 가동 (SDI 출력 시작)
        _channelManager.StartAllOutputs();

        _cornerDataAdapter.Start();
        _ = _textOverlayAdapter.StartAsync();
        _core.Start();
        
        _logger.LogInformation("시스템 초기화 완료. 송출 대기 중.");
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        _logger.LogInformation("시스템 종료 중...");
        _channelManager.StopAllOutputs();
        return Task.CompletedTask;
    }

    private void InitializeChannels()
    {
        var channelProfiles = _appConfig.ChannelProfiles;

        foreach (var profile in channelProfiles)
        {
            // *** 복잡한 생성 로직이 Factory로 위임되어 코드가 매우 간결해짐 ***
            var channel = _channelFactory.Create(profile);
            // 등록 및 배선
            _channelManager.RegisterChannel(channel);
            _playerController.RegisterPlayer(channel.FilePlayer);
            _backend.RegisterChannel(
                new ChannelStatus
                {
                    IsSelected = true,
                    ChannelNumber = profile.ChannelNumber,
                    CameraName = profile.CameraId,
                    RecordedDirectory = profile.RecordedDirectory
                });

            // if (!string.IsNullOrEmpty(profile.NdiSourceName))
            // {
            //     var sourceName = profile.NdiSourceName;
            //     var ndiSource = _ndiSources.Find(s => s.Name == sourceName);
            //     _logger.LogInformation("NDI 소스 '{NdiSourceName}'에 연결 중...", sourceName);
            //     channel.LiveSource.Connect(ndiSource);
            //     _logger.LogInformation("NDI 소스 '{NdiSourceName}' 연결 완료.", sourceName);
            // }
        }
    }
}