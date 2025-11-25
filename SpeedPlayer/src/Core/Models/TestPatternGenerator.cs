namespace SpeedPlayer.Core.Models;

/// <summary>
/// 비디오 테스트 패턴 생성기
/// </summary>
public static class TestPatternGenerator
{
    /// <summary>
    /// SMPTE 컬러바 생성 (방송용 표준 테스트 패턴)
    /// </summary>
    public static VideoFrame GenerateSMPTEColorBars(int width, int height, VideoPixelFormat format = VideoPixelFormat.UYVY)
    {
        var frame = new VideoFrame(width, height, format);

        if (format == VideoPixelFormat.UYVY)
        {
            GenerateSMPTEColorBarsUYVY(frame);
        }
        else if (format == VideoPixelFormat.BGRA)
        {
            GenerateSMPTEColorBarsBGRA(frame);
        }
        else
        {
            throw new NotSupportedException($"Format {format} not supported for SMPTE bars");
        }

        return frame;
    }

    /// <summary>
    /// 단색 프레임 생성
    /// </summary>
    public static VideoFrame GenerateSolidColor(int width, int height, ColorYUV color, VideoPixelFormat format = VideoPixelFormat.UYVY)
    {
        var frame = new VideoFrame(width, height, format);

        if (format == VideoPixelFormat.UYVY)
        {
            FillSolidColorUYVY(frame, color);
        }
        else if (format == VideoPixelFormat.BGRA)
        {
            var rgb = YUVToRGB(color);
            FillSolidColorBGRA(frame, rgb);
        }

        return frame;
    }

    /// <summary>
    /// 수평 그라디언트 생성
    /// </summary>
    public static VideoFrame GenerateHorizontalGradient(int width, int height, VideoPixelFormat format = VideoPixelFormat.UYVY)
    {
        var frame = new VideoFrame(width, height, format);

        if (format == VideoPixelFormat.UYVY)
        {
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x += 2)
                {
                    int offset = y * frame.RowBytes + x * 2;
                    byte luma = (byte)(x * 255 / width);

                    frame.Data[offset] = 128;     // U
                    frame.Data[offset + 1] = luma; // Y0
                    frame.Data[offset + 2] = 128;  // V
                    frame.Data[offset + 3] = luma; // Y1
                }
            }
        }

        return frame;
    }

    /// <summary>
    /// 체크보드 패턴 생성
    /// </summary>
    public static VideoFrame GenerateCheckerboard(int width, int height, int squareSize = 64, VideoPixelFormat format = VideoPixelFormat.UYVY)
    {
        var frame = new VideoFrame(width, height, format);
        var white = new ColorYUV(235, 128, 128); // Y, U, V
        var black = new ColorYUV(16, 128, 128);

        if (format == VideoPixelFormat.UYVY)
        {
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x += 2)
                {
                    bool isWhite = ((x / squareSize) + (y / squareSize)) % 2 == 0;
                    var color = isWhite ? white : black;

                    int offset = y * frame.RowBytes + x * 2;
                    frame.Data[offset] = color.U;
                    frame.Data[offset + 1] = color.Y;
                    frame.Data[offset + 2] = color.V;
                    frame.Data[offset + 3] = color.Y;
                }
            }
        }

        return frame;
    }

    #region SMPTE Color Bars Implementation

    private static void GenerateSMPTEColorBarsUYVY(VideoFrame frame)
    {
        // SMPTE 컬러바 정의 (Y, U, V)
        var colors = new[]
        {
            new ColorYUV(180, 128, 128), // 40% Gray
            new ColorYUV(168, 44, 136),  // Yellow
            new ColorYUV(145, 147, 44),  // Cyan
            new ColorYUV(133, 63, 52),   // Green
            new ColorYUV(63, 193, 204),  // Magenta
            new ColorYUV(51, 109, 212),  // Red
            new ColorYUV(28, 212, 120),  // Blue
        };

        int barWidth = frame.Width / colors.Length;
        int topBarsHeight = (frame.Height * 2) / 3;

        // 상단 컬러바
        for (int y = 0; y < topBarsHeight; y++)
        {
            for (int barIndex = 0; barIndex < colors.Length; barIndex++)
            {
                var color = colors[barIndex];
                int startX = barIndex * barWidth;
                int endX = Math.Min((barIndex + 1) * barWidth, frame.Width);

                for (int x = startX; x < endX; x += 2)
                {
                    int offset = y * frame.RowBytes + x * 2;
                    frame.Data[offset] = color.U;
                    frame.Data[offset + 1] = color.Y;
                    frame.Data[offset + 2] = color.V;
                    frame.Data[offset + 3] = color.Y;
                }
            }
        }

        // 중간 역순 바 (옵션)
        int middleBarsHeight = (frame.Height * 3) / 4;
        for (int y = topBarsHeight; y < middleBarsHeight; y++)
        {
            for (int barIndex = 0; barIndex < colors.Length; barIndex++)
            {
                var color = colors[colors.Length - 1 - barIndex];
                int startX = barIndex * barWidth;
                int endX = Math.Min((barIndex + 1) * barWidth, frame.Width);

                for (int x = startX; x < endX; x += 2)
                {
                    int offset = y * frame.RowBytes + x * 2;
                    frame.Data[offset] = color.U;
                    frame.Data[offset + 1] = color.Y;
                    frame.Data[offset + 2] = color.V;
                    frame.Data[offset + 3] = color.Y;
                }
            }
        }

        // 하단 플러그 패턴
        var pluge = new[]
        {
            new ColorYUV(16, 128, 128),   // Black
            new ColorYUV(0, 128, 128),    // Below black
            new ColorYUV(16, 128, 128),   // Black
            new ColorYUV(235, 128, 128),  // White
        };

        int plugeWidth = frame.Width / pluge.Length;
        for (int y = middleBarsHeight; y < frame.Height; y++)
        {
            for (int barIndex = 0; barIndex < pluge.Length; barIndex++)
            {
                var color = pluge[barIndex];
                int startX = barIndex * plugeWidth;
                int endX = Math.Min((barIndex + 1) * plugeWidth, frame.Width);

                for (int x = startX; x < endX; x += 2)
                {
                    int offset = y * frame.RowBytes + x * 2;
                    frame.Data[offset] = color.U;
                    frame.Data[offset + 1] = color.Y;
                    frame.Data[offset + 2] = color.V;
                    frame.Data[offset + 3] = color.Y;
                }
            }
        }
    }

    private static void GenerateSMPTEColorBarsBGRA(VideoFrame frame)
    {
        // SMPTE 컬러바 RGB 정의
        var colors = new[]
        {
            new ColorRGB(180, 180, 180), // Gray
            new ColorRGB(180, 180, 16),  // Yellow
            new ColorRGB(16, 180, 180),  // Cyan
            new ColorRGB(16, 180, 16),   // Green
            new ColorRGB(180, 16, 180),  // Magenta
            new ColorRGB(180, 16, 16),   // Red
            new ColorRGB(16, 16, 180),   // Blue
        };

        int barWidth = frame.Width / colors.Length;

        for (int y = 0; y < frame.Height; y++)
        {
            for (int barIndex = 0; barIndex < colors.Length; barIndex++)
            {
                var color = colors[barIndex];
                int startX = barIndex * barWidth;
                int endX = Math.Min((barIndex + 1) * barWidth, frame.Width);

                for (int x = startX; x < endX; x++)
                {
                    int offset = y * frame.RowBytes + x * 4;
                    frame.Data[offset] = color.B;     // B
                    frame.Data[offset + 1] = color.G; // G
                    frame.Data[offset + 2] = color.R; // R
                    frame.Data[offset + 3] = 255;     // A
                }
            }
        }
    }

    #endregion

    #region Solid Color Fill

    private static void FillSolidColorUYVY(VideoFrame frame, ColorYUV color)
    {
        for (int y = 0; y < frame.Height; y++)
        {
            for (int x = 0; x < frame.Width; x += 2)
            {
                int offset = y * frame.RowBytes + x * 2;
                frame.Data[offset] = color.U;
                frame.Data[offset + 1] = color.Y;
                frame.Data[offset + 2] = color.V;
                frame.Data[offset + 3] = color.Y;
            }
        }
    }

    private static void FillSolidColorBGRA(VideoFrame frame, ColorRGB color)
    {
        for (int y = 0; y < frame.Height; y++)
        {
            for (int x = 0; x < frame.Width; x++)
            {
                int offset = y * frame.RowBytes + x * 4;
                frame.Data[offset] = color.B;
                frame.Data[offset + 1] = color.G;
                frame.Data[offset + 2] = color.R;
                frame.Data[offset + 3] = 255;
            }
        }
    }

    #endregion

    #region Color Conversion

    private static ColorRGB YUVToRGB(ColorYUV yuv)
    {
        int c = yuv.Y - 16;
        int d = yuv.U - 128;
        int e = yuv.V - 128;

        int r = (298 * c + 409 * e + 128) >> 8;
        int g = (298 * c - 100 * d - 208 * e + 128) >> 8;
        int b = (298 * c + 516 * d + 128) >> 8;

        return new ColorRGB(
            (byte)Math.Clamp(r, 0, 255),
            (byte)Math.Clamp(g, 0, 255),
            (byte)Math.Clamp(b, 0, 255)
        );
    }

    #endregion

    #region Predefined Colors

    public static class Colors
    {
        // YUV 색상 (Rec. 601)
        public static readonly ColorYUV Red = new(82, 90, 240);
        public static readonly ColorYUV Green = new(145, 54, 34);
        public static readonly ColorYUV Blue = new(41, 240, 110);
        public static readonly ColorYUV Yellow = new(210, 16, 146);
        public static readonly ColorYUV Cyan = new(170, 166, 16);
        public static readonly ColorYUV Magenta = new(106, 202, 222);
        public static readonly ColorYUV White = new(235, 128, 128);
        public static readonly ColorYUV Black = new(16, 128, 128);
        public static readonly ColorYUV Gray = new(128, 128, 128);
    }

    #endregion
}

/// <summary>
/// YUV 색상 구조체
/// </summary>
public struct ColorYUV
{
    public byte Y { get; set; }
    public byte U { get; set; }
    public byte V { get; set; }

    public ColorYUV(byte y, byte u, byte v)
    {
        Y = y;
        U = u;
        V = v;
    }
}

/// <summary>
/// RGB 색상 구조체
/// </summary>
public struct ColorRGB
{
    public byte R { get; set; }
    public byte G { get; set; }
    public byte B { get; set; }

    public ColorRGB(byte r, byte g, byte b)
    {
        R = r;
        G = g;
        B = b;
    }
}