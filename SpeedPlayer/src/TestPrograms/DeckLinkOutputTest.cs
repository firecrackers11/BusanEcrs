
using Microsoft.Extensions.Logging;
using SpeedPlayer.Core.Models;
using SpeedPlayer.Hardware.Output.Decklink;

namespace SpeedPlayer.TestPrograms;

/// <summary>
/// DeckLink 출력 테스트 프로그램
/// </summary>
public class DeckLinkOutputTest
{
    private readonly ILogger<DeckLinkOutputTest> _logger;
    private readonly ILoggerFactory _loggerFactory;

    public DeckLinkOutputTest(ILoggerFactory loggerFactory)
    {
        _loggerFactory = loggerFactory;
        _logger = loggerFactory.CreateLogger<DeckLinkOutputTest>();
    }

    /// <summary>
    /// 기본 출력 테스트 - SMPTE 컬러바
    /// </summary>
    public async Task TestSMPTEColorBars(CancellationToken cancellationToken = default)
    {
        _logger.LogInformation("=== SMPTE Color Bars Test ===");

        var deviceFactory = new DeckLinkDeviceFactory(
            _loggerFactory.CreateLogger<DeckLinkDeviceFactory>());

        var config = new DeckLinkOutputConfiguration
        {
            DeviceIndex = 0, // 첫 번째 디바이스
            DisplayMode = DeckLinkNative.DisplayModeEnum.Mode1080p60,
            PixelFormat = DeckLinkNative.PixelFormatEnum.Format8BitYUV,
            MaxBufferedFrames = 3
        };

        using var output = new DeckLinkVideoOutput(
            channelNumber: 1,
            config: config,
            deviceFactory: deviceFactory,
            logger: _loggerFactory.CreateLogger<DeckLinkVideoOutput>());

        await output.InitializeAsync(cancellationToken);

        // SMPTE 컬러바 생성
        var testFrame = TestPatternGenerator.GenerateSMPTEColorBars(
            1920, 1080, VideoPixelFormat.UYVY);

        _logger.LogInformation("Outputting SMPTE color bars for 10 seconds...");

        var startTime = DateTime.UtcNow;
        int frameCount = 0;

        // 10초간 출력
        while ((DateTime.UtcNow - startTime).TotalSeconds < 10 && !cancellationToken.IsCancellationRequested)
        {
            testFrame.FrameNumber = frameCount;
            testFrame.Timestamp = TimeSpan.FromMilliseconds(frameCount * 20); // 50fps

            await output.OutputFrameAsync(testFrame, cancellationToken);
            frameCount++;

            await Task.Delay(16, cancellationToken); // 50fps = 20ms per frame
        }

        _logger.LogInformation("Output {FrameCount} frames", frameCount);

        await output.StopAsync(cancellationToken);
        testFrame.Dispose();
    }

    /// <summary>
    /// 색상 변화 테스트 - 빨강, 노랑, 파랑 순환
    /// </summary>
    public async Task TestColorCycle(CancellationToken cancellationToken = default)
    {
        _logger.LogInformation("=== Color Cycle Test ===");

        var deviceFactory = new DeckLinkDeviceFactory(
            _loggerFactory.CreateLogger<DeckLinkDeviceFactory>());

        var config = new DeckLinkOutputConfiguration
        {
            DeviceIndex = 0,
            DisplayMode = DeckLinkNative.DisplayModeEnum.Mode1080p60,
            PixelFormat = DeckLinkNative.PixelFormatEnum.Format8BitYUV,
            MaxBufferedFrames = 3
        };

        using var output = new DeckLinkVideoOutput(
            channelNumber: 1,
            config: config,
            deviceFactory: deviceFactory,
            logger: _loggerFactory.CreateLogger<DeckLinkVideoOutput>());

        await output.InitializeAsync(cancellationToken);

        var colors = new[]
        {
            ("Red", TestPatternGenerator.Colors.Red),
            ("Green", TestPatternGenerator.Colors.Green),
            ("Blue", TestPatternGenerator.Colors.Blue),
            ("Yellow", TestPatternGenerator.Colors.Yellow),
            ("Cyan", TestPatternGenerator.Colors.Cyan),
            ("Magenta", TestPatternGenerator.Colors.Magenta),
            ("White", TestPatternGenerator.Colors.White),
        };

        _logger.LogInformation("Cycling through {Count} colors, 2 seconds each...", colors.Length);

        foreach (var (name, color) in colors)
        {
            if (cancellationToken.IsCancellationRequested)
                break;

            _logger.LogInformation("Displaying: {Color}", name);

            var frame = TestPatternGenerator.GenerateSolidColor(1920, 1080, color);
            var startTime = DateTime.UtcNow;
            int frameCount = 0;

            // 2초간 출력
            while ((DateTime.UtcNow - startTime).TotalSeconds < 2 && !cancellationToken.IsCancellationRequested)
            {
                frame.FrameNumber = frameCount;
                frame.Timestamp = TimeSpan.FromMilliseconds(frameCount * 20);

                await output.OutputFrameAsync(frame, cancellationToken);
                frameCount++;

                await Task.Delay(16, cancellationToken);
            }

            frame.Dispose();
        }

        await output.StopAsync(cancellationToken);
    }

    /// <summary>
    /// 다양한 패턴 테스트
    /// </summary>
    public async Task TestVariousPatterns(CancellationToken cancellationToken = default)
    {
        _logger.LogInformation("=== Various Patterns Test ===");

        var deviceFactory = new DeckLinkDeviceFactory(
            _loggerFactory.CreateLogger<DeckLinkDeviceFactory>());

        var config = new DeckLinkOutputConfiguration
        {
            DeviceIndex = 0,
            DisplayMode = DeckLinkNative.DisplayModeEnum.Mode1080p60,
            PixelFormat = DeckLinkNative.PixelFormatEnum.Format8BitYUV,
            MaxBufferedFrames = 3
        };

        using var output = new DeckLinkVideoOutput(
            channelNumber: 1,
            config: config,
            deviceFactory: deviceFactory,
            logger: _loggerFactory.CreateLogger<DeckLinkVideoOutput>());

        await output.InitializeAsync(cancellationToken);

        var patterns = new (string Name, Func<VideoFrame> Generator)[]
        {
            ("SMPTE Color Bars", () => TestPatternGenerator.GenerateSMPTEColorBars(1920, 1080)),
            ("Checkerboard", () => TestPatternGenerator.GenerateCheckerboard(1920, 1080, 64)),
            ("Horizontal Gradient", () => TestPatternGenerator.GenerateHorizontalGradient(1920, 1080)),
            ("White", () => TestPatternGenerator.GenerateSolidColor(1920, 1080, TestPatternGenerator.Colors.White)),
        };

        foreach (var (name, generator) in patterns)
        {
            if (cancellationToken.IsCancellationRequested)
                break;

            _logger.LogInformation("Displaying pattern: {Pattern}", name);

            var frame = generator();
            var startTime = DateTime.UtcNow;
            int frameCount = 0;

            // 3초간 출력
            while ((DateTime.UtcNow - startTime).TotalSeconds < 3 && !cancellationToken.IsCancellationRequested)
            {
                frame.FrameNumber = frameCount;
                frame.Timestamp = TimeSpan.FromMilliseconds(frameCount * 20);

                await output.OutputFrameAsync(frame, cancellationToken);
                frameCount++;

                await Task.Delay(16, cancellationToken);
            }

            frame.Dispose();
        }

        await output.StopAsync(cancellationToken);
    }

    /// <summary>
    /// 디바이스 열거 테스트
    /// </summary>
    public void TestEnumerateDevices()
    {
        _logger.LogInformation("=== Enumerate DeckLink Devices ===");

        var deviceFactory = new DeckLinkDeviceFactory(
            _loggerFactory.CreateLogger<DeckLinkDeviceFactory>());

        var devices = deviceFactory.EnumerateDevices();

        if (devices.Count == 0)
        {
            _logger.LogWarning("No DeckLink devices found!");
            return;
        }

        _logger.LogInformation("Found {Count} device(s):", devices.Count);
        foreach (var device in devices)
        {
            _logger.LogInformation("  [{Index}] {Name}",
                device.DeviceIndex, device.DisplayName);
        }
    }
}