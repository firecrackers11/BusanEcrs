using Grpc.Core;
using SpeedPlayer.Protos;
using System.Collections.Concurrent;

public class EncoderServiceImpl : EncoderService.EncoderServiceBase
{
    // 현재 접속 중인 인코더들에게 상태를 보내기 위한 큐/채널 관리
    // Key: EncoderName, Value: ResponseStream Wrapper
    private static readonly ConcurrentDictionary<string, IServerStreamWriter<ServerState>> _subscribers = new();
    
    // 현재 서버의 최신 상태 보관 (새로 접속한 인코더에게 즉시 보내기 위함)
    private static ServerState _lastKnownState = new();
    private static readonly object _stateLock = new();

    private ILogger<EncoderServiceImpl> _logger;
    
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
        string peer = context.Peer; // 접속한 클라이언트의 IP 주소 등 식별자

        // [로그 1] 접속 시도 알림
        Console.WriteLine($"[Server] Connection request from: {peer}");

        try
        {
            // 1. 초기 접속 시 현재 최신 상태를 즉시 전송 (State Re-sync)
            ServerState initialState;
            lock (_stateLock)
            {
                initialState = _lastKnownState.Clone();
            }

            await responseStream.WriteAsync(initialState);

            // [로그 2] 초기 상태 전송 완료
            Console.WriteLine($"[Server] Initial state sent to {peer}. Waiting for encoder name...");

            // 2. 클라이언트(인코더)로부터 오는 상태(EncoderState) 수신 루프
            await foreach (var clientState in requestStream.ReadAllAsync())
            {
                // 인코더 이름 식별 (최초 1회 혹은 변경 시)
                if (!string.IsNullOrEmpty(clientState.EncoderName))
                {
                    // 이름이 처음 등록되거나 변경되었을 때만 로그 출력
                    if (currentEncoderName != clientState.EncoderName)
                    {
                        currentEncoderName = clientState.EncoderName;
                        _logger.LogInformation("[Server] Encoder Registered: '{CurrentEncoderName}' (at {Peer})", currentEncoderName, peer);
                    }

                    _subscribers.AddOrUpdate(currentEncoderName, responseStream, (k, v) => responseStream);

                    // (선택) 상태 수신 확인 로그 (너무 자주 찍힐 수 있으므로 필요시 주석 해제)
                    // Console.WriteLine($"[Server] Received State from {currentEncoderName}: Rec={clientState.IsRecording}");
                }
            }
        }
        catch (OperationCanceledException)
        {
            _logger.LogError("[Server] Operation Canceled (Client disconnected): {Peer}", peer);
        }
        catch (Exception ex)
        {
            // [로그 3] 예외 발생 시 (매우 중요)
            _logger.LogError("[Server] Error with connection {Peer}: {Exception}", peer, ex);
        }
        finally
        {
            if (currentEncoderName != null)
            {
                _subscribers.TryRemove(currentEncoderName, out _);
                _logger.LogInformation("[Server] Encoder Disconnected and Removed: {currentEncoderName}", currentEncoderName);
            }
            else
            {
                _logger.LogInformation("[Server] Unknown Connection Disconnected: {peer}", peer);
            }
        }
    }

    // [CoreBackend에서 호출] 서버 상태가 변경되었음을 알림
    public static async Task BroadcastStateAsync(Action<ServerState> updateAction)
    {
        ServerState newState;

        // 1. 상태 업데이트 (Thread-safe)
        lock (_stateLock)
        {
            updateAction(_lastKnownState);
            
            // 버전 자동 증가 (변경이 있을 때마다 버전업)
            _lastKnownState.StateVersion++;
            
            // 복사본 생성 (전송 중 변경 방지)
            newState = _lastKnownState.Clone();
        }

        // 2. 모든 구독자에게 비동기 전송
        // (실제 프로덕션에서는 블로킹 방지를 위해 Channel 등을 사용하는 것이 좋음)
        var tasks = _subscribers.Select(async pair =>
        {
            try
            {
                await pair.Value.WriteAsync(newState);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Failed to send state to {pair.Key}: {ex.Message}");
                _subscribers.TryRemove(pair.Key, out _);
            }
        });

        await Task.WhenAll(tasks);
    }
}