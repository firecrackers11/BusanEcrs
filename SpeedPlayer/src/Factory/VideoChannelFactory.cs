using SpeedPlayer.Hardware.Output.Decklink;
using SpeedPlayer.Hardware.VideoSources.Files;
using SpeedPlayer.Hardware.VideoSources.Ndi;
using SpeedPlayer.Pipeline;
using SpeedPlayer.Core.Configuration;
using SpeedPlayer.Utils;

namespace SpeedPlayer.Factory;

public class VideoChannelFactory
{
    private readonly ILogger<VideoChannelFactory> _logger;
    private readonly IServiceProvider _sp;

    public VideoChannelFactory(ILogger<VideoChannelFactory> logger, IServiceProvider sp)
    {
        _logger = logger;
        _sp = sp;
    }

    public VideoChannel Create(ChannelProfile channelProfile)
    {
        var videoFilePlayer = ActivatorUtilities.CreateInstance<VideoFilePlayer>(_sp);
        var ndiReceiver = ActivatorUtilities.CreateInstance<NdiReceiver>(_sp);

        //
        //    var decklinkMode = channelProfile.FrameRate.IsApprox(50)
        //        ? DeckLinkNative.DisplayModeEnum.Mode1080p50
        //        : DeckLinkNative.DisplayModeEnum.Mode1080p5994;

        var decklinkMode = DeckLinkNative.DisplayModeEnum.Mode1080p5994;
        _logger.LogInformation($"Video channel decklinkmode: {decklinkMode}");
        
        var decklinkConfig = new DeckLinkOutputConfiguration
        {
            DeviceName = channelProfile.OutputDeviceName,
            DeviceIndex = channelProfile.OutputDeviceIndex,
            DisplayMode = decklinkMode,
            PixelFormat = DeckLinkNative.PixelFormatEnum.Format8BitYUV,
            MaxBufferedFrames = 3,
            RepeatLastFrameOnStarvation = false
        };

        var output = ActivatorUtilities.CreateInstance<DeckLinkVideoOutput>(_sp,
            channelProfile.OutputDeviceIndex,
            decklinkConfig,
            ActivatorUtilities.CreateInstance<DeckLinkDeviceFactory>(_sp)
            );

        return ActivatorUtilities.CreateInstance<VideoChannel>(_sp,
            channelProfile,
            channelProfile.OutputDeviceIndex,
            videoFilePlayer,
            ndiReceiver,
            output);
    }
}