namespace SpeedPlayer.Core.Models;

/// <summary>
/// 시스템 전체 동작 모드
/// </summary>
public enum SystemMode
{
    /// <summary>
    /// 라이브 모드 (NDI 소스)
    /// </summary>
    Live,

    /// <summary>
    /// 재생 모드 (파일 소스)
    /// </summary>
    Playback,

    Recording
}