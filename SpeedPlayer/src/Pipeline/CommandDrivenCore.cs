using System.Threading.Channels;
using SpeedPlayer.Core.Models;
using SpeedPlayer.Core.Interfaces;
using SpeedPlayer.Shared.Models;

namespace SpeedPlayer.Pipeline;

/// <summary>
/// Panel/GUI -> same ControlCommand.
/// Commands are serialized by a single queue; backend does real work.
/// </summary>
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

    public CommandDrivenCore(ILogger<CommandDrivenCore> logger, ICoreBackend backend)
    {
        _logger = logger;
        _backend = backend;
    }

    public void RegisterSink(IUiSink sink)
    {
        lock (_gate) _sinks.Add(sink);
        sink.OnState(_backend.GetState().ToSnapshot()); // initial sync
    }

    public void Start()
    {
        _loop ??= Task.Run(() => LoopAsync(_cts.Token));

        // 별도의 Task로 실행해야 명령 처리와 상관없이 계속 돕니다.
        Task.Run(() => StateLoopAsync(_cts.Token));
    }

    public void Enqueue(ControlCommand cmd) => _q.Writer.TryWrite(cmd);

    private async Task LoopAsync(CancellationToken ct)
    {
        while (await _q.Reader.WaitToReadAsync(ct).ConfigureAwait(false))
        {
            try
            {
                while (_q.Reader.TryRead(out var cmd))
                {
                    // [수정] 명령 최적화 (Merging) 시도
                    // 조그셔틀이 빠를 때 Step 명령이 수십 개 쌓일 수 있음 -> 하나로 합침
                    cmd = OptimizeStepCommand(cmd);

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
                    PublishState(newState.ToSnapshot());
                    PublishResult(cmd, ControlResult.Ok());

                    _logger.LogInformation("done command execute {Command}", cmd);
                }
            }
            catch (Exception e)
            {
                _logger.LogDebug("Command processing loop error: {0}", e);
            }
        }
    }

    // [추가] 주기적 상태 업데이트 루프
    private async Task StateLoopAsync(CancellationToken ct)
    {
        // 100ms (10Hz) 간격으로 UI 업데이트
        // UI 갱신 주기는 30ms(30fps)~100ms(10fps) 정도가 적당합니다.
        // 너무 빠르면 네트워크(gRPC)와 UI 스레드에 부하를 줍니다.
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(100));

        while (await timer.WaitForNextTickAsync(ct))
        {
            try
            {
                // Backend에서 최신 상태(프레임 포함)를 가져옴
                var currentState = _backend.GetState();

                // UI Sink들에게 뿌림 (gRPC로 전송됨)
                PublishState(currentState.ToSnapshot());
            }
            catch (Exception ex)
            {
                // 로그 처리 (여기서 죽으면 UI 갱신이 멈춤)
            }
        }
    }

    /// <summary>
    /// 큐에 대기 중인 동일한 연속 명령을 하나로 합칩니다.
    /// (예: StepForward(+1) 5개가 쌓여있으면 -> StepForward(+5) 1개로 변환)
    /// </summary>
    private ControlCommand OptimizeStepCommand(ControlCommand currentCmd)
    {
        // 최적화 대상인 명령인지 확인 (Step만 대상, Play/Stop은 합치면 안 됨)
        if (currentCmd.CommandId != ControlCommandId.StepForward &&
            currentCmd.CommandId != ControlCommandId.StepBackward)
        {
            return currentCmd;
        }

        // 현재 처리하려는 명령의 이동량 (기본값 1)
        int totalSteps = currentCmd.IntValue == 0 ? 1 : currentCmd.IntValue;
        if (currentCmd.CommandId == ControlCommandId.StepBackward) totalSteps *= -1;

        // 큐를 비우지 않으면서(TryPeek) 다음 명령들을 확인하는 건 Channel에서 불가능하므로,
        // TryRead로 꺼내면서 합칠 수 있는 건 합치고, 다른 명령이 나오면 멈춰야 함.
        // 하지만 Channel은 "다시 넣기(Prepend)"가 안 되므로,
        // 여기서는 "연속된 동일 명령을 모두 꺼내버리는" 전략 사용.

        while (_q.Reader.TryPeek(out var nextCmd))
        {
            // 다음 명령도 Step 계열인가?
            if (nextCmd.CommandId == ControlCommandId.StepForward ||
                nextCmd.CommandId == ControlCommandId.StepBackward)
            {
                // 큐에서 꺼냄 (소비)
                _q.Reader.TryRead(out var consumedCmd);

                int steps = consumedCmd.IntValue == 0 ? 1 : consumedCmd.IntValue;
                if (consumedCmd.CommandId == ControlCommandId.StepBackward) steps *= -1;

                totalSteps += steps;
            }
            else
            {
                // 다른 종류의 명령(예: Stop)이 끼어있으면 병합 중단
                break;
            }
        }

        // 합산된 결과가 0이면(앞뒤로 왔다갔다 상쇄) 무시할 수도 있지만,
        // 여기서는 합산된 결과를 담은 새 명령 반환

        // 최종 방향에 따라 CommandId와 값 결정
        var newId = totalSteps >= 0 ? ControlCommandId.StepForward : ControlCommandId.StepBackward;
        int absSteps = Math.Abs(totalSteps);

        // 아무 움직임도 없으면(0) 그냥 반환하거나 무시 (여기선 원본 리턴 방지 위해 0보냄)
        if (totalSteps == 0) return currentCmd;

        return currentCmd with { CommandId = newId, IntValue = absSteps };
    }

    private void PublishState(AppStateSnapshot state)
    {
        List<IUiSink> sinks;
        lock (_gate) sinks = _sinks.ToList();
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
            try
            {
                await _loop.ConfigureAwait(false);
            }
            catch
            {
                /* ignore */
            }
        }

        _cts.Dispose();
    }

    // 이미 RegisterSink와 PublishState에서 _gate를 쓰고 있으므로
// RemoveSink도 반드시 _gate를 써야 합니다.
    public void RemoveSink(IUiSink sink)
    {
        lock (_gate)
        {
            _sinks.Remove(sink);
        }
    }
}
