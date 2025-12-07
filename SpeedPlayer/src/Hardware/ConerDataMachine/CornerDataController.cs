using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.IO.Ports;
using Microsoft.Extensions.Options;
using static System.Runtime.InteropServices.JavaScript.JSType;

namespace SpeedPlayer.Hardware.ConerDataMachine;

public class CornerDataController : IDisposable
{
    private ILogger<CornerDataController>  _logger;
    private SerialPort _port = new SerialPort();
    private DateTime _lastProcessTime = DateTime.MinValue;
    private int _lastReportedValue = -1; // 초기값 (실제 데이터 범위 밖의 값으로 설정)
    
    public Action<int> CornerDataReceived = null!;

    public CornerDataController(ILogger<CornerDataController> logger)
    {
        _logger = logger;

        _port.PortName = "/dev/ttyS5";
        //_port.DtrEnable = true;
        //_port.RtsEnable = true;
        _port.BaudRate = 38400;
        _port.Handshake = Handshake.RequestToSend;
        _port.NewLine = "\r\n";
        
        _port.DataReceived +=
            delegate
            {
                try
                {
                    // 1. 데이터 읽기 (버퍼를 비우기 위해 읽기는 계속 해야 함)
                    // _port.NewLine = "\r"; 설정 필수
                    var data = _port.ReadLine(); 

                    if (string.IsNullOrEmpty(data)) return;

                    // 2. 파싱 로직 (이전 답변의 수정된 파싱 적용)
                    char[] removeChars = { (char)0x02, (char)0x03 }; 
                    var corner = data.Trim(removeChars).Trim();

                    if (corner.Length == 0) return;

                    if (int.TryParse(corner, out int currentValue))
                    {
                        // --- [핵심 수정 부분 시작] ---

                        // A. 데이터가 변하지 않았으면 무시 (중복 호출 방지)
                        if (currentValue == _lastReportedValue) return;

                        // B. 마지막 처리 후 20ms가 지났는지 확인 (타임 스로틀링)
                        // DateTime.Now는 시스템 부하에 따라 약간 오차가 있을 수 있으나 20ms 정도면 충분합니다.
                        var now = DateTime.Now;
                        if ((now - _lastProcessTime).TotalMilliseconds < 20) return;

                        // C. 조건 만족 시 상태 업데이트 및 이벤트 호출
                        _lastProcessTime = now;         // 시간 갱신
                        _lastReportedValue = currentValue; // 값 갱신
        
                        CornerDataReceived?.Invoke(currentValue);
        
                        // --- [핵심 수정 부분 끝] ---
                    }
                }
                catch (Exception ex)
                {
                    // 로그가 너무 많이 남지 않도록 에러 발생 시에도 빈도 조절을 고려할 수 있습니다.
                    _logger.LogError(ex, "CornerDataReceived error");
                }
            };
        _port.Open();        
    }

    public void Dispose()
    {
        try
        {
            _port?.Close();
        }
        catch
        {
        }
    }
}