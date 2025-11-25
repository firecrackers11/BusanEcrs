using FFmpeg.AutoGen;
using Microsoft.Extensions.Logging;
using System.Runtime.InteropServices;

namespace SpeedPlayer.Processing;

/// <summary>
/// FFmpeg.AutoGen 라이브러리 초기화
/// </summary>
public static class FFmpegInitializer
{
    private static bool _initialized = false;
    private static readonly object _lock = new();

    /// <summary>
    /// FFmpeg 라이브러리 초기화 (애플리케이션 시작 시 한 번 호출)
    /// </summary>
    public static void Initialize(ILogger? logger = null)
    {
        lock (_lock)
        {
            if (_initialized)
                return;

            try
            {
                // FFmpeg 라이브러리 경로 설정
                string libraryPath = GetFFmpegLibraryPath();
                logger?.LogInformation("FFmpeg library path: {Path}", libraryPath);

                // FFmpeg.AutoGen 7.x: ffmpeg.RootPath 사용
                ffmpeg.RootPath = libraryPath;

                // 버전 확인 (이 호출로 실제 라이브러리 로딩)
                var version = ffmpeg.av_version_info();
                logger?.LogInformation("FFmpeg initialized successfully. Version: {Version}", version);

                _initialized = true;
            }
            catch (Exception ex)
            {
                logger?.LogError(ex, "Failed to initialize FFmpeg");
                throw new InvalidOperationException("FFmpeg 초기화 실패. FFmpeg 라이브러리가 설치되어 있는지 확인하세요.", ex);
            }
        }
    }

    /// <summary>
    /// FFmpeg 라이브러리 경로 자동 감지
    /// </summary>
    private static string GetFFmpegLibraryPath()
    {
        // 1. 환경 변수 확인
        var envPath = Environment.GetEnvironmentVariable("FFMPEG_PATH");
        if (!string.IsNullOrEmpty(envPath) && Directory.Exists(envPath))
            return envPath;

        // 2. 운영체제별 기본 경로 확인
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
        {
            // Ubuntu/Debian 일반적인 경로들
            string[] linuxPaths =
            {
                "/usr/lib/x86_64-linux-gnu",      // Ubuntu/Debian x64
                "/usr/lib/aarch64-linux-gnu",      // Ubuntu/Debian ARM64
                "/usr/lib64",                       // RHEL/CentOS/Fedora x64
                "/usr/lib",                         // 일반
                "/usr/local/lib",                   // 직접 빌드한 경우
                "/opt/ffmpeg/lib"                   // 사용자 설치
            };

            foreach (var path in linuxPaths)
            {
                if (Directory.Exists(path) && ContainsFFmpegLibraries(path))
                    return path;
            }
        }
        else if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
        {
            // Windows에서는 실행 파일과 같은 디렉토리 또는 PATH에서 찾음
            string[] windowsPaths =
            {
                AppDomain.CurrentDomain.BaseDirectory,
                Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ffmpeg"),
                @"C:\ffmpeg\bin",
                @"C:\Program Files\ffmpeg\bin"
            };

            foreach (var path in windowsPaths)
            {
                if (Directory.Exists(path) && ContainsFFmpegLibraries(path))
                    return path;
            }
        }
        else if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
        {
            string[] macPaths =
            {
                "/usr/local/lib",
                "/opt/homebrew/lib",  // Apple Silicon
                "/usr/lib"
            };

            foreach (var path in macPaths)
            {
                if (Directory.Exists(path) && ContainsFFmpegLibraries(path))
                    return path;
            }
        }

        // 3. 현재 디렉토리
        var currentDir = AppDomain.CurrentDomain.BaseDirectory;
        if (ContainsFFmpegLibraries(currentDir))
            return currentDir;

        // 기본값 반환 (시스템 기본 경로 사용)
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
            return "/usr/lib/x86_64-linux-gnu";

        return currentDir;
    }

    /// <summary>
    /// 지정된 경로에 FFmpeg 라이브러리가 있는지 확인
    /// </summary>
    private static bool ContainsFFmpegLibraries(string path)
    {
        if (!Directory.Exists(path))
            return false;

        // 주요 FFmpeg 라이브러리 파일 확인
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
        {
            // Linux: libavcodec.so, libavformat.so 등
            return Directory.GetFiles(path, "libavcodec.so*").Length > 0 ||
                   Directory.GetFiles(path, "libavcodec.so.*").Length > 0;
        }
        else if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
        {
            // Windows: avcodec-*.dll
            return Directory.GetFiles(path, "avcodec*.dll").Length > 0;
        }
        else if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
        {
            // macOS: libavcodec.dylib
            return Directory.GetFiles(path, "libavcodec*.dylib").Length > 0;
        }

        return false;
    }

    /// <summary>
    /// FFmpeg 버전 정보 반환
    /// </summary>
    public static string GetVersion()
    {
        if (!_initialized)
            throw new InvalidOperationException("FFmpeg이 초기화되지 않았습니다. Initialize()를 먼저 호출하세요.");

        return ffmpeg.av_version_info();
    }

    /// <summary>
    /// 초기화 상태 확인
    /// </summary>
    public static bool IsInitialized => _initialized;
}