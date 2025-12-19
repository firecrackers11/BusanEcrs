using Grpc.Core;
using Microsoft.Extensions.Logging;
using SpeedPlayer.Protos;
using System.Collections.Concurrent;

public sealed class EncoderServiceImpl : EncoderService.EncoderServiceBase
{
    private sealed class Subscriber
    {
        public IServerStreamWriter<ServerState> Stream { get; }
        public SemaphoreSlim WriteGate { get; } = new(1, 1);
        public int ConsecutiveFailures;

        public Subscriber(IServerStreamWriter<ServerState> stream)
        {
            Stream = stream;
        }
    }

    // Key: EncoderName
    private static readonly ConcurrentDictionary<string, Subscriber> _subscribers = new();

    // 최신 상태(새 접속 인코더에게 즉시 전달)
    private static ServerState _lastKnownState = new();
    private static readonly object _stateLock = new();

    private readonly ILogger<EncoderServiceImpl> _logger;

    public EncoderServiceImpl(ILogger<EncoderServiceImpl> logger)
    {
        _logger = logger;
    }

    public override async Task ConnectStream(
        IAsyncStreamReader<EncoderState> requestStream,
        IServerStreamWriter<ServerState> responseStream,
        ServerCallContext context)
    {
        string? currentEncoderName = null;
        var peer = context.Peer;

        try
        {
            // 1) 초기 상태 즉시 전송
            ServerState initialState;
            lock (_stateLock)
            {
                initialState = _lastKnownState.Clone();
            }

            await responseStream.WriteAsync(initialState);
            _logger.LogInformation("[EncoderService] Initial state sent to {Peer}. Waiting for encoder states...", peer);

            // 2) 인코더에서 들어오는 상태 수신
            await foreach (var clientState in requestStream.ReadAllAsync(context.CancellationToken))
            {
                if (!string.IsNullOrWhiteSpace(clientState.EncoderName))
                {
                    // 이름이 새로 들어왔거나 바뀌면 등록/갱신
                    if (currentEncoderName != clientState.EncoderName)
                    {
                        currentEncoderName = clientState.EncoderName;
                        _subscribers[currentEncoderName] = new Subscriber(responseStream);
                        _logger.LogInformation("[EncoderService] Encoder registered: {Encoder} ({Peer})", currentEncoderName, peer);
                    }
                }

                // 여기서 clientState를 이용해 서버 내부 상태를 갱신하고 싶다면 갱신 로직 추가 가능
                // (현재 파일의 역할이 "서버 -> 인코더 상태 브로드캐스트"가 핵심이라면 비워둬도 OK)
            }
        }
        catch (OperationCanceledException)
        {
            // 정상적인 연결 종료/취소 케이스가 대부분
            _logger.LogInformation("[EncoderService] Stream cancelled: {Encoder} ({Peer})", currentEncoderName ?? "unknown", peer);
        }
        catch (RpcException ex) when (ex.StatusCode is StatusCode.Cancelled or StatusCode.Unavailable)
        {
            _logger.LogInformation("[EncoderService] Stream ended: {Encoder} ({Peer}) - {Status}",
                currentEncoderName ?? "unknown", peer, ex.StatusCode);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "[EncoderService] Stream error: {Encoder} ({Peer})", currentEncoderName ?? "unknown", peer);
        }
        finally
        {
            if (!string.IsNullOrWhiteSpace(currentEncoderName) &&
                _subscribers.TryRemove(currentEncoderName, out var removed))
            {
                try { removed.WriteGate.Dispose(); } catch { /* ignore */ }
                _logger.LogInformation("[EncoderService] Encoder removed: {Encoder} ({Peer})", currentEncoderName, peer);
            }
        }
    }

    /// <summary>
    /// 서버 상태를 업데이트하고, 접속 중인 모든 인코더로 브로드캐스트
    /// </summary>
    public static async Task BroadcastStateAsync(
        Action<ServerState> updateAction,
        ILogger? logger = null,
        // [수정] 200 -> 2000 (2초 기다림)
        int perEncoderTimeoutMs = 2000, 
        // [수정] 3 -> 20 (20번 연속 실패해야만 연결 끊음)
        int maxConsecutiveFailuresToDrop = 20)
    {
        // 1) 최신 상태 업데이트 (락으로 보호)
        ServerState newState;
        lock (_stateLock)
        {
            newState = _lastKnownState.Clone();
            updateAction(newState);
            _lastKnownState = newState;
        }

        if (_subscribers.IsEmpty)
            return;

        // 2) 인코더들에게 전송 (각 인코더 스트림은 동시 WriteAsync 금지)
        var tasks = _subscribers.Select(async kvp =>
        {
            var name = kvp.Key;
            var sub = kvp.Value;

            using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(perEncoderTimeoutMs));

            try
            {
                // 이전 전송이 밀려있으면 여기서 기다리다가 타임아웃으로 탈락 처리
                await sub.WriteGate.WaitAsync(cts.Token);

                try
                {
                    // 안전하게 Clone 해서 전송 (추후 코드 확장에도 안전)
                    var msg = newState.Clone();
                    await sub.Stream.WriteAsync(msg, cts.Token);
                }
                finally
                {
                    sub.WriteGate.Release();
                }

                // 성공 시 실패 카운터 리셋
                sub.ConsecutiveFailures = 0;
            }
            catch (OperationCanceledException)
            {
                // 타임아웃(또는 외부 취소)이면 실패 카운트 증가
                sub.ConsecutiveFailures++;
                logger?.LogWarning("[EncoderService] Timeout sending to {Encoder}. failures={Failures}",
                    name, sub.ConsecutiveFailures);
            }
            catch (Exception ex)
            {
                sub.ConsecutiveFailures++;
                logger?.LogWarning(ex, "[EncoderService] Failed sending to {Encoder}. failures={Failures}",
                    name, sub.ConsecutiveFailures);
            }

            // 반복 실패 시 제거
            if (sub.ConsecutiveFailures >= maxConsecutiveFailuresToDrop)
            {
                if (_subscribers.TryRemove(name, out var removed))
                {
                    try { removed.WriteGate.Dispose(); } catch { /* ignore */ }
                    logger?.LogWarning("[EncoderService] Dropped encoder {Encoder} due to repeated send failures.", name);
                }
            }
        });

        await Task.WhenAll(tasks);
    }
}
