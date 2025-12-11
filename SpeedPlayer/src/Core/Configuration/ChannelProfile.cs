namespace SpeedPlayer.Core.Configuration;

public sealed class ChannelProfile
{
    public bool UseCameraStream { get; init; }    // 카메라(NDI) 영상을 사용할지 여부
    public bool UseRecordedFiles { get; init; }   // 인코더에 저장된 파일을 사용할지 여부
    public bool UseVideoOutput { get; init; } // 소스를 출력을 할지 여부
    public required string OutputDeviceName { get; init; }
    public int OutputDeviceIndex { get; init; } = 0;
    public double FrameRate { get; init; } = 50;
    public bool IsInterlaced { get; init; } = false;
    public int ChannelNumber { get; init; } = 0;
    public string CameraId { get; init; } = string.Empty;
    public string NdiExtraIps { get; init; }
    public string NdiSourceName { get; init; } = string.Empty;
    public string RecordedDirectory { get; init; } = string.Empty;
}