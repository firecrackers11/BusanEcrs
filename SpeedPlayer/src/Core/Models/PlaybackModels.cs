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
/// 재생 속도 설정
/// </summary>
public static class PlaybackSpeed
{
    public const double Speed_0_2x = 0.2;
    public const double Speed_0_5x = 0.5;
    public const double Speed_1x = 1.0;
    public const double Speed_2x = 2.0;
    public const double Speed_4x = 4.0;
    public const double Speed_8x = 8.0;

    public static readonly double[] AvailableSpeeds = 
    { 
        Speed_0_2x, Speed_0_5x, Speed_1x, Speed_2x, Speed_4x, Speed_8x 
    };

    /// <summary>
    /// 주어진 속도에서 프레임 스킵 간격 계산 (고속 재생용)
    /// </summary>
    public static int GetFrameSkipInterval(double speed)
    {
        return speed switch
        {
            <= 1.0 => 1,
            <= 2.0 => 2,
            <= 4.0 => 4,
            <= 8.0 => 8,
            _ => (int)speed
        };
    }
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
    
    /// <summary>NDI 수신 활성화 여부</summary>
    public bool IsNdiActive { get; set; }
    
    /// <summary>파일 접근 가능 여부</summary>
    public bool IsFileAccessible { get; set; }
    
    /// <summary>현재 재생 상태</summary>
    public PlaybackState State { get; set; } = PlaybackState.Stopped;
    
    /// <summary>선택된 채널 여부 (사용자 컨트롤 대상)</summary>
    public bool IsSelected { get; set; }
    
    /// <summary>현재 소스 타입</summary>
    public SourceType CurrentSource { get; set; } = SourceType.None;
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
