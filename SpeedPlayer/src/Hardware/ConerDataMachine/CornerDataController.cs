using System;
using System.IO.Ports;
using System.Threading;
using System.Threading.Channels; // 큐 기능을 위한 네임스페이스
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace SpeedPlayer.Hardware.ConerDataMachine;

public class CornerDataController : IDisposable
{
    private readonly ILogger<CornerDataController> _logger;
    private readonly SerialPort _port;
    
    // [핵심 1] 생산자-소비자 패턴을 위한 채널(큐) 생성
    // Unbounded: 큐 크기 제한 없음 (메모리가 허용하는 한 계속 쌓음)
    private readonly Channel<string> _dataChannel = Channel.CreateUnbounded<string>();
    
    // 백그라운드 작업 취소용 토큰
    private readonly CancellationTokenSource _cts = new CancellationTokenSource();
    private Task _processingTask = null!;

    // 스로틀링 변수
    private DateTime _lastProcessTime = DateTime.MinValue;
    private int _lastReportedValue = -1;
    
    public Action<int> CornerDataReceived = null!;

    public CornerDataController(ILogger<CornerDataController> logger)
    {
        _logger = logger;
        _port = new SerialPort();

        // --- 포트 설정 ---
        _port.PortName = "/dev/ttyS5";
        _port.BaudRate = 38400;
        _port.DataBits = 8;
        _port.StopBits = StopBits.One;
        _port.Parity = Parity.None;
        
        // [중요] 반드시 None이어야 합니다. RequestToSend로 되어 있으면 데이터가 안 들어올 수 있습니다.
        _port.Handshake = Handshake.None; 
        
        // 데이터 덤프(0D 0A)에 맞춘 줄바꿈 설정
        _port.NewLine = "\r\n";

        // 1. 이벤트 핸들러 (Producer): 받아서 큐에 넣기만 함
        _port.DataReceived += (sender, e) =>
        {
            try
            {
                if (!_port.IsOpen) return;

                // 읽을 데이터가 있는 동안 계속 읽어서 큐에 넣음
                while (_port.BytesToRead > 0)
                {
                    string rawData = _port.ReadLine();
                    if (!string.IsNullOrEmpty(rawData))
                    {
                        // 큐에 쓰기 (실패하지 않음)
                        _dataChannel.Writer.TryWrite(rawData);
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "SerialPort Read Error");
            }
        };

        // 2. 처리 루프 시작 (Consumer)
        _processingTask = Task.Run(() => ProcessQueueLoop(_cts.Token));

        try
        {
            _port.Open();
            _logger.LogInformation($"Serial Port {_port.PortName} Opened.");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to open serial port.");
        }
    }

    // --- [핵심 2] 별도 스레드에서 도는 소비(처리) 로직 ---
    private async Task ProcessQueueLoop(CancellationToken ct)
    {
        try
        {
            // 큐에 데이터가 들어올 때까지 비동기로 대기하다가, 들어오면 루프 실행
            await foreach (var data in _dataChannel.Reader.ReadAllAsync(ct))
            {
                ParseAndProcess(data);
            }
        }
        catch (OperationCanceledException)
        {
            // 종료 시 자연스러운 현상
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Queue Processing Loop Error");
        }
    }

    private void ParseAndProcess(string data)
    {
        try
        {
            // 1. 파싱 (STX 0x02, ETX 0x03 제거)
            char[] removeChars = { (char)0x02, (char)0x03 };
            var corner = data.Trim(removeChars).Trim();

            if (corner.Length == 0) return;

            if (int.TryParse(corner, out int currentValue))
            {
                // 2. 스로틀링 & 변경 감지 로직

                // A. 값이 이전과 동일하면 무시 (Change Detection)
                if (currentValue == _lastReportedValue) return;

                // B. 시간 제한 확인 (Throttling - 20ms)
                var now = DateTime.Now;
                if ((now - _lastProcessTime).TotalMilliseconds < 5) return;

                // C. 조건 충족 -> 업데이트 및 이벤트 발송
                _lastProcessTime = now;
                _lastReportedValue = currentValue;

                // 이벤트 호출
                CornerDataReceived?.Invoke(currentValue);
                
                // _logger.LogDebug($"Event Fired: {currentValue}");
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, $"Parsing Error. Data: {data}");
        }
    }

    public void Dispose()
    {
        // 1. 작업 취소 요청
        _cts.Cancel();
        
        // 2. 포트 닫기
        try
        {
            if (_port != null && _port.IsOpen)
            {
                _port.Close();
                _port.Dispose();
            }
        }
        catch { }

        _cts.Dispose();
    }
}