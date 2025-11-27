using System.IO.Ports;
using System.Threading.Channels;

namespace SpeedPlayer.Hardware.Controller.Serial;

/// <summary>
/// Fixed frame: STX(0x02) payload(1byte) ETX(0x03)
/// Payload is either IO index (panel -> PC) or LED index (PC -> panel).
/// </summary>
public sealed class StxEtxSerialLink : IAsyncDisposable
{
    private const byte STX = 0x02;
    private const byte ETX = 0x03;
    private readonly SerialPort _port;
    private readonly Channel<byte> _tx = Channel.CreateUnbounded<byte>();
    private readonly CancellationTokenSource _cts = new();
    private readonly Task _readLoop;
    private readonly Task _writeLoop;

    public event Action<byte>? PayloadReceived;

    public StxEtxSerialLink(string portName, int baudRate = 115200)
    {
        _port = new SerialPort(portName, baudRate)
        {
            Parity = Parity.None,
            DataBits = 8,
            StopBits = StopBits.One,
            Handshake = Handshake.None,
            ReadTimeout = -1,
            WriteTimeout = -1
        };
        _port.Open();

        _readLoop = Task.Run(ReadLoop);
        _writeLoop = Task.Run(WriteLoop);
    }

    public void SendPayload(byte payload) => _tx.Writer.TryWrite(payload);

    private async Task ReadLoop()
    {
        var stream = _port.BaseStream;
        var buf = new byte[256];

        // simple resync state machine: [wait STX] -> [payload] -> [wait ETX]
        int st = 0;
        byte payload = 0;

        while (!_cts.IsCancellationRequested)
        {
            int n;
            try { n = await stream.ReadAsync(buf, 0, buf.Length, _cts.Token).ConfigureAwait(false); }
            catch (OperationCanceledException) { break; }

            for (int i = 0; i < n; i++)
            {
                var b = buf[i];
                switch (st)
                {
                    case 0:
                        if (b == STX) st = 1;
                        break;
                    case 1:
                        payload = b;
                        st = 2;
                        break;
                    case 2:
                        if (b == ETX) PayloadReceived?.Invoke(payload);
                        st = 0;
                        break;
                }
            }
        }
    }

    private async Task WriteLoop()
    {
        var stream = _port.BaseStream;
        while (await _tx.Reader.WaitToReadAsync(_cts.Token).ConfigureAwait(false))
        {
            while (_tx.Reader.TryRead(out var payload))
            {
                var frame = new byte[] { STX, payload, ETX };
                await stream.WriteAsync(frame, 0, frame.Length, _cts.Token).ConfigureAwait(false);
                await stream.FlushAsync(_cts.Token).ConfigureAwait(false);
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        _cts.Cancel();
        try { await _readLoop.ConfigureAwait(false); } catch { }
        try { await _writeLoop.ConfigureAwait(false); } catch { }

        try { _port.Close(); } catch { }
        _port.Dispose();
        _cts.Dispose();
    }
}
