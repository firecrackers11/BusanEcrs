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
        _stringQueue.Enqueue(_serialPort.ReadExisting());
    }

    private async Task HandlePacket(byte[] packet)
    {
        var command = Encoding.ASCII.GetString(packet);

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

    private (bool success, string text) IsResetSignal(string data)
    {
        // 1. STX(02), ETX(03) 등 제어 문자 제거 (노이즈 제거)
        string cleanData = Regex.Replace(data, @"[\x00-\x1F]", "").Trim(); 
        // 결과 cleanData는 "03-05"가 됩니다.

        // 2. 현재 데이터 포맷("숫자-숫자")에 맞는 정규식
        // 예: "03-05" 를 잡기 위한 패턴 (\d{2}-\d{2})
        var match = Regex.Match(cleanData, @"\d{2}-\d{2}");

        if (match.Success)
        {
            // 3. 현재 로직: 그냥 매칭된 값을 반환
            return (true, match.Value);
        }
        else
        {
            return (false, string.Empty);
        }
    }

    private (bool success, string text) IsRaceStarted(string data)
    {
        //var match = Regex.Match(data, @"\b\d{2}:\d{2}.\d{2}\b");
        // 수정 제안 (점을 문자로 인식하도록 \. 사용)
        var match = Regex.Match(data, @"\b\d{2}:\d{2}\.\d{2}\b");
        
        if (match.Success)
        {
            var value = match.Value.Trim();
            if (value != "00:00.00")
                return (true, match.Value);
            else
                return (false, value);
        }
        else
        {
            return (false, string.Empty);
        }
    }

    private (bool success, string text) IsLapTime(string data)
    {
        var match = Regex.Match(data, @"\b\d{2}-\d{2} \d{1}:\d{2}.\d{2}\b");
        if (match.Success)
        {
            return (true, match.Value);
        }
        else
        {
            return (false, string.Empty);
        }
    }

    private (bool success, string text) IsFinishTime(string data)
    {
        var match = Regex.Match(data, @"\b200M (\d{2}\.\d{1,2})""?");
        if (match.Success)
        {
            return (true, $"200M {match.Groups[1].Value}");
        }
        else
        {
            return (false, string.Empty);
        }
    }
}