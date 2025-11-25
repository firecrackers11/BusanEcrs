namespace SpeedPlayer.Hardware.Output.Decklink;

/// <summary>
/// DeckLink 출력 설정
/// </summary>
public class DeckLinkOutputConfiguration
{
    /// <summary>
    /// 디바이스 표시 이름 (예: "DeckLink Mini Recorder 4K")
    /// </summary>
    public string DeviceName { get; set; } = string.Empty;

    /// <summary>
    /// 또는 디바이스 인덱스 (DeviceName이 없을 경우)
    /// </summary>
    public int? DeviceIndex { get; set; }

    /// <summary>
    /// 디스플레이 모드
    /// </summary>
    public DeckLinkNative.DisplayModeEnum DisplayMode { get; set; }
        = DeckLinkNative.DisplayModeEnum.Mode1080p50;

    /// <summary>
    /// 픽셀 포맷
    /// </summary>
    public DeckLinkNative.PixelFormatEnum PixelFormat { get; set; }
        = DeckLinkNative.PixelFormatEnum.Format8BitYUV;

    /// <summary>
    /// 최대 버퍼링 프레임 수
    /// </summary>
    public int MaxBufferedFrames { get; set; } = 3;

    /// <summary>
    /// 프레임이 없을 때 마지막 프레임 반복 여부
    /// </summary>
    public bool RepeatLastFrameOnStarvation { get; set; } = true;
}