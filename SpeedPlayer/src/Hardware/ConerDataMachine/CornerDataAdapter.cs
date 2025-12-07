using SpeedPlayer.Pipeline;
using SpeedPlayer.Shared.Models;
using Microsoft.Extensions.Logging;

namespace SpeedPlayer.Hardware.ConerDataMachine; // 기존 네임스페이스 유지 (Coner 오타 포함)

public sealed class CornerDataAdapter : IDisposable
{
    private readonly CornerDataController _legacyController;
    private readonly CommandDrivenCore _core;
    private readonly ILogger<CornerDataAdapter> _logger;

    public CornerDataAdapter(
        CornerDataController legacyController,
        CommandDrivenCore core,
        ILogger<CornerDataAdapter> logger)
    {
        _legacyController = legacyController;
        _core = core;
        _logger = logger;

        // 1. 레거시 이벤트 핸들러 연결 (Wiring)
        // CornerDataController는 Action<int>를 사용합니다.
        _legacyController.CornerDataReceived = OnCornerDataReceived;
    }

    // 2. Start 메서드
    // CornerDataController는 생성자에서 이미 Port.Open()을 하므로 
    // 별도의 Connect 로직은 없지만, 구조적 통일성을 위해 남겨둘 수 있습니다.
    public void Start()
    {
        _logger.LogInformation("CornerData Adapter attached.");
    }

    // --- Event Handler (Legacy -> New Command) ---

    private void OnCornerDataReceived(int cornerIndex)
    {
        // 예: cornerIndex = 1 (1코너)
        // ControlCommandId.CornetData (110) 사용
        try
        {
            var cmd = new ControlCommand(ControlCommandId.CornetData)
            {
                SenderId = "CornerData",
                IntValue = cornerIndex // 정수형 데이터는 IntValue에 매핑
            };

            // Core 파이프라인으로 명령 전송
            _core.Enqueue(cmd);
        }
        catch (Exception e)
        {
            _logger.LogInformation("CornerData could not be received.");
            // TODO. 로그를 추가해야한다
        }
    }

    public void Dispose()
    {
        if (_legacyController != null)
        {
            _legacyController.Dispose();
        }
    }
}