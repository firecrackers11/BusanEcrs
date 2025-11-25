namespace SpeedPlayer.Core.Models;

/// <summary>
/// 비디오 파일의 메타데이터 정보
/// </summary>
public readonly struct VideoInfo
{
    /// <summary>영상 전체 길이 (초)</summary>
    public double Duration { get; init; }
    
    /// <summary>마지막 프레임 번호</summary>
    public long TotalFrames { get; init; }
    
    /// <summary>GOP 크기</summary>
    public int GopSize { get; init; }
    
    /// <summary>영상 너비</summary>
    public int Width { get; init; }
    
    /// <summary>영상 높이</summary>
    public int Height { get; init; }
    
    /// <summary>라인당 바이트 수</summary>
    public int Stride { get; init; }
    
    /// <summary>프레임 레이트</summary>
    public double FrameRate { get; init; }
    
    /// <summary>프레임 간 시간 간격 (초)</summary>
    public double FrameDuration { get; init; }
    
    /// <summary>비디오 코덱 (예: h264, hevc)</summary>
    public string VideoCodec { get; init; }
    
    /// <summary>픽셀 포맷 (예: yuv420p, nv12)</summary>
    public string PixelFormat { get; init; }
    
    /// <summary>파일 경로</summary>
    public string FilePath { get; init; }

    public override string ToString()
    {
        return $"VideoInfo: {Width}x{Height} @ {FrameRate:F2}fps, {Duration:F2}s, {TotalFrames} frames, Codec: {VideoCodec}, PixelFormat: {PixelFormat}";
    }
}
