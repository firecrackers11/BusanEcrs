namespace SpeedPlayer.Core.Models;

/// <summary>
/// 재생 상태
/// </summary>
public enum PlaybackState
{
    /// <summary>정지 상태</summary>
    Stopped,
    
    /// <summary>재생 중</summary>
    Playing,
    
    /// <summary>일시정지</summary>
    Paused,
    
    /// <summary>탐색 중 (Seek)</summary>
    Seeking,
    
    /// <summary>버퍼링 중</summary>
    Buffering
}

/// <summary>
/// 재생 방향
/// </summary>
public enum PlaybackDirection
{
    /// <summary>정방향 재생</summary>
    Forward = 1,
    
    /// <summary>역방향 재생</summary>
    Backward = -1
}

/// <summary>
/// 채널 상태 정보
/// </summary>
public class ChannelStatus
{
    /// <summary>채널 번호 (1~4)</summary>
    public int ChannelNumber { get; set; }
    
    /// <summary>채널 이름</summary>
    public string ChannelName { get; set; } = string.Empty;
    public string CameraName { get; set; } = string.Empty;

    public string RecordedDirectory { get; set; } = string.Empty;

    /// <summary>NDI 수신 활성화 여부</summary>
    public bool IsNdiActive { get; set; }
    
    /// <summary>파일 접근 가능 여부</summary>
    public bool IsFileAccessible { get; set; }

    public double FrameRate { get; set; } = 50;

    /// <summary>현재 재생 상태</summary>
    public PlaybackState State { get; set; } = PlaybackState.Stopped;

    /// <summary>선택된 채널 여부 (사용자 컨트롤 대상)</summary>
    public bool IsSelected { get; set; }
    
    /// <summary>현재 소스 타입</summary>
    public SourceType CurrentSource { get; set; } = SourceType.None;

    public long CurrentPosition { get; set; }
    public double PlaybackSpeed { get; set; } = 1.0;

    public ChannelStatus() { }

    public ChannelStatus(ChannelStatus other)
    {
        ChannelNumber = other.ChannelNumber;
        ChannelName = other.ChannelName;
        CameraName = other.CameraName;
        RecordedDirectory = other.RecordedDirectory;
        IsNdiActive = other.IsNdiActive;
        IsFileAccessible = other.IsFileAccessible;
        FrameRate = other.FrameRate;
        State = other.State;
        IsSelected = other.IsSelected;
        CurrentSource = other.CurrentSource;
        CurrentPosition = other.CurrentPosition;
        PlaybackSpeed = other.PlaybackSpeed;
    }

    public ChannelStatus Copy() => new(this);
}

/// <summary>
/// 소스 타입
/// </summary>
public enum SourceType
{
    None,
    Ndi,
    File
}
