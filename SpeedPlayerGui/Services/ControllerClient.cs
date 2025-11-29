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
/// gRPC 컨트롤러 클라이언트 - CancellationToken 버전
/// (DefaultProxyCache 초기화 오류 해결)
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
    /// 명령 전송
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

            // [중요] protobuf-net.Grpc 클라이언트 생성
            // 여기서 TypeInitializationException이 발생할 수 있음
            Console.WriteLine("📡 gRPC 서비스 클라이언트 생성 중...");

            IControllerService client;
            try
            {
                client = _channel.CreateGrpcService<IControllerService>();
                Console.WriteLine("✅ gRPC 서비스 클라이언트 생성 완료!");
            }
            catch (TypeInitializationException ex)
            {
                Console.WriteLine("❌❌❌ protobuf-net.Grpc 초기화 실패! ❌❌❌");
                Console.WriteLine($"실패한 타입: {ex.TypeName}");

                if (ex.InnerException != null)
                {
                    Console.WriteLine($"내부 예외 타입: {ex.InnerException.GetType().Name}");
                    Console.WriteLine($"내부 예외 메시지: {ex.InnerException.Message}");
                    Console.WriteLine();
                    Console.WriteLine("가능한 해결 방법:");
                    Console.WriteLine("1. NuGet 패키지 업데이트:");
                    Console.WriteLine("   dotnet add package protobuf-net.Grpc --version 1.1.1");
                    Console.WriteLine("2. IControllerService 인터페이스 확인");
                    Console.WriteLine("3. 공유 프로젝트의 모델 클래스 [ProtoContract] 속성 확인");
                    Console.WriteLine();
                }
                throw;
            }

            // 양방향 스트리밍 시작
            _streamTask = Task.Run(async () =>
            {
                try
                {
                    Console.WriteLine("📡 gRPC 스트리밍 시작...");

                    var commandStream = ReadCommands(_cancellationTokenSource.Token);

                    // [중요] CancellationToken 버전 사용
                    var stateStream = client.ControlStream(
                        commandStream,
                        _cancellationTokenSource.Token);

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

                    if (ex.StatusCode == Grpc.Core.StatusCode.Unavailable)
                    {
                        Console.WriteLine("💡 서버에 연결할 수 없습니다. 서버가 실행 중인지 확인하세요.");
                    }
                    else if (ex.StatusCode == Grpc.Core.StatusCode.Unimplemented)
                    {
                        Console.WriteLine("💡 서비스가 구현되지 않았습니다. 서버 설정을 확인하세요.");
                    }

                    IsConnected = false;
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"❌ gRPC 스트림 오류: {ex.GetType().Name}");
                    Console.WriteLine($"   메시지: {ex.Message}");

                    if (ex.InnerException != null)
                    {
                        Console.WriteLine($"   내부 예외: {ex.InnerException.GetType().Name}");
                        Console.WriteLine($"   내부 메시지: {ex.InnerException.Message}");
                    }

                    IsConnected = false;
                }
            }, _cancellationTokenSource.Token);

            // 연결 안정화 대기
            await Task.Delay(500);
            IsConnected = true;
            Console.WriteLine("✅ 서버 연결 성공!");
        }
        catch (TypeInitializationException)
        {
            // 이미 위에서 처리했으므로 다시 throw
            IsConnected = false;
            throw;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"❌ 연결 실패: {ex.GetType().Name}");
            Console.WriteLine($"   메시지: {ex.Message}");
            IsConnected = false;
            throw;
        }
    }

    /// <summary>
    /// 명령 스트림 읽기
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