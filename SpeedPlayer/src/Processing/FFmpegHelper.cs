using System.Diagnostics;
using System.Text.RegularExpressions;
using SpeedPlayer.Core.Models;
using Microsoft.Extensions.Logging;

namespace SpeedPlayer.Processing;

/// <summary>
/// FFmpeg 유틸리티 헬퍼 클래스
/// </summary>
public static class FFmpegHelper
{
    private static ILogger? _logger;

    public static void SetLogger(ILogger logger)
    {
        _logger = logger;
    }

    /// <summary>
    /// FFmpeg 명령어 실행 (stderr 출력 반환)
    /// </summary>
    public static string RunCommand(string arguments, int timeoutMs = 30000)
    {
        var psi = new ProcessStartInfo
        {
            FileName = "ffmpeg",
            Arguments = arguments,
            RedirectStandardError = true,
            RedirectStandardOutput = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };

        using var process = Process.Start(psi) 
            ?? throw new InvalidOperationException("FFmpeg 프로세스를 시작할 수 없습니다.");

        var stderr = process.StandardError.ReadToEnd();
        
        if (!process.WaitForExit(timeoutMs))
        {
            process.Kill();
            throw new TimeoutException("FFmpeg 명령 실행 시간 초과");
        }

        return stderr;
    }

    /// <summary>
    /// FFprobe 명령어 실행 (stdout 출력 반환)
    /// </summary>
    public static string RunProbeCommand(string arguments, int timeoutMs = 30000)
    {
        var psi = new ProcessStartInfo
        {
            FileName = "ffprobe",
            Arguments = arguments,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };

        using var process = Process.Start(psi) 
            ?? throw new InvalidOperationException("FFprobe 프로세스를 시작할 수 없습니다.");

        var stdout = process.StandardOutput.ReadToEnd();
        
        if (!process.WaitForExit(timeoutMs))
        {
            process.Kill();
            throw new TimeoutException("FFprobe 명령 실행 시간 초과");
        }

        return stdout;
    }

    /// <summary>
    /// 비디오 파일 정보 추출
    /// </summary>
    public static VideoInfo GetVideoInfo(string filePath)
    {
        if (!File.Exists(filePath))
            throw new FileNotFoundException("비디오 파일을 찾을 수 없습니다.", filePath);

        var output = RunCommand($"-i \"{filePath}\"");
        _logger?.LogDebug("FFmpeg output for {FilePath}: {Output}", filePath, output);

        // Duration 추출: "Duration: 00:05:23.45"
        var durationMatch = Regex.Match(output, @"Duration:\s*(\d+):(\d+):(\d+(?:\.\d+)?)");
        double duration = 0;
        if (durationMatch.Success)
        {
            duration = int.Parse(durationMatch.Groups[1].Value) * 3600 +
                      int.Parse(durationMatch.Groups[2].Value) * 60 +
                      double.Parse(durationMatch.Groups[3].Value);
        }

        // FPS 추출: "59.94 fps" 또는 "50 fps"
        var fpsMatch = Regex.Match(output, @"(\d+(?:\.\d+)?)\s*fps");
        double frameRate = fpsMatch.Success ? double.Parse(fpsMatch.Groups[1].Value) : 30.0;

        // 59.94fps 특별 처리
        if (Math.Abs(frameRate - 59.94) < 0.1 || Math.Abs(frameRate - 60) < 0.1)
        {
            frameRate = 59.94;
        }

        // 해상도 추출: "1920x1080"
        var resolutionMatch = Regex.Match(output, @",\s*(\d+)x(\d+)[\s,\[]");
        int width = resolutionMatch.Success ? int.Parse(resolutionMatch.Groups[1].Value) : 0;
        int height = resolutionMatch.Success ? int.Parse(resolutionMatch.Groups[2].Value) : 0;

        // 코덱 추출: "Video: h264"
        var codecMatch = Regex.Match(output, @"Video:\s*(\w+)");
        string codec = codecMatch.Success ? codecMatch.Groups[1].Value : "unknown";

        // 픽셀 포맷 추출: "yuv420p" 또는 "(progressive)"
        var pixelFormatMatch = Regex.Match(output, @"Video:\s*\w+[^,]*,\s*(\w+)");
        string pixelFormat = pixelFormatMatch.Success ? pixelFormatMatch.Groups[1].Value : "yuv420p";

        // 총 프레임 수 계산
        long totalFrames = (long)Math.Round(duration * frameRate);

        // Stride 계산 (BGR24 출력 기준: width * 3)
        int stride = width * 3;

        return new VideoInfo
        {
            Duration = duration,
            TotalFrames = totalFrames,
            GopSize = 1, // 요구사항에 따라 GOP=1
            Width = width,
            Height = height,
            Stride = stride,
            FrameRate = frameRate,
            FrameDuration = frameRate > 0 ? 1.0 / frameRate : 0,
            VideoCodec = codec,
            PixelFormat = pixelFormat,
            FilePath = filePath
        };
    }

    /// <summary>
    /// 시간(초)을 프레임 번호로 변환
    /// </summary>
    public static long TimeToFrame(double timeInSeconds, double frameRate)
    {
        return (long)Math.Round(timeInSeconds * frameRate);
    }

    /// <summary>
    /// 프레임 번호를 시간(초)으로 변환
    /// </summary>
    public static double FrameToTime(long frameNumber, double frameRate)
    {
        return frameRate > 0 ? frameNumber / frameRate : 0;
    }

    /// <summary>
    /// 시간을 타임코드 문자열로 변환 (HH:MM:SS.FF)
    /// </summary>
    public static string TimeToTimecode(double seconds, double frameRate)
    {
        var ts = TimeSpan.FromSeconds(seconds);
        int frames = (int)((seconds - Math.Floor(seconds)) * frameRate);
        return $"{ts.Hours:D2}:{ts.Minutes:D2}:{ts.Seconds:D2}.{frames:D2}";
    }

    /// <summary>
    /// 프레임 번호를 타임코드 문자열로 변환
    /// </summary>
    public static string FrameToTimecode(long frame, double frameRate)
    {
        return TimeToTimecode(FrameToTime(frame, frameRate), frameRate);
    }

    /// <summary>
    /// FFmpeg/FFprobe 설치 확인
    /// </summary>
    public static bool IsFFmpegAvailable()
    {
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = "ffmpeg",
                Arguments = "-version",
                RedirectStandardOutput = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };

            using var process = Process.Start(psi);
            process?.WaitForExit(5000);
            return process?.ExitCode == 0;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// 특정 프레임을 이미지로 추출
    /// </summary>
    public static async Task<byte[]> ExtractFrameAsync(
        string videoPath, 
        double timestamp, 
        int width,
        int height,
        CancellationToken cancellationToken = default)
    {
        var arguments = $"-ss {timestamp:F6} -i \"{videoPath}\" -vframes 1 -f rawvideo -pix_fmt bgr24 pipe:1";

        var psi = new ProcessStartInfo
        {
            FileName = "ffmpeg",
            Arguments = arguments,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };

        using var process = Process.Start(psi) 
            ?? throw new InvalidOperationException("FFmpeg 프로세스를 시작할 수 없습니다.");

        using var ms = new MemoryStream();
        await process.StandardOutput.BaseStream.CopyToAsync(ms, cancellationToken);
        
        await process.WaitForExitAsync(cancellationToken);
        
        return ms.ToArray();
    }
}
