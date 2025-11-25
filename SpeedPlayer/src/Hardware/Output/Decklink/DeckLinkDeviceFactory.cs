using Microsoft.Extensions.Logging;
using System.Text;

namespace SpeedPlayer.Hardware.Output.Decklink;

/// <summary>
/// DeckLink 디바이스 열거 및 생성을 담당
/// </summary>
public class DeckLinkDeviceFactory
{
    private readonly ILogger<DeckLinkDeviceFactory> _logger;

    public DeckLinkDeviceFactory(ILogger<DeckLinkDeviceFactory> logger)
    {
        _logger = logger;
    }

    /// <summary>
    /// 시스템에 연결된 모든 DeckLink 디바이스 열거
    /// </summary>
    public List<DeckLinkDeviceInfo> EnumerateDevices()
    {
        var devices = new List<DeckLinkDeviceInfo>();

        // SDK 버전 확인
        try
        {
            DeckLinkNative.DeckLink_GetSDKVersion(out int major, out int minor);
            _logger.LogInformation("DeckLink SDK Version: {Major}.{Minor}", major, minor);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to get DeckLink SDK version. Native library may not be loaded properly.");
            return devices;
        }

        var iterator = DeckLinkNative.DeckLink_CreateIterator();

        if (iterator.Handle == IntPtr.Zero)
        {
            _logger.LogError("Failed to create DeckLink iterator");
            var errorMsg = DeckLinkNative.GetLastErrorMessage();
            _logger.LogError("Native error: {Error}", errorMsg);
            return devices;
        }

        try
        {
            int deviceIndex = 0;
            while (true)
            {
                var deviceHandle = DeckLinkNative.DeckLink_GetNextDevice(iterator);
                if (deviceHandle.Handle == IntPtr.Zero)
                    break;

                var nameBuffer = new StringBuilder(256);
                var result = DeckLinkNative.DeckLink_GetDeviceDisplayName(
                    deviceHandle, nameBuffer, nameBuffer.Capacity);

                if (result >= 0)
                {
                    var deviceInfo = new DeckLinkDeviceInfo
                    {
                        DeviceIndex = deviceIndex,
                        DisplayName = nameBuffer.ToString(),
                        DeviceHandle = deviceHandle
                    };
                    devices.Add(deviceInfo);
                    _logger.LogInformation("Found DeckLink device {Index}: {Name}",
                        deviceIndex, deviceInfo.DisplayName);
                }
                else
                {
                    DeckLinkNative.DeckLink_ReleaseDevice(deviceHandle);
                }

                deviceIndex++;
            }
        }
        finally
        {
            DeckLinkNative.DeckLink_ReleaseIterator(iterator);
        }

        _logger.LogInformation("Enumerated {Count} DeckLink device(s)", devices.Count);
        return devices;
    }

    /// <summary>
    /// 이름으로 디바이스 찾기
    /// </summary>
    public DeckLinkDeviceInfo? FindDeviceByName(string displayName)
    {
        var devices = EnumerateDevices();
        return devices.FirstOrDefault(d => d.DisplayName == displayName);
    }

    /// <summary>
    /// 인덱스로 디바이스 찾기
    /// </summary>
    public DeckLinkDeviceInfo? FindDeviceByIndex(int index)
    {
        var devices = EnumerateDevices();
        return devices.FirstOrDefault(d => d.DeviceIndex == index);
    }
}

/// <summary>
/// DeckLink 디바이스 정보
/// </summary>
public class DeckLinkDeviceInfo
{
    public int DeviceIndex { get; set; }
    public string DisplayName { get; set; } = string.Empty;
    public DeckLinkNative.DeckLinkDeviceHandle DeviceHandle { get; set; }
}