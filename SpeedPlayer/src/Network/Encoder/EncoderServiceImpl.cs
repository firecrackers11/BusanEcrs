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
    // EncoderServiceImpl.cs

    // EncoderServiceImpl.cs

    public static async Task BroadcastStateAsync(Action<ServerState> updateAction)
    {
        // 1. 현재 최신 상태를 복제 (기존 상태를 기반으로 수정하기 위해)
        ServerState newState = _lastKnownState.Clone();

        // [중요] 2. 매개변수로 받은 업데이트 로직을 실제로 실행
        // 이 줄이 있어야 외부에서 요청한 변경사항(녹화 시작, 랩타임 갱신 등)이 반영됩니다.
        updateAction(newState);

        // 3. 변경된 상태를 메모리에 저장 (다음 호출을 위해)
        _lastKnownState = newState;

        // 4. 모든 인코더에게 병렬 전송 (타임아웃 적용)
        var tasks = _subscribers.Select(async pair =>
        {
            try
            {
                // 근거리 통신이므로 200ms(0.2초)로 타임아웃 설정
                using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(200));
            
                // gRPC 전송 시도 (.WaitAsync는 .NET 6 이상에서 지원)
                await pair.Value.WriteAsync(newState).WaitAsync(cts.Token);
            }
            catch (TimeoutException)
            {
                // 0.2초 무응답 시 즉시 포기하여 서버 멈춤 방지
                Console.WriteLine($"[Timeout] {pair.Key} is slow/disconnected. Skipping...");
            
                // (선택사항) 계속 타임아웃 나면 명단에서 제거
                // _subscribers.TryRemove(pair.Key, out _); 
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[Error] Failed to send to {pair.Key}: {ex.Message}");
            }
        });

        // 모든 전송 작업이 끝날 때까지 대기 (최대 0.2초 소요)
        await Task.WhenAll(tasks);
    }
}