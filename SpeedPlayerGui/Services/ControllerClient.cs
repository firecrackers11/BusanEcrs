using System;
using System.Collections.Generic;
using System.Net.Http;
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
    private static int _http2SwitchOnce;

    private readonly string _serverAddress;
    private readonly GuiSink _sink;

    // 연결 안돼도 명령을 쌓아두기 (재연결되면 먼저 쭉 전송됨)
    private readonly Channel<ControlCommand> _commandChannel =
        Channel.CreateBounded<ControlCommand>(new BoundedChannelOptions(512)
        {
            SingleReader = true,
            SingleWriter = false,
            FullMode = BoundedChannelFullMode.DropOldest
        });

    private GrpcChannel? _channel;
    private CancellationTokenSource? _cts;
    private Task? _loopTask;

    public event Action<bool>? ConnectionStatusChanged;

    private bool _isConnected;
    public bool IsConnected
    {
        get => _isConnected;
        private set
        {
            if (_isConnected == value) return;
            _isConnected = value;
            ConnectionStatusChanged?.Invoke(value);
        }
    }

    public ControllerClient(string serverAddress, GuiSink sink)
    {
        _serverAddress = serverAddress;
        _sink = sink;

        // h2c(http://) 쓰는 경우 필요
        if (Interlocked.Exchange(ref _http2SwitchOnce, 1) == 0)
            AppContext.SetSwitch("System.Net.Http.SocketsHttpHandler.Http2UnencryptedSupport", true);
    }

    // ✅ 연결 여부와 무관하게 무조건 큐에 쌓기 (버리면 100% 다시 터집니다)
    public void SendCommand(ControlCommand command)
        => _commandChannel.Writer.TryWrite(command);

    public void StartConnectionLoop()
    {
        if (_loopTask != null) return;
        _cts = new CancellationTokenSource();
        _loopTask = Task.Run(() => ConnectionLoop(_cts.Token));
    }

    private async Task ConnectionLoop(CancellationToken token)
    {
        var backoffMs = 200;

        while (!token.IsCancellationRequested)
        {
            try
            {
                _channel ??= CreateChannel(_serverAddress);

                // “서버 살아있나”를 먼저 확인 (여기가 성공하면 IsConnected=true)
                await _channel.ConnectAsync(token).ConfigureAwait(false);

                IsConnected = true;
                backoffMs = 200;

                var client = _channel.CreateGrpcService<IControllerService>();
                var callToken = token;

                // 듀플렉스 스트림 시작
                var stateStream = client.ControlStream(ReadCommands(callToken), callToken);

                await foreach (var state in stateStream.WithCancellation(callToken).ConfigureAwait(false))
                {
                    _sink.OnState(state);
                }

                // 정상 종료(희박하지만) -> 연결 끊긴 것으로 처리
                throw new Exception("State stream completed");
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch
            {
                IsConnected = false;

                // 채널을 새로 만들어야 “호스트 재시작” 케이스가 더 안정적입니다.
                try { _channel?.Dispose(); } catch { /* ignore */ }
                _channel = null;

                // 재시도 backoff (최대 3초)
                var delay = Math.Min(backoffMs, 200);
                backoffMs = Math.Min(backoffMs * 2, 200);

                await Task.Delay(delay, token).ConfigureAwait(false);
            }
        }

        IsConnected = false;
    }

    private static GrpcChannel CreateChannel(string address)
    {
        var handler = new SocketsHttpHandler
        {
            EnableMultipleHttp2Connections = true,

            // 끊김 감지/재연결 체감 개선
            KeepAlivePingDelay = TimeSpan.FromSeconds(5),
            KeepAlivePingTimeout = TimeSpan.FromSeconds(5),
            PooledConnectionIdleTimeout = TimeSpan.FromMinutes(2),
            PooledConnectionLifetime = TimeSpan.FromMinutes(10),
        };

        return GrpcChannel.ForAddress(address, new GrpcChannelOptions
        {
            HttpHandler = handler,
            MaxReceiveMessageSize = 10 * 1024 * 1024,
            MaxSendMessageSize = 10 * 1024 * 1024,
            ThrowOperationCanceledOnCancellation = true
        });
    }

    private async IAsyncEnumerable<ControlCommand> ReadCommands([EnumeratorCancellation] CancellationToken ct)
    {
        while (await _commandChannel.Reader.WaitToReadAsync(ct).ConfigureAwait(false))
        {
            while (_commandChannel.Reader.TryRead(out var cmd))
                yield return cmd;
        }
    }

    public void Dispose()
    {
        try { _cts?.Cancel(); } catch { }
        try { _loopTask?.Wait(TimeSpan.FromSeconds(1)); } catch { }

        try { _channel?.Dispose(); } catch { }
        _cts?.Dispose();

        IsConnected = false;
    }
}
