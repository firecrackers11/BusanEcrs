using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using Grpc.Net.Client;
using ProtoBuf.Grpc.Client;
using SpeedPlayer.Shared.Models;
using SpeedPlayer.Shared.Services;

namespace SpeedPlayerGui.Services;

/// <summary>
/// gRPC 컨트롤러 클라이언트 (Proto 파일 없이 C# 코드만 사용)
/// </summary>
public sealed class ControllerClient : IDisposable
{
    private readonly string _serverAddress;
    private readonly GuiSink _sink;
    private readonly Channel<ControlCommand> _commandChannel;
    private GrpcChannel? _channel;
    private CancellationTokenSource? _cancellationTokenSource;
    private Task? _streamTask;

    public bool IsConnected { get; private set; }

    public ControllerClient(string serverAddress, GuiSink sink)
    {
        _serverAddress = serverAddress;
        _sink = sink;
        _commandChannel = Channel.CreateUnbounded<ControlCommand>();
    }

    /// <summary>
    /// 명령 전송 (외부에서 호출)
    /// </summary>
    public void SendCommand(ControlCommand command)
    {
        if (!IsConnected)
        {
            Console.WriteLine($"⚠️ 서버에 연결되지 않음 - 명령 무시: {command.CommandId}");
            return;
        }

        if (!_commandChannel.Writer.TryWrite(command))
        {
            Console.WriteLine($"⚠️ 명령 큐 쓰기 실패: {command.CommandId}");
        }
    }

    /// <summary>
    /// 서버에 연결
    /// </summary>
    public async Task ConnectAsync()
    {
        try
        {
            Console.WriteLine($"🔗 서버 연결 시도: {_serverAddress}");

            // gRPC 채널 생성
            _channel = GrpcChannel.ForAddress(_serverAddress, new GrpcChannelOptions
            {
                MaxReceiveMessageSize = 10 * 1024 * 1024, // 10MB
                MaxSendMessageSize = 10 * 1024 * 1024,
                ThrowOperationCanceledOnCancellation = true
            });

            _cancellationTokenSource = new CancellationTokenSource();

            // protobuf-net.Grpc: C# 인터페이스로 클라이언트 생성
            var client = _channel.CreateGrpcService<IControllerService>();

            // 양방향 스트리밍 시작
            _streamTask = Task.Run(async () =>
            {
                try
                {
                    Console.WriteLine("📡 gRPC 스트리밍 시작...");

                    var commandStream = ReadCommands(_cancellationTokenSource.Token);
                    var stateStream = client.ControlStream(commandStream);

                    // 상태 업데이트 수신
                    await foreach (var state in stateStream.WithCancellation(_cancellationTokenSource.Token))
                    {
                        Console.WriteLine($"✅ 상태 수신: IsPlaying={state.IsPlaying}");
                        _sink.OnState(state);
                    }

                    Console.WriteLine("⚠️ 서버 스트림 종료");
                }
                catch (OperationCanceledException)
                {
                    Console.WriteLine("ℹ️ 연결 정상 종료");
                }
                catch (Grpc.Core.RpcException ex)
                {
                    Console.WriteLine($"❌ gRPC 오류: {ex.StatusCode} - {ex.Message}");
                    IsConnected = false;
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"❌ gRPC 스트림 오류: {ex.GetType().Name} - {ex.Message}");
                    Console.WriteLine($"Stack: {ex.StackTrace}");
                    IsConnected = false;
                }
            }, _cancellationTokenSource.Token);

            // 연결 안정화 대기
            await Task.Delay(500);
            IsConnected = true;
            Console.WriteLine("✅ 서버 연결 성공!");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"❌ 연결 실패: {ex.Message}");
            IsConnected = false;
            throw;
        }
    }

    /// <summary>
    /// 명령 스트림 읽기 (내부 채널에서)
    /// </summary>
    private async IAsyncEnumerable<ControlCommand> ReadCommands(
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var reader = _commandChannel.Reader;

        Console.WriteLine("📤 명령 전송 루프 시작");

        while (await reader.WaitToReadAsync(cancellationToken))
        {
            while (reader.TryRead(out var command))
            {
                Console.WriteLine($"📤 명령 전송: {command.CommandId} (IntValue={command.IntValue})");
                yield return command;
            }
        }

        Console.WriteLine("📤 명령 전송 루프 종료");
    }

    public void Dispose()
    {
        Console.WriteLine("🔌 연결 종료 중...");

        _cancellationTokenSource?.Cancel();
        _commandChannel.Writer.TryComplete();

        _streamTask?.Wait(TimeSpan.FromSeconds(2));
        _channel?.Dispose();
        _cancellationTokenSource?.Dispose();

        IsConnected = false;
        Console.WriteLine("✅ 연결 종료 완료");
    }
}