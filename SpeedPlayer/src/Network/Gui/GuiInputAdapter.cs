using SpeedPlayer.Core.Models;
using SpeedPlayer.Pipeline;
using SpeedPlayer.Shared.Models;
using SpeedPlayer.Hardware.Controller;
using Grpc;
using Grpc.Core;

namespace SpeedPlayer.Network.Gui;

public class ServerGuiAdapter : IDisposable
{
    private readonly CommandDrivenCore _core;
    private readonly RemoteServiceImpl _link;

    private GrpcSessionSink? _currentSink;
    private readonly object _lock = new();
    private readonly ILogger<ServerGuiAdapter> _logger;

    public ServerGuiAdapter(ILogger<ServerGuiAdapter> logger, CommandDrivenCore core, RemoteServiceImpl link)
    {
        _logger = logger;
        _core = core;
        _link = link;

        // [변경 1] HardwareInputReceived 이벤트 삭제됨
        // 이제 모든 명령은 DirectCommandReceived(ControlCommand)로 통합되어 들어옵니다.
        _link.DirectCommandReceived += OnDirectCommand;

        // [변경 2] StreamProvider 연결
        // RemoteServiceImpl의 델리게이트 타입(Func<..., IAsyncEnumerable<StateUpdate>>)과 일치시킵니다.
        _link.StreamProvider = ConnectSession;
    }

    // --- 입력 처리 로직 ---
    private void OnDirectCommand(ControlCommand cmd)
    {
        // GUI/클라이언트에서 이미 해석된 명령이 넘어오므로 바로 Enqueue
        _logger.LogInformation($"GUI Command Received: {cmd}");
        //_core.Enqueue(cmd with { SenderId = "Gui-Remote" });
    }

    // --- 출력 처리 로직 ---
    // 반환 타입 변경: AppStateSnapshot -> StateUpdate (인터페이스 요구사항)
    private IAsyncEnumerable<AppStateSnapshot> ConnectSession(CancellationToken ct)
    {
        lock (_lock)
        {
            if (_currentSink != null)
            {
                _core.RemoveSink(_currentSink);
                _currentSink.Dispose();
                _currentSink = null;
            }

            var sessionSink = new GrpcSessionSink();
            _core.RegisterSink(sessionSink);
            _currentSink = sessionSink;

            return StreamWithCleanup(sessionSink, ct);
        }
    }

    private async IAsyncEnumerable<AppStateSnapshot> StreamWithCleanup(GrpcSessionSink sink, CancellationToken ct)
    {
        try
        {
            // Core에서 생성되는 스냅샷(AppStateSnapshot)을 읽어서
            await foreach (var snapshot in sink.ReadStreamAsync(ct))
            {
                // [중요] 외부 통신용 모델(StateUpdate)로 변환하여 전송
                yield return snapshot;
            }
        }
        finally
        {
            sink.Dispose();
        }
    }

    public void Dispose()
    {
        _link.DirectCommandReceived -= OnDirectCommand;

        // 참조 해제 시 델리게이트가 일치하는지 확인
        if (_link.StreamProvider == ConnectSession)
        {
            _link.StreamProvider = null;
        }
    }
}