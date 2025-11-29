using SpeedPlayer.Shared.Models;
using SpeedPlayer.Shared.Services;
using System.Runtime.CompilerServices;
using Microsoft.Extensions.Logging;

namespace SpeedPlayer.Network.Gui;

/// <summary>
/// gRPC 서비스 구현 - CancellationToken 버전
/// </summary>
public class RemoteServiceImpl : IControllerService
{
    private readonly ILogger<RemoteServiceImpl> _logger;

    public event Action<ControlCommand>? DirectCommandReceived;
    public Func<CancellationToken, IAsyncEnumerable<AppStateSnapshot>>? StreamProvider { get; set; }

    public RemoteServiceImpl(ILogger<RemoteServiceImpl> logger)
    {
        _logger = logger;
    }

    /// <summary>
    /// 양방향 스트리밍 구현
    /// </summary>
    public async IAsyncEnumerable<AppStateSnapshot> ControlStream(
        IAsyncEnumerable<ControlCommand> commands,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        _logger.LogInformation("================================================");
        _logger.LogInformation("[gRPC] New GUI Client Connected!");
        _logger.LogInformation("================================================");

        // 1. 입력 처리 (클라이언트 -> 서버)
        var inputLoop = Task.Run(async () =>
        {
            try
            {
                await foreach (var cmd in commands.WithCancellation(cancellationToken))
                {
                    _logger.LogInformation($"📥 Command received: {cmd.CommandId}");
                    DirectCommandReceived?.Invoke(cmd);
                }

                _logger.LogInformation("Input stream completed");
            }
            catch (OperationCanceledException)
            {
                _logger.LogInformation("Input stream cancelled");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error processing input stream");
            }
        }, cancellationToken);

        // 2. 출력 처리 (서버 -> 클라이언트)
        if (StreamProvider != null)
        {
            _logger.LogInformation("📤 Starting state stream...");

            int count = 0;
            await foreach (var state in StreamProvider(cancellationToken))
            {
                count++;

                if (count % 30 == 0) // 초당 1회 로깅 (30fps 기준)
                {
                    _logger.LogDebug($"Streamed {count} states");
                }

                yield return state;
            }

            _logger.LogInformation($"State stream completed ({count} states sent)");
        }
        else
        {
            _logger.LogWarning("No StreamProvider configured - waiting indefinitely");

            // StreamProvider가 없으면 연결 유지만 하고 대기
            try
            {
                await Task.Delay(Timeout.Infinite, cancellationToken);
            }
            catch (OperationCanceledException)
            {
                _logger.LogInformation("Stream cancelled while waiting");
            }
        }

        _logger.LogInformation("================================================");
        _logger.LogInformation("[gRPC] Client Disconnected");
        _logger.LogInformation("================================================");
    }
}