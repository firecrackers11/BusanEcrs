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

public sealed class ControllerClient : IDisposable
{
    private readonly string _serverAddress;
    private readonly GuiSink _sink;
    private readonly Channel<ControlCommand> _commandChannel;
    private GrpcChannel? _channel;
    private CancellationTokenSource? _cancellationTokenSource;
    private Task? _connectionLoopTask; // 루프 태스크

    // [추가] 연결 상태 변경 알림 이벤트
    public event Action<bool>? ConnectionStatusChanged;

    private bool _isConnected;
    public bool IsConnected
    {
        get => _isConnected;
        private set
        {
            if (_isConnected != value)
            {
                _isConnected = value;
                ConnectionStatusChanged?.Invoke(_isConnected);
            }
        }
    }

    public ControllerClient(string serverAddress, GuiSink sink)
    {
        _serverAddress = serverAddress;
        _sink = sink;
        _commandChannel = Channel.CreateUnbounded<ControlCommand>();
    }

    public void SendCommand(ControlCommand command)
    {
        if (!IsConnected) return;
        _commandChannel.Writer.TryWrite(command);
    }

    // [수정] 연결 루프 시작 메서드
    public void StartConnectionLoop()
    {
        if (_connectionLoopTask != null) return; // 이미 실행 중

        _cancellationTokenSource = new CancellationTokenSource();

        // 백그라운드에서 계속 연결을 시도하는 루프 실행
        _connectionLoopTask = Task.Run(() => ConnectionLoop(_cancellationTokenSource.Token));
    }

    // [추가] 재접속 로직이 포함된 무한 루프
    private async Task ConnectionLoop(CancellationToken token)
    {
        Console.WriteLine("🔄 연결 관리 루프 시작");

        while (!token.IsCancellationRequested)
        {
            try
            {
                // 채널이 닫혀있으면 다시 생성
                if (_channel == null || _channel.State == Grpc.Core.ConnectivityState.Shutdown)
                {
                    _channel = GrpcChannel.ForAddress(_serverAddress, new GrpcChannelOptions
                    {
                        MaxReceiveMessageSize = 10 * 1024 * 1024,
                        MaxSendMessageSize = 10 * 1024 * 1024,
                        ThrowOperationCanceledOnCancellation = true
                    });
                }

                Console.WriteLine($"🔗 서버 연결 시도: {_serverAddress}");
                var client = _channel.CreateGrpcService<IControllerService>();

                // 1. 스트림 객체 생성 (여기서는 아직 통신 안 함!)
                var commandStream = ReadCommands(token);
                var stateStream = client.ControlStream(commandStream, token);

                // [수정 전] 여기서 IsConnected = true를 했기 때문에 서버가 꺼져 있어도 통과했음
                // Console.WriteLine("✅ 서버 스트림 연결 성공!");

                // 2. 실제 데이터 수신 대기 (여기서 실제 접속 시도 발생)
                await foreach (var state in stateStream.WithCancellation(token))
                {
                    // [수정 후] 첫 데이터를 무사히 받아야 진짜 연결된 것임
                    if (!IsConnected)
                    {
                        Console.WriteLine("✅ 서버 스트림 데이터 수신 시작 (진짜 연결됨!)");
                        IsConnected = true;
                    }

                    _sink.OnState(state);
                }
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                // 서버가 꺼져있으면 await foreach 진입 시점(또는 도중)에 여기로 튀게 됨
                Console.WriteLine($"⚠️ 연결 시도 실패 또는 끊김: {ex.Message}");
            }
            finally
            {
                // 루프를 빠져나왔다는 건 끊겼다는 뜻
                if (IsConnected)
                {
                    Console.WriteLine("❌ 서버 연결 끊김 처리");
                    IsConnected = false;
                }
            }

            if (!token.IsCancellationRequested)
            {
                Console.WriteLine("⏳ 3초 후 재접속 시도...");
                await Task.Delay(3000, token);
            }
        }
    }

    private async IAsyncEnumerable<ControlCommand> ReadCommands(
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var reader = _commandChannel.Reader;
        while (await reader.WaitToReadAsync(cancellationToken))
        {
            while (reader.TryRead(out var command))
            {
                yield return command;
            }
        }
    }

    public void Dispose()
    {
        _cancellationTokenSource?.Cancel();
        _connectionLoopTask?.Wait(TimeSpan.FromSeconds(1));

        _channel?.Dispose();
        _cancellationTokenSource?.Dispose();
        IsConnected = false;
    }
}