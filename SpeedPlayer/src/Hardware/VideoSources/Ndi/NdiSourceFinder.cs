using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging;

namespace SpeedPlayer.Hardware.VideoSources.Ndi;

/// <summary>
/// NDI 소스 검색 및 열거
/// </summary>
public class NdiSourceFinder : IDisposable
{
    private readonly ILogger<NdiSourceFinder> _logger;
    private IntPtr _finderHandle = IntPtr.Zero;
    private bool _disposed = false;

    public NdiSourceFinder(ILogger<NdiSourceFinder> logger)
    {
        _logger = logger;
    }

    /// <summary>
    /// NDI Finder 초기화
    /// </summary>
    public void Initialize()
    {
        if (_finderHandle != IntPtr.Zero)
        {
            _logger.LogWarning("Finder already initialized");
            return;
        }

        var findSettings = new NdiNative.FindCreate
        {
            ShowLocalSources = true,
            Groups = null,
            ExtraIps = null
        };

        _finderHandle = NdiNative.FindCreateV2(ref findSettings);
        if (_finderHandle == IntPtr.Zero)
        {
            throw new InvalidOperationException("Failed to create NDI finder");
        }

        _logger.LogInformation("NDI Finder initialized");
    }

    /// <summary>
    /// 사용 가능한 NDI 소스 목록 가져오기
    /// </summary>
    /// <param name="timeoutSeconds">검색 타임아웃 (초)</param>
    /// <returns>NDI 소스 목록</returns>
    public List<NdiNative.Source> FindSources(int timeoutSeconds = 5)
    {
        if (_finderHandle == IntPtr.Zero)
        {
            throw new InvalidOperationException("Finder not initialized");
        }

        uint sourceCount = 0;
        IntPtr sourcesPtr = IntPtr.Zero;

        _logger.LogInformation("Searching for NDI sources...");

        // 소스 검색 (최대 timeoutSeconds)
        for (int i = 0; i < timeoutSeconds && sourceCount == 0; i++)
        {
            NdiNative.FindWaitForSources(_finderHandle, 1000);
            sourcesPtr = NdiNative.FindGetCurrentSources(_finderHandle, ref sourceCount);
            
            if (sourceCount == 0)
            {
                _logger.LogDebug("Searching... ({Elapsed}/{Total} seconds)", i + 1, timeoutSeconds);
            }
        }

        if (sourceCount == 0)
        {
            _logger.LogWarning("No NDI sources found");
            return new List<NdiNative.Source>();
        }

        // 소스 목록 복사
        var sources = new List<NdiNative.Source>();
        int sourceSize = Marshal.SizeOf<NdiNative.Source>();

        for (int i = 0; i < sourceCount; i++)
        {
            var source = Marshal.PtrToStructure<NdiNative.Source>(sourcesPtr + i * sourceSize);
            sources.Add(source);
            _logger.LogInformation("Found NDI source [{Index}]: {Name}", i, source.Name);
        }

        return sources;
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        if (_finderHandle != IntPtr.Zero)
        {
            NdiNative.FindDestroy(_finderHandle);
            _finderHandle = IntPtr.Zero;
            _logger.LogInformation("NDI Finder destroyed");
        }

        _disposed = true;
    }
}
