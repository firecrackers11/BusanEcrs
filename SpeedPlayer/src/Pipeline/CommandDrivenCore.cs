using System.Threading.Channels;
using SpeedPlayer.Core.Models;
using SpeedPlayer.Core.Interfaces;
using SpeedPlayer.Shared.Models;

namespace SpeedPlayer.Pipeline;

public sealed class CommandDrivenCore : IAsyncDisposable
{
    private readonly Channel<ControlCommand> _q =
        Channel.CreateUnbounded<ControlCommand>(new UnboundedChannelOptions
        {
            SingleReader = true,
            SingleWriter = false
        });

    private readonly CancellationTokenSource _cts = new();
    private Task? _loop;

    private readonly ILogger<CommandDrivenCore> _logger;
    private readonly ICoreBackend _backend;
    private readonly List<IUiSink> _sinks = new();
    private readonly object _gate = new();
    private Task? _stateLoop;   // 추가
    
    // [수정 1] 비동기 Lock을 위한 세마포어 추가 (백엔드 동시 접근 방지)
    private readonly SemaphoreSlim _backendLock = new(1, 1);

    public CommandDrivenCore(ILogger<CommandDrivenCore> logger, ICoreBackend backend)
    {
        _logger = logger;
        _backend = backend;
    }

    public void RegisterSink(IUiSink sink)
    {
        lock (_gate) _sinks.Add(sink);
        // 초기 상태 전송 시에도 Lock 필요할 수 있으나, 생성 단계라 가정하고 생략하거나
        // GetState() 내부가 thread-safe하지 않다면 여기서도 주의 필요.
        // 여기서는 간단히 호출 (Start 전이라 충돌 없음 가정)
        sink.OnState(_backend.GetState().ToSnapshot()); 
    }

    public void Start()
    {
        _loop ??= Task.Run(() => LoopAsync(_cts.Token));
        _stateLoop ??= Task.Run(() => StateLoopAsync(_cts.Token)); // 추적하도록 변경
    }

    public void Enqueue(ControlCommand cmd) => _q.Writer.TryWrite(cmd);

    private async Task LoopAsync(CancellationToken ct)
    {
        AppStateSnapshot snapshot1;
        AppStateSnapshot snapshot2;
            
        while (await _q.Reader.WaitToReadAsync(ct).ConfigureAwait(false))
        {
            try
            {
                while (_q.Reader.TryRead(out var cmd))
                {
                    cmd = OptimizeStepCommand(cmd);

                    // [수정 2] 명령 실행 구간을 Lock으로 보호
                    await _backendLock.WaitAsync(ct);
                    try
                    {
                        var state = _backend.GetState();
                        var can = _backend.CanExecute(cmd, state);
                        
                        if (!can.Accepted)
                        {
                            PublishResult(cmd, can);
                            continue;
                        }

                        _logger.LogInformation("start command execute {Command}", cmd);
                        await _backend.Execute(cmd);

                        var newState = _backend.GetState();
                        snapshot1 = newState.ToSnapshot();
                        snapshot2 = newState.ToSnapshot();
                        
                        _logger.LogInformation("done command execute {Command}", cmd);
                    }
                    finally
                    {
                        _backendLock.Release();
                    }
                    
                    await BroadcastToEncoders(snapshot1);
                    PublishState(snapshot2);
                    PublishResult(cmd, ControlResult.Ok());
                }
            }
            catch (OperationCanceledException) { break; }
            catch (Exception e)
            {
                _logger.LogError(e, "Command processing loop error");
            }
        }
    }

    private async Task StateLoopAsync(CancellationToken ct)
    {
        // 인코더로 나가는 주기를 UI와 다르게 하고 싶으면 85ms 대신 150~250ms 추천
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(85)); // 기존 유지

        while (await timer.WaitForNextTickAsync(ct))
        {
            try
            {
                AppStateSnapshot snapshot;

                await _backendLock.WaitAsync(ct);
                try
                {
                    snapshot = _backend.GetState().ToSnapshot();
                }
                finally
                {
                    _backendLock.Release();
                }

                // 락 밖에서 전송 (좋음)
                PublishState(snapshot);                 // UI
                await BroadcastToEncoders(snapshot);    // ★ 인코더도 주기적으로 상태 전송
            }
            catch (OperationCanceledException) { break; }
            catch (Exception ex)
            {
                _logger.LogError(ex, "State loop error. UI/Encoder update failed.");
            }
        }
    }

    // [신규 메서드] SystemState를 Proto 메시지로 변환하여 전송
    private async Task BroadcastToEncoders(AppStateSnapshot snapshot)
    {
        // [수정] 타임아웃 2000ms(2초), 연속 실패 20회까지 봐주도록 설정
        await EncoderServiceImpl.BroadcastStateAsync(protoState => 
            {
                protoState.ShouldRecord = snapshot.IsRecording;
                protoState.RecordingFileName = snapshot.RecordingFileName;
        
                protoState.ResetTrigger = snapshot.ResetTrigger;
                protoState.StartGame = snapshot.StartGameTrigger;
        
                protoState.LapText = snapshot.LapText ?? "";
                protoState.Last200MText = snapshot.Last200MText ?? "";
                protoState.UpdateCorner = snapshot.UpdateCorner;
                protoState.RoundInfo = snapshot.RoundInfo;
            }, 
            logger: _logger,                // 로그를 넘겨서 경고 메시지를 볼 수 있게 함
            perEncoderTimeoutMs: 2000,      // 0.2초 -> 2초로 변경 (네트워크 렉 허용)
            maxConsecutiveFailuresToDrop: 20 // 3회 -> 20회로 변경 (쉽게 강퇴당하지 않음)
        );
    }
    
    private ControlCommand OptimizeStepCommand(ControlCommand currentCmd)
    {
        if (currentCmd.CommandId != ControlCommandId.StepForward &&
            currentCmd.CommandId != ControlCommandId.StepBackward)
        {
            return currentCmd;
        }

        int totalSteps = currentCmd.IntValue == 0 ? 1 : currentCmd.IntValue;
        if (currentCmd.CommandId == ControlCommandId.StepBackward) totalSteps *= -1;

        while (_q.Reader.TryPeek(out var nextCmd))
        {
            if (nextCmd.CommandId == ControlCommandId.StepForward ||
                nextCmd.CommandId == ControlCommandId.StepBackward)
            {
                _q.Reader.TryRead(out var consumedCmd);
                int steps = consumedCmd.IntValue == 0 ? 1 : consumedCmd.IntValue;
                if (consumedCmd.CommandId == ControlCommandId.StepBackward) steps *= -1;

                totalSteps += steps;
            }
            else
            {
                break;
            }
        }

        var newId = totalSteps >= 0 ? ControlCommandId.StepForward : ControlCommandId.StepBackward;
        int absSteps = Math.Abs(totalSteps);

        if (totalSteps == 0) return currentCmd;

        return currentCmd with { CommandId = newId, IntValue = absSteps };
    }

    private void PublishState(AppStateSnapshot state)
    {
        List<IUiSink> sinks;
        lock (_gate) sinks = _sinks.ToList();
        // gRPC 전송 등은 여기서 발생.
        foreach (var s in sinks) s.OnState(state);
    }

    private void PublishResult(ControlCommand cmd, ControlResult res)
    {
        List<IUiSink> sinks;
        lock (_gate) sinks = _sinks.ToList();
        foreach (var s in sinks) s.OnCommandResult(cmd, res);
    }

    public async ValueTask DisposeAsync()
    {
        await _cts.CancelAsync();

        if (_loop != null)
        {
            try { await _loop.ConfigureAwait(false); } catch { }
        }

        if (_stateLoop != null) // 추가
        {
            try { await _stateLoop.ConfigureAwait(false); } catch { }
        }

        _cts.Dispose();
        _backendLock.Dispose();
    }

    public void RemoveSink(IUiSink sink)
    {
        lock (_gate)
        {
            _sinks.Remove(sink);
        }
    }
}