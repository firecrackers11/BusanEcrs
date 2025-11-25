
namespace SpeedPlayer.Core.Models;

/// <summary>
/// 비디오 프레임 데이터
/// </summary>
public class VideoFrame : IDisposable
{
    public int Width { get; set; }
    public int Height { get; set; }
    public VideoPixelFormat PixelFormat { get; set; }
    public byte[] Data { get; set; } = Array.Empty<byte>();
    public TimeSpan Timestamp { get; set; }
    public long FrameNumber { get; set; }
    public int RowBytes { get; set; }
    public int Stride { get; set; }

    private bool _disposed;

    /// <summary>
    /// YUV 포맷용 생성자
    /// </summary>
    public VideoFrame(int width, int height, VideoPixelFormat pixelFormat)
    {
        Width = width;
        Height = height;
        PixelFormat = pixelFormat;

        // RowBytes 계산
        RowBytes = pixelFormat switch
        {
            VideoPixelFormat.UYVY => width * 2, // 4:2:2, 2 bytes per pixel
            VideoPixelFormat.YUV422 => width * 2,
            VideoPixelFormat.BGRA => width * 4,
            VideoPixelFormat.RGBA => width * 4,
            VideoPixelFormat.YUV420 => (width * 3) / 2,
            _ => width * 2
        };

        Data = new byte[RowBytes * height];
    }

    /// <summary>
    /// 기존 데이터로 생성
    /// </summary>
    public VideoFrame(int width, int height, VideoPixelFormat pixelFormat, byte[] data, int rowBytes)
    {
        Width = width;
        Height = height;
        PixelFormat = pixelFormat;
        Data = data;
        RowBytes = rowBytes;
    }

    public void Dispose()
    {
        if (_disposed) return;

        Data = Array.Empty<byte>();
        _disposed = true;
        GC.SuppressFinalize(this);
    }
}

public enum VideoPixelFormat
{
    /// <summary>
    /// 8-bit YUV 4:2:2 (UYVY)
    /// </summary>
    UYVY,

    /// <summary>
    /// 8-bit YUV 4:2:2
    /// </summary>
    YUV422,

    /// <summary>
    /// 8-bit YUV 4:2:0
    /// </summary>
    YUV420,

    /// <summary>
    /// 8-bit BGRA
    /// </summary>
    BGRA,

    /// <summary>
    /// 8-bit RGBA
    /// </summary>
    RGBA
}