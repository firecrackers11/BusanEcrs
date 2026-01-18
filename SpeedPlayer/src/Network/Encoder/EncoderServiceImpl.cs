using Grpc.Core;
using Microsoft.Extensions.Logging;
using SpeedPlayer.Protos;
using System.Net;
using System.Net.Sockets;
using Google.Protobuf; // ToByteArray() 확장 메서드용

public sealed class EncoderServiceImpl : EncoderService.EncoderServiceBase
{
    // [변경] gRPC 구독자 목록 대신 UDP 클라이언트 하나만 있으면 됩니다.
    private static readonly UdpClient _udpClient;
    private static readonly IPEndPoint _broadcastEndPoint;

    private const int UdpPort = 50100; 

    // 최신 상태 저장소
    private static ServerState _lastKnownState = new();
    private static readonly object _stateLock = new();

    private readonly ILogger<EncoderServiceImpl> _logger;

    // 정적 생성자에서 UDP 초기화
    static EncoderServiceImpl()
    {
        _udpClient = new UdpClient();
        _udpClient.EnableBroadcast = true; // 브로드캐스트 활성화
        _broadcastEndPoint = new IPEndPoint(IPAddress.Parse("192.168.0.255"), UdpPort);
    }

    public EncoderServiceImpl(ILogger<EncoderServiceImpl> logger)
    {
        _logger = logger;
    }

    // [gRPC 메서드] - UDP 모드에서는 사용하지 않음 (빈 껍데기로 유지 or 로그만 남김)
    // 클라이언트가 혹시 gRPC로 붙으려 해도 아무 일도 안 하고 그냥 리턴됨.
    public override Task ConnectStream(
        IAsyncStreamReader<EncoderState> requestStream,
        IServerStreamWriter<ServerState> responseStream,
        ServerCallContext context)
    {
        _logger.LogWarning("[EncoderService] Client tried to connect via gRPC, but System is in UDP Mode. Ignoring.");
        return Task.CompletedTask;
    }

    /// <summary>
    /// [핵심] 상태를 업데이트하고 UDP로 쏘는 메서드
    /// 기존 시그니처 유지 (호출부 수정 최소화)
    /// </summary>
    public static async Task BroadcastStateAsync(
        Action<ServerState> updateAction,
        ILogger? logger = null,
        int perEncoderTimeoutMs = 2000,      // UDP에선 미사용 (호환성 유지용)
        int maxConsecutiveFailuresToDrop = 20 // UDP에선 미사용 (호환성 유지용)
    )
    {
        try
        {
            byte[] data;

            // 1. 상태 업데이트 (Lock 보호)
            lock (_stateLock)
            {
                var newState = _lastKnownState.Clone();
                
                // 상태 변경 로직 실행
                updateAction(newState);

                // [중요] 버전을 현재 시간(Ticks)으로 강제 설정
                // 서버 재부팅, 스위치 리셋 상관없이 시간은 항상 미래로 흐르므로 
                // 클라이언트가 "최신 패킷"임을 무조건 인지하게 됨.
                newState.StateVersion = DateTime.UtcNow.Ticks;

                _lastKnownState = newState;
                
                // Protobuf 직렬화
                data = newState.ToByteArray();
            }

            // 2. UDP 브로드캐스트 (Fire and Forget)
            // 연결 여부 확인 X, 에러 처리 X, 그냥 던짐
            await _udpClient.SendAsync(data, data.Length, _broadcastEndPoint);
        }
        catch (Exception ex)
        {
            // UDP 전송 실패는 보통 네트워크 인터페이스가 아예 없을 때 발생
            // 로그만 남기고 무시 (다음 85ms 뒤에 또 쏠 거니까)
            logger?.LogError(ex, "[UDP] Broadcast failed.");
        }
    }
}