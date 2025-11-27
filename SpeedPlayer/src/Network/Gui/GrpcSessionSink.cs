using SpeedPlayer.Core.Interfaces;
using SpeedPlayer.Core.Models;
using SpeedPlayer.Shared.Models;
using System.Threading.Channels;

namespace SpeedPlayer.Network.Gui;

/// <summary>
/// 역할: Core에서 발생한 상태 변경을 받아서 -> gRPC가 가져갈 수 있도록 보관하는 '우체통'
/// </summary>
public sealed class GrpcSessionSink : IUiSink, IDisposable
{
    // 데이터를 임시로 저장할 큐 (Thread-safe)
    private readonly Channel<AppStateSnapshot> _channel;

    public GrpcSessionSink()
    {
        // Unbounded: 큐 크기 무제한 (메모리 주의, 필요시 Bounded 사용 가능)
        // SingleReader: 읽는 놈은 gRPC 하나뿐임 (최적화 옵션)
        _channel = Channel.CreateUnbounded<AppStateSnapshot>(new UnboundedChannelOptions
        {
            SingleReader = true,
            SingleWriter = true
        });
    }

    // [Core가 호출] "자, 상태 변했으니 받아라" (Push)
    public void OnState(object state)
    {
        // Core의 state(object)를 통신용 메시지(AppStateSnapshot)로 변환
        if (state is AppStateSnapshot snapshot)
        {
            // 채널에 집어넣음 (비동기적으로 처리되므로 Core를 블로킹하지 않음)
            _channel.Writer.TryWrite(snapshot);
        }
    }

    // [Core가 호출] 명령 결과 처리 (필요 시 구현)
    public void OnCommandResult(ControlCommand cmd, ControlResult result)
    {
        // 지금은 상태 동기화가 중요하므로 생략하거나 로깅만 처리
    }

    // [gRPC 서비스가 호출] "쌓인 데이터 내놔라" (Pull)
    // 이 메서드는 gRPC 연결이 유지되는 동안 계속 데이터를 리턴해줍니다.
    public IAsyncEnumerable<AppStateSnapshot> ReadStreamAsync(CancellationToken ct)
    {
        // 채널에 데이터가 들어올 때까지 기다렸다가, 들어오면 즉시 꺼내줌
        return _channel.Reader.ReadAllAsync(ct);
    }

    // 연결이 끊어지거나 종료될 때 채널 닫기
    public void Dispose()
    {
        _channel.Writer.TryComplete();
    }
}
