using SpeedPlayer.Pipeline;
using SpeedPlayer.Shared.Models;

namespace SpeedPlayer.Hardware.TextOverlayMachine;

public sealed class TextOverlayAdapter : IAsyncDisposable
{
    private readonly TextOverlayMachineCommunication _legacyMachine;
    private readonly CommandDrivenCore _core;
    private readonly ILogger<TextOverlayAdapter> _logger;

    public TextOverlayAdapter(
        TextOverlayMachineCommunication legacyMachine,
        CommandDrivenCore core,
        ILogger<TextOverlayAdapter> logger)
    {
        _legacyMachine = legacyMachine;
        _core = core;
        _logger = logger;

        // 1. 레거시 이벤트에 핸들러 연결 (Wiring)
        _legacyMachine.ResetSignalReceived = OnResetSignalAsync;
        _legacyMachine.RaceStarted = OnRaceStartedAsync;
        _legacyMachine.LapTimeReceived = OnLapTimeReceivedAsync;
        _legacyMachine.FinishTimeReceived = OnFinishTimeReceivedAsync;
    }

    // 2. 시작 메서드 (레거시 클래스의 ConnectAsync 호출)
    public async Task StartAsync()
    {
        _logger.LogInformation("Starting TextOverlay Adapter...");
        await _legacyMachine.ConnectAsync();
    }

    // --- Event Handlers (Legacy -> New Command) ---

    private Task OnResetSignalAsync(string resetText)
    {
        // 예: resetText = "2024/05/20 01-02" (날짜 + 라운드 정보 등)
        var cmd = new ControlCommand(ControlCommandId.ResetGame)
        {
            SenderId = "TextOverlay",
            TextData = resetText
        };
        
        _core.Enqueue(cmd);
        return Task.CompletedTask;
    }

    private Task OnRaceStartedAsync()
    {
        // 경기 시작 신호
        var cmd = new ControlCommand(ControlCommandId.StartGame)
        {
            SenderId = "TextOverlay"
        };

        _core.Enqueue(cmd);
        return Task.CompletedTask;
    }

    private Task OnLapTimeReceivedAsync(string lapTime)
    {
        // 예: lapTime = "01-02 1:23.45"
        var cmd = new ControlCommand(ControlCommandId.UpdateLapText)
        {
            SenderId = "TextOverlay",
            TextData = lapTime
        };

        _core.Enqueue(cmd);
        return Task.CompletedTask;
    }

    private Task OnFinishTimeReceivedAsync(string finishTime)
    {
        // 예: finishTime = "200M 10.53"
        var cmd = new ControlCommand(ControlCommandId.UpdateLast200m)
        {
            SenderId = "TextOverlay",
            TextData = finishTime
        };

        _core.Enqueue(cmd);
        return Task.CompletedTask;
    }

    public async ValueTask DisposeAsync()
    {
        if (_legacyMachine != null)
        {
            await _legacyMachine.DisposeAsync();
        }
    }
}