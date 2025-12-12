using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO.Ports;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace SpeedPlayer.Hardware.TextOverlayMachine;

public class TextOverlayMachineCommunication : IAsyncDisposable
{
    private readonly byte STX = 2;
    private readonly byte ETX = 3;
    private readonly int MAX_RECEVIED_DATA_LENGTH = 50;
    private readonly int MIN_RECEVIED_DATA_LENGTH = 5;

    private readonly ILogger<TextOverlayMachineCommunication> _logger;

    private System.IO.Ports.SerialPort _serialPort = new System.IO.Ports.SerialPort();
    private List<byte> _rxBuffer = new List<byte>();
    private bool _raceStarted = false;
    private CancellationTokenSource _cts;
    private Task? _processTask;
    private ConcurrentQueue<string> _stringQueue = new ConcurrentQueue<string>();
    private Stopwatch _stopwatch = new Stopwatch();

    public Func<string, Task> ResetSignalReceived = null!;
    public Func<Task> RaceStarted = null!;
    public Func<string, Task> LapTimeReceived = null!;
    public Func<string, Task> FinishTimeReceived = null!;

    public TextOverlayMachineCommunication(
        ILogger<TextOverlayMachineCommunication> logger)
    {
        _logger = logger;
        _cts = new CancellationTokenSource();
    }

    public async ValueTask DisposeAsync()
    {
        try
        {
            _cts.Cancel();
            if (_processTask != null)
            {
                await _processTask;
            }

            _serialPort.Close();
            _serialPort.DataReceived -= OnDataReceived;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error disposing TextOverlayMachineCommunication: {Message}", ex.Message);
        }
    }

    public async Task<bool> ConnectAsync()
    {
        _serialPort.PortName = "/dev/ttyS4";
        //_serialPort.BaudRate = 38400;
        _serialPort.BaudRate = 9600;
        _serialPort.DataReceived += OnDataReceived;
        _serialPort.Open();
        await Task.Delay(100);

        _stopwatch.Start();

        _processTask = Task.Run(
            async () =>
            {
                while (_cts.IsCancellationRequested == false)
                {
                    try
                    {
                        await Task.Delay(1, _cts.Token);
                        await ProcessQueue();
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "Error in DvrCommunicationRs232: {Message}", ex.Message);
                    }
                    finally
                    {
                    }
                }
            });

        return true;
    }

    private async Task ProcessQueue()
    {
        if (_stringQueue.TryDequeue(out var queue))
        {
            var buffer = Encoding.ASCII.GetBytes(queue);
            foreach (byte b in buffer)
            {
                if (b == STX)
                    _rxBuffer.Clear();

                _rxBuffer.Add(b);

                if (b == ETX)
                {
                    if (_rxBuffer.Count > MIN_RECEVIED_DATA_LENGTH) // 최소길이 체크
                    {
                        await HandlePacket(_rxBuffer.ToArray());
                    }

                    _rxBuffer.Clear();
                }

                if (_rxBuffer.Count > MAX_RECEVIED_DATA_LENGTH)
                    _rxBuffer.Clear();
            }
        }
    }

    private void OnDataReceived(object sender, System.IO.Ports.SerialDataReceivedEventArgs e)
    {
        string receivedData = _serialPort.ReadExisting();
        // [디버깅용 로그] 들어온 데이터를 그대로 출력 (제어문자도 보이게 Escape 처리)
        // 예: STX는 \u0002, 줄바꿈은 \r\n 등으로 표시됨
        string debugData = System.Text.RegularExpressions.Regex.Replace(
            receivedData, 
            @"[\x00-\x1F]", 
            c => $"\\x{(int)c.Value[0]:X2}"
        );
        
        _logger.LogInformation("RAW DATA RX: {Data}", debugData);
        
        _stringQueue.Enqueue(receivedData);
    }

    private async Task HandlePacket(byte[] packet)
    {
        var command = Encoding.ASCII.GetString(packet);

        // [추가] STX, ETX가 포함된 원본 문자열 확인
        var debugRaw = Regex.Replace(command, @"[\x00-\x1F]", c => $"\\x{(int)c.Value[0]:X2}");
        
        // [추가] 실제 정규식 검사에 들어가는 "정제된" 문자열 확인
        var cleanDebug = CleanData(command);
        
        _logger.LogInformation("PACKET CHECK: Raw=[{Raw}] / Cleaned=[{Clean}]", debugRaw, cleanDebug);
        
        if (IsResetSignal(command) is (true, var resetText))
        {
            _logger.LogInformation("ResetSignalReceived: {Message}", resetText);

            _raceStarted = false;
            if (ResetSignalReceived != null)
            {
                await ResetSignalReceived(resetText);
            }
        }
        else if (_raceStarted == false && IsRaceStarted(command) is (true, var raceStartedSignal))
        {
            _logger.LogInformation("RaceStarted: {Message}", raceStartedSignal);

            _raceStarted = true;
            if (RaceStarted != null)
            {
                await RaceStarted();
            }
        }
        else if (IsLapTime(command) is (true, var lapTime))
        {
            _logger.LogInformation("lapTime received:{Message}", lapTime);

            if (LapTimeReceived != null)
            {
                await LapTimeReceived(lapTime);
            }

            if (IsFinishTime(command) is (true, var finishTime))
            {
                _logger.LogInformation("finishTime received:{Message}", finishTime);

                if (FinishTimeReceived != null)
                {
                    await FinishTimeReceived(finishTime);
                }
            }
        }
    }

    // [공통] 데이터 정제 헬퍼
    private string CleanData(string data)
    {
        // 제어문자(STX, ETX 등) 제거 후 앞뒤 공백 제거
        return Regex.Replace(data, @"[\x00-\x1F]", "").Trim();
    }

    // [공통] 커맨드 제거 및 내용 추출 헬퍼
    // 예: "LAP_01:23.45" -> "01:23.45"
    // 예: "FIN 200M 12.34" -> "200M 12.34"
    private string ExtractPayload(string cleanData, string prefix)
    {
        if (cleanData.Length <= prefix.Length) return string.Empty;

        // 접두어 길이만큼 자르고, 시작 부분의 구분자(_, -, 공백)를 제거
        return cleanData.Substring(prefix.Length).TrimStart('_', '-', ' ');
    }

    // 1. 리셋 (RES)
    private (bool success, string text) IsResetSignal(string data)
    {
        string cleanData = CleanData(data);

        if (cleanData.StartsWith("RES"))
        {
            // RES 뒤의 내용은 필요 없으신 것 같지만, 혹시 모르니 그대로 넘깁니다.
            return (true, ExtractPayload(cleanData, "RES"));
        }
        return (false, string.Empty);
    }

    // 2. 경기 시작 (STA)
    private (bool success, string text) IsRaceStarted(string data)
    {
        string cleanData = CleanData(data);

        // 내용(00:00:00) 무시, STA로 시작하면 무조건 성공
        if (cleanData.StartsWith("STA"))
        {
            return (true, "Race Started");
        }
        return (false, string.Empty);
    }

    // 3. 랩타임 (LAP)
    private (bool success, string text) IsLapTime(string data)
    {
        string cleanData = CleanData(data);

        if (cleanData.StartsWith("LAP"))
        {
            // "LAP" 제거 후 나머지 문자열 그대로 반환
            // 예: "LAP_01:23.45" -> "01:23.45"
            return (true, ExtractPayload(cleanData, "LAP"));
        }
        return (false, string.Empty);
    }

    // 4. 피니쉬 (FIN)
    private (bool success, string text) IsFinishTime(string data)
    {
        string cleanData = CleanData(data);

        if (cleanData.StartsWith("FIN"))
        {
            // "FIN" 제거 후 나머지 문자열 그대로 반환
            // 예: "FIN_200M 10.12" -> "200M 10.12"
            return (true, ExtractPayload(cleanData, "FIN"));
        }
        return (false, string.Empty);
    }
}