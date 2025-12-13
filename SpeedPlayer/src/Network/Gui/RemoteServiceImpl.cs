using SpeedPlayer.Shared.Models;
using SpeedPlayer.Shared.Services;
using System.Runtime.CompilerServices;
using Microsoft.Extensions.Logging;

namespace SpeedPlayer.Network.Gui;

public class RemoteServiceImpl : IControllerService
{
    private readonly ILogger<RemoteServiceImpl> _logger;

    public event Action<ControlCommand>? DirectCommandReceived;
    public Func<CancellationToken, IAsyncEnumerable<AppStateSnapshot>>? StreamProvider { get; set; }

    public RemoteServiceImpl(ILogger<RemoteServiceImpl> logger)
    {
        _logger = logger;
    }

    public async IAsyncEnumerable<AppStateSnapshot> ControlStream(
        IAsyncEnumerable<ControlCommand> commands,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var peer = "Unknown Client"; // 컨텍스트에서 피어 정보를 가져올 수 있다면 더 좋습니다.
        _logger.LogInformation($"[gRPC] New GUI Client Connected! ({peer})");

        // 1. 입력 처리 (클라이언트 -> 서버)
        // Task.Run으로 별도 스레드 풀에서 실행하되, 예외 처리를 강화합니다.
        var inputLoop = Task.Run(async () =>
        {
            try
            {
                await foreach (var cmd in commands.WithCancellation(cancellationToken))
                {
                    // 연결이 끊긴 상태에서 들어오는 명령 방지 로그
                    if (cancellationToken.IsCancellationRequested) break;

                    _logger.LogInformation($"📥 Command received: {cmd.CommandId}");
                    
                    // 이벤트 핸들러 내부 에러가 루프를 멈추지 않도록 보호
                    try 
                    {
                        DirectCommandReceived?.Invoke(cmd);
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, $"Error executing command {cmd.CommandId}");
                    }
                }
            }
            catch (OperationCanceledException)
            {
                _logger.LogWarning("[Input] Input stream cancelled by client.");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "[Input] Error processing input stream.");
            }
            finally
            {
                _logger.LogInformation("[Input] Input loop finished.");
            }
        }, cancellationToken);

        // 2. 출력 처리 (서버 -> 클라이언트)
        // finally 블록을 사용하여 어떤 이유로든 스트림이 종료될 때 inputLoop도 함께 정리되도록 보장합니다.
        try
        {
            if (StreamProvider != null)
            {
                _logger.LogInformation("📤 Starting state stream...");
                int count = 0;

                // StreamProvider 실행 중 에러가 발생해도 finally로 넘어갑니다.
                await foreach (var state in StreamProvider(cancellationToken))
                {
                    count++;
                    if (count % 30 == 0) _logger.LogDebug($"Streamed {count} states");
                    yield return state;
                }
            }
            else
            {
                _logger.LogWarning("No StreamProvider configured - keeping connection alive.");
                await Task.Delay(Timeout.Infinite, cancellationToken);
            }
        }
        finally
        {
            // [중요] 메서드가 종료되기 전에 입력 루프가 확실히 끝날 때까지 기다려줍니다.
            // 이렇게 해야 리소스가 깔끔하게 정리되고 다음 재연결 시 꼬이지 않습니다.
            if (!inputLoop.IsCompleted)
            {
                _logger.LogInformation("Waiting for input loop to finish...");
                try
                {
                    // 이미 캔슬 토큰이 발동되었으므로 inputLoop는 곧 종료됩니다.
                    await inputLoop.WaitAsync(TimeSpan.FromSeconds(5), cancellationToken);
                }
                catch { /* Ignore wait errors */ }
            }

            _logger.LogInformation($"[gRPC] Client Disconnected. (InputTaskStatus: {inputLoop.Status})");
        }
    }
}