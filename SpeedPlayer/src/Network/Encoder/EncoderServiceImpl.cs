using Grpc.Core;
using SpeedPlayer.Protos;
using System.Collections.Concurrent;

public class EncoderServiceImpl : EncoderService.EncoderServiceBase
{
    public static event Action<string, bool>? OnEncoderConnectionChanged;
    // 접속한 인코더 관리 (Key: EncoderName, Value: Stream Writer)
    private static readonly ConcurrentDictionary<string, IServerStreamWriter<EncoderCommand>> _connectedEncoders = new();

    public override async Task ConnectStream(
        IAsyncStreamReader<EncoderEvent> requestStream,
        IServerStreamWriter<EncoderCommand> responseStream,
        ServerCallContext context)
    {
        string? currentEncoderName = null;

        try
        {
            // 인코더로부터 메시지 수신 대기
            await foreach (var evt in requestStream.ReadAllAsync())
            {
                if (evt.Type == EncoderEvent.Types.EventType.Connected)
                {
                    currentEncoderName = evt.EncoderName;

                    // [수정] 중요: 딕셔너리에 스트림 저장 로직 추가!
                    // 이미 존재한다면 제거 후 갱신 (재접속 처리)
                    if (_connectedEncoders.ContainsKey(currentEncoderName))
                    {
                        _connectedEncoders.TryRemove(currentEncoderName, out _);
                    }

                    if (_connectedEncoders.TryAdd(currentEncoderName, responseStream))
                    {
                        Console.WriteLine($"Encoder Registered: {currentEncoderName}");
                        OnEncoderConnectionChanged?.Invoke(currentEncoderName, true);
                    }
                }
                else
                {
                    Console.WriteLine($"Event from {evt.EncoderName}: {evt.Type}");
                    // TODO: 인코더 상태 업데이트 로직 (EncodingCompleted 등)
                }
            }
        }
        catch (OperationCanceledException) { /* 연결 끊김 */ }
        finally
        {
            if (currentEncoderName != null)
            {
                _connectedEncoders.TryRemove(currentEncoderName, out _);
                Console.WriteLine($"Encoder Disconnected: {currentEncoderName}");
            }
        }
    }

    // 플레이어 내부 로직에서 특정 인코더에게 명령 전송
    public static async Task SendCommandAsync(string encoderName, EncoderCommand cmd)
    {
        if (_connectedEncoders.TryGetValue(encoderName, out var stream))
        {
            try
            {
                await stream.WriteAsync(cmd);
            }
            catch
            {
                // 전송 실패 시 처리
            }
        }
    }

    // 전체 방송 (Broadcast)
    public static async Task BroadcastCommandAsync(EncoderCommand cmd)
    {
        // 연결된 모든 인코더에게 병렬로 전송 시도
        var tasks = _connectedEncoders.Select(async pair =>
        {
            try
            {
                // 각 인코더 전송을 독립적으로 수행
                await pair.Value.WriteAsync(cmd);
            }
            catch (Exception ex)
            {
                // 특정 인코더 연결이 끊겨도 나머지는 전송되어야 함
                Console.WriteLine($"Failed to send to {pair.Key}: {ex.Message}");
                // 필요시 여기서 딕셔너리에서 제거 로직 추가
            }
        });

        // 모든 전송이 끝날 때까지 기다리지만(Task.WhenAll),
        // CoreBackend에서는 이 메서드 자체를 Task.Run으로 호출하므로 비디오 루프는 안전함.
        await Task.WhenAll(tasks);
    }
}