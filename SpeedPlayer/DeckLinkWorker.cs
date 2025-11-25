using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SpeedPlayer.TestPrograms;

namespace SpeedPlayer;

/// <summary>
/// DeckLink 테스트를 실행하는 Worker Service
/// </summary>
public class DeckLinkWorker : BackgroundService
{
    private readonly ILogger<DeckLinkWorker> _logger;
    private readonly ILoggerFactory _loggerFactory;
    private readonly IConfiguration _configuration;
    private readonly IHostApplicationLifetime _hostLifetime;

    public DeckLinkWorker(
        ILogger<DeckLinkWorker> logger,
        ILoggerFactory loggerFactory,
        IConfiguration configuration,
        IHostApplicationLifetime hostLifetime)
    {
        _logger = logger;
        _loggerFactory = loggerFactory;
        _configuration = configuration;
        _hostLifetime = hostLifetime;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            _logger.LogInformation("DeckLink Worker Service 시작");

            // 설정에서 테스트 모드 읽기
            var testMode = _configuration.GetValue<string>("DeckLink:TestMode", "patterns");
            var runOnce = _configuration.GetValue<bool>("DeckLink:RunOnce", false);
            var intervalSeconds = _configuration.GetValue<int>("DeckLink:IntervalSeconds", 60);

            _logger.LogInformation("테스트 모드: {TestMode}, RunOnce: {RunOnce}, Interval: {Interval}초",
                testMode, runOnce, intervalSeconds);

            var test = new DeckLinkOutputTest(_loggerFactory);

            // 1. 디바이스 열거
            _logger.LogInformation("DeckLink 디바이스 열거 중...");
            test.TestEnumerateDevices();

            if (runOnce)
            {
                // 한 번만 실행하고 종료
                await RunTest(test, testMode, stoppingToken);
                _logger.LogInformation("테스트 완료. 서비스 종료 중...");
                _hostLifetime.StopApplication();
            }
            else
            {
                // 주기적으로 실행
                while (!stoppingToken.IsCancellationRequested)
                {
                    await RunTest(test, testMode, stoppingToken);

                    if (!stoppingToken.IsCancellationRequested)
                    {
                        _logger.LogInformation("{Seconds}초 후 다음 테스트 실행...", intervalSeconds);
                        await Task.Delay(TimeSpan.FromSeconds(intervalSeconds), stoppingToken);
                    }
                }
            }

            _logger.LogInformation("DeckLink Worker Service 정상 종료");
        }
        catch (OperationCanceledException)
        {
            _logger.LogInformation("Worker Service가 사용자에 의해 취소되었습니다");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Worker Service 실행 중 오류 발생");
            throw;
        }
    }

    private async Task RunTest(DeckLinkOutputTest test, string testMode, CancellationToken cancellationToken)
    {
        try
        {
            _logger.LogInformation("테스트 '{TestMode}' 실행 중...", testMode);

            switch (testMode.ToLower())
            {
                case "smpte":
                    await test.TestSMPTEColorBars(cancellationToken);
                    break;

                case "color":
                    await test.TestColorCycle(cancellationToken);
                    break;

                case "patterns":
                    await test.TestVariousPatterns(cancellationToken);
                    break;

                case "all":
                    await test.TestSMPTEColorBars(cancellationToken);
                    if (!cancellationToken.IsCancellationRequested)
                    {
                        await Task.Delay(1000, cancellationToken);
                        await test.TestColorCycle(cancellationToken);
                    }
                    if (!cancellationToken.IsCancellationRequested)
                    {
                        await Task.Delay(1000, cancellationToken);
                        await test.TestVariousPatterns(cancellationToken);
                    }
                    break;

                default:
                    _logger.LogError("알 수 없는 테스트 모드: {TestMode}", testMode);
                    _logger.LogWarning("사용 가능한 모드: smpte, color, patterns, all");
                    break;
            }

            _logger.LogInformation("테스트 '{TestMode}' 완료", testMode);
        }
        catch (OperationCanceledException)
        {
            throw; // 상위로 전파
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "테스트 '{TestMode}' 실행 중 오류 발생", testMode);
            throw;
        }
    }

    public override Task StopAsync(CancellationToken cancellationToken)
    {
        _logger.LogInformation("DeckLink Worker Service 중지 요청됨");
        return base.StopAsync(cancellationToken);
    }
}