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

    public Action<int> CornerDataReceived = null!;

    public CornerDataController(ILogger<CornerDataController> logger)
    {
        /*
        _logger = logger;
        _port.PortName = "/dev/ttyS5";
        _port.DtrEnable = true;
        _port.RtsEnable = true;
        _port.BaudRate = 38400;
        _port.Handshake = Handshake.RequestToSend;
        _port.DataReceived +=
            delegate
            {
                try
                {
                    var data = _port.ReadLine();
                    if (data.Length != 4) return;
                    var corner = data.Substring(1, 2);
                    if (corner.Length != 2) return;
                    if (int.TryParse(corner, out int result))
                    {
                        CornerDataReceived?.Invoke(result);
                    }
                }
                catch (Exception ex)
                {
                }
            };
        _port.Open();
        */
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