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

    private readonly ICoreBackend _backend;
    private readonly List<IUiSink> _sinks = new();
    private readonly object _gate = new();

    public CommandDrivenCore(ICoreBackend backend) => _backend = backend;

    public void RegisterSink(IUiSink sink)
    {
        lock (_gate) _sinks.Add(sink);
        sink.OnState(_backend.GetState().ToSnapshot()); // initial sync
    }

    public void Start()
    {
        _loop ??= Task.Run(() => LoopAsync(_cts.Token));
    }

    public void Enqueue(ControlCommand cmd) => _q.Writer.TryWrite(cmd);

    private async Task LoopAsync(CancellationToken ct)
    {
        while (await _q.Reader.WaitToReadAsync(ct).ConfigureAwait(false))
        {
            while (_q.Reader.TryRead(out var cmd))
            {
                var state = _backend.GetState();

                var can = _backend.CanExecute(cmd, state);
                if (!can.Accepted)
                {
                    PublishResult(cmd, can);
                    continue;
                }

                _backend.Execute(cmd);

                var newState = _backend.GetState();
                PublishState(newState.ToSnapshot());
                PublishResult(cmd, ControlResult.Ok());
            }
        }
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
            try { await _loop.ConfigureAwait(false); } catch { /* ignore */ }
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
