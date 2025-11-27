using SpeedPlayer.Shared.Models;
using SpeedPlayer.Shared.Services; // IControllerService가 있는 네임스페이스
using ProtoBuf.Grpc;

namespace SpeedPlayer.Network.Gui;

// [중요] 인터페이스 상속
public class RemoteServiceImpl : IControllerService
{
    private readonly ILogger<RemoteServiceImpl> _logger;

    // 이벤트를 통해 외부(Adapter)로 명령을 전달
    public event Action<ControlCommand>? DirectCommandReceived;

    // [중요] 생성자에서 Logger 주입 (Program.cs의 DI 컨테이너가 넣어줌)
    public RemoteServiceImpl(ILogger<RemoteServiceImpl> logger)
    {
        _logger = logger;
    }

    // Adapter로부터 상태 데이터를 받아오는 대리자
    // (참고: 반환 타입이 AppStateSnapshot이라면 StateUpdate로 변환이 필요할 수 있습니다.)
    public Func<CancellationToken, IAsyncEnumerable<AppStateSnapshot>>? StreamProvider { get; set; }

    /// <summary>
    /// 양방향 스트리밍 구현
    /// </summary>
    public async IAsyncEnumerable<AppStateSnapshot> ControlStream(
        IAsyncEnumerable<ControlCommand> commands,
        CallContext context = default)
    {
        // 1. [접속 확인] 클라이언트가 접속하면 이 줄이 실행됩니다.
        _logger.LogInformation("================================================");
        _logger.LogInformation($"[gRPC] New GUI Client Connected! (Peer: {context.ServerCallContext?.Peer})");
        _logger.LogInformation("================================================");

        // 1. [입력 처리] 클라이언트가 보내는 명령(commands)을 별도 태스크로 받습니다.
        //    (출력 스트림을 막지 않기 위해 Task.Run 사용)
        var inputLoop = Task.Run(async () =>
        {
            await foreach (var cmd in commands.WithCancellation(context.CancellationToken))
            {
                // 받은 명령을 Adapter로 전달
                DirectCommandReceived?.Invoke(cmd);
            }
        }, context.CancellationToken);

        // 2. [출력 처리] 클라이언트에게 상태(StateUpdate)를 실시간으로 보냅니다.
        if (StreamProvider != null)
        {
            // Adapter가 제공하는 스트림을 그대로 클라이언트에게 전달 (Relay)
            await foreach (var state in StreamProvider(context.CancellationToken))
            {
                yield return state;
            }
        }
        else
        {
            // 연결된 Adapter가 없으면 그냥 대기하다 종료
            await Task.Delay(1000, context.CancellationToken);
        }

        // 입력 루프가 끝날 때까지 기다리거나(선택), 스트림이 끊기면 자연스럽게 종료됩니다.
    }
}