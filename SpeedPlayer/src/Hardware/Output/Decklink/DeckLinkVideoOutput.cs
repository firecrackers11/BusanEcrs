using Microsoft.Extensions.Logging;
using SpeedPlayer.Core.Interfaces;
using SpeedPlayer.Core.Models;
using System.Collections.Concurrent;
using System.Runtime.InteropServices;

namespace SpeedPlayer.Hardware.Output.Decklink;

/// <summary>
/// DeckLink 비디오 출력 구현 (IVideoOutput)
/// SDK 15.2 기반
/// </summary>
public class DeckLinkVideoOutput : IVideoOutput
{
    private readonly ILogger<DeckLinkVideoOutput> _logger;
    private readonly DeckLinkDeviceFactory _deviceFactory;
    private readonly DeckLinkOutputConfiguration _config;

    private DeckLinkNative.DeckLinkOutputHandle _outputHandle;
    private DeckLinkNative.DisplayModeInfo _displayModeInfo;
    private DeckLinkNative.DeckLinkDeviceHandle _deviceHandle;

    private readonly ConcurrentQueue<DeckLinkNative.DeckLinkFrameHandle> _framePool = new();
    private readonly SemaphoreSlim _initLock = new(1, 1);
    private readonly CancellationTokenSource _disposeCts = new();

    private DeckLinkNative.FrameCompletedCallback? _frameCompletedCallback;
    private DeckLinkNative.PlaybackStoppedCallback? _playbackStoppedCallback;
    private GCHandle _callbackHandle;

    private long _currentFrameTime;
    private byte[]? _lastFrameData;
    private bool _isInitialized;
    private bool _isOutputEnabled;
    private bool _disposed;
    private IVideoSource _currentSource;

    public int ChannelNumber { get; }
    public bool IsActive => _isInitialized && _isOutputEnabled;

    public DeckLinkVideoOutput(
        int channelNumber,
        DeckLinkOutputConfiguration config,
        DeckLinkDeviceFactory deviceFactory,
        ILogger<DeckLinkVideoOutput> logger)
    {
        ChannelNumber = channelNumber;
        _config = config ?? throw new ArgumentNullException(nameof(config));
        _deviceFactory = deviceFactory ?? throw new ArgumentNullException(nameof(deviceFactory));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        await _initLock.WaitAsync(cancellationToken);
        try
        {
            if (_isInitialized)
            {
                _logger.LogWarning("Channel {Channel}: Already initialized", ChannelNumber);
                return;
            }

            _logger.LogInformation("Channel {Channel}: Initializing DeckLink output", ChannelNumber);

            // 1. 디바이스 찾기
            DeckLinkDeviceInfo? deviceInfo = null;
            if (!string.IsNullOrEmpty(_config.DeviceName))
            {
                deviceInfo = _deviceFactory.FindDeviceByName(_config.DeviceName);
            }
            else if (_config.DeviceIndex.HasValue)
            {
                deviceInfo = _deviceFactory.FindDeviceByIndex(_config.DeviceIndex.Value);
            }

            if (deviceInfo == null)
            {
                throw new InvalidOperationException(
                    $"Channel {ChannelNumber}: DeckLink device not found " +
                    $"(Name: {_config.DeviceName}, Index: {_config.DeviceIndex})");
            }

            _deviceHandle = deviceInfo.DeviceHandle;

            // 2. Output 인터페이스 가져오기
            _outputHandle = DeckLinkNative.DeckLink_GetOutputInterface(_deviceHandle);
            if (_outputHandle.Handle == IntPtr.Zero)
            {
                throw new InvalidOperationException(
                    $"Channel {ChannelNumber}: Failed to get output interface");
            }

            // 3. 출력 초기화
            var result = DeckLinkNative.DeckLink_InitializeOutput(
                _outputHandle,
                _config.DisplayMode,
                _config.PixelFormat,
                out _displayModeInfo);

            if (result != DeckLinkNative.DeckLinkResult.Ok)
            {
                throw new InvalidOperationException(
                    $"Channel {ChannelNumber}: Failed to initialize output: {result}. " +
                    $"Error: {DeckLinkNative.GetLastErrorMessage()}");
            }

            _logger.LogInformation(
                "Channel {Channel}: Display mode: {Width}x{Height}, " +
                "FrameDuration: {Duration}, TimeScale: {Scale}",
                ChannelNumber, _displayModeInfo.Width, _displayModeInfo.Height,
                _displayModeInfo.FrameDuration, _displayModeInfo.TimeScale);

            // 4. 콜백 설정
            SetupCallbacks();

            // 5. 비디오 출력 활성화
            result = DeckLinkNative.DeckLink_EnableVideoOutput(_outputHandle);
            if (result != DeckLinkNative.DeckLinkResult.Ok)
            {
                throw new InvalidOperationException(
                    $"Channel {ChannelNumber}: Failed to enable video output: {result}");
            }

            // 6. 프레임 풀 생성
            CreateFramePool();

            // 7. 스케줄된 재생 시작
            result = DeckLinkNative.DeckLink_StartScheduledPlayback(
                _outputHandle, 0, _displayModeInfo.TimeScale, 1.0);

            if (result != DeckLinkNative.DeckLinkResult.Ok)
            {
                throw new InvalidOperationException(
                    $"Channel {ChannelNumber}: Failed to start playback: {result}");
            }

            _isInitialized = true;
            _isOutputEnabled = true;
            _currentFrameTime = 0;

            _logger.LogInformation("Channel {Channel}: DeckLink output initialized successfully",
                ChannelNumber);
        }
        finally
        {
            _initLock.Release();
        }
    }

    public async Task OutputFrameAsync(VideoFrame frame, CancellationToken cancellationToken = default)
    {
        if (!_isInitialized || !_isOutputEnabled)
        {
            _logger.LogWarning("Channel {Channel}: Output not initialized or not enabled", ChannelNumber);
            return;
        }

        if (frame == null)
        {
            // 프레임이 없으면 마지막 프레임 반복
            if (_config.RepeatLastFrameOnStarvation && _lastFrameData != null)
            {
                await OutputLastFrameAsync(cancellationToken);
            }
            return;
        }

        // 버퍼 체크
        var bufferedCount = await GetBufferedFrameCountAsync();
        if (bufferedCount >= _config.MaxBufferedFrames)
        {
            // 버퍼가 가득 찬 - 프레임 드롭
            _logger.LogDebug("Channel {Channel}: Frame buffer full, dropping frame", ChannelNumber);
            return;
        }

        // 프레임 풀에서 가져오기
        if (!_framePool.TryDequeue(out var deckLinkFrame))
        {
            _logger.LogWarning("Channel {Channel}: Frame pool exhausted", ChannelNumber);
            return;
        }

        try
        {
            // 프레임 버퍼 잠금
            var lockResult = DeckLinkNative.DeckLink_LockFrameBuffer(
                deckLinkFrame, out var bufferPtr, out var bufferSize);

            if (lockResult != DeckLinkNative.DeckLinkResult.Ok)
            {
                _logger.LogError("Channel {Channel}: Failed to lock frame buffer", ChannelNumber);
                _framePool.Enqueue(deckLinkFrame); // 다시 풀에 반환
                return;
            }

            // 데이터 복사
            if (frame.Data.Length <= bufferSize)
            {
                Marshal.Copy(frame.Data, 0, bufferPtr, frame.Data.Length);
                _lastFrameData = (byte[])frame.Data.Clone(); // 마지막 프레임 저장
            }
            else
            {
                _logger.LogError("Channel {Channel}: Frame data too large ({Size} > {BufferSize})",
                    ChannelNumber, frame.Data.Length, bufferSize);
            }

            // 버퍼 잠금 해제
            DeckLinkNative.DeckLink_UnlockFrameBuffer(deckLinkFrame);

            // 프레임 스케줄링
            var scheduleResult = DeckLinkNative.DeckLink_ScheduleVideoFrame(
                _outputHandle,
                deckLinkFrame,
                _currentFrameTime,
                _displayModeInfo.FrameDuration,
                _displayModeInfo.TimeScale);

            if (scheduleResult != DeckLinkNative.DeckLinkResult.Ok)
            {
                _logger.LogError("Channel {Channel}: Failed to schedule frame", ChannelNumber);
                _framePool.Enqueue(deckLinkFrame);
                return;
            }

            _currentFrameTime += _displayModeInfo.FrameDuration;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Channel {Channel}: Error outputting frame", ChannelNumber);
            _framePool.Enqueue(deckLinkFrame);
        }
    }

    public async Task StopAsync(CancellationToken cancellationToken = default)
    {
        await _initLock.WaitAsync(cancellationToken);
        try
        {
            if (!_isOutputEnabled)
                return;

            _logger.LogInformation("Channel {Channel}: Stopping output", ChannelNumber);

            // 버퍼 비우기 대기
            await WaitForBufferDrainAsync(cancellationToken);

            // 재생 중지
            var result = DeckLinkNative.DeckLink_GetScheduledStreamTime(
                _outputHandle, _displayModeInfo.TimeScale, out var streamTime, out _);

            if (result == DeckLinkNative.DeckLinkResult.Ok)
            {
                DeckLinkNative.DeckLink_StopScheduledPlayback(
                    _outputHandle, streamTime, _displayModeInfo.TimeScale);
            }

            // 비디오 출력 비활성화
            DeckLinkNative.DeckLink_DisableVideoOutput(_outputHandle);

            _isOutputEnabled = false;

            _logger.LogInformation("Channel {Channel}: Output stopped", ChannelNumber);
        }
        finally
        {
            _initLock.Release();
        }
    }

    public void SetSource(IVideoSource source)
    {
        _currentSource = source;
    }

    #region Private Methods

    private void SetupCallbacks()
    {
        _frameCompletedCallback = OnFrameCompleted;
        _playbackStoppedCallback = OnPlaybackStopped;

        // 콜백을 GC로부터 보호
        _callbackHandle = GCHandle.Alloc(this);

        var result = DeckLinkNative.DeckLink_SetFrameCompletionCallback(
            _outputHandle,
            _frameCompletedCallback,
            _playbackStoppedCallback,
            GCHandle.ToIntPtr(_callbackHandle));

        if (result != DeckLinkNative.DeckLinkResult.Ok)
        {
            _logger.LogWarning("Channel {Channel}: Failed to set callbacks: {Result}",
                ChannelNumber, result);
        }
    }

    private void CreateFramePool()
    {
        _logger.LogDebug("Channel {Channel}: Creating frame pool ({Count} frames)",
            ChannelNumber, _config.MaxBufferedFrames);

        for (int i = 0; i < _config.MaxBufferedFrames; i++)
        {
            var frame = DeckLinkNative.DeckLink_CreateVideoFrame(
                _outputHandle,
                _displayModeInfo.Width,
                _displayModeInfo.Height,
                _displayModeInfo.RowBytes,
                _config.PixelFormat);

            if (frame.Handle != IntPtr.Zero)
            {
                _framePool.Enqueue(frame);
            }
            else
            {
                _logger.LogWarning("Channel {Channel}: Failed to create frame {Index}",
                    ChannelNumber, i);
            }
        }
    }

    private async Task<uint> GetBufferedFrameCountAsync()
    {
        var result = DeckLinkNative.DeckLink_GetBufferedVideoFrameCount(
            _outputHandle, out var count);

        return result == DeckLinkNative.DeckLinkResult.Ok ? count : 0;
    }

    private async Task OutputLastFrameAsync(CancellationToken cancellationToken)
    {
        if (_lastFrameData == null)
            return;

        if (!_framePool.TryDequeue(out var deckLinkFrame))
            return;

        try
        {
            var lockResult = DeckLinkNative.DeckLink_LockFrameBuffer(
                deckLinkFrame, out var bufferPtr, out var bufferSize);

            if (lockResult == DeckLinkNative.DeckLinkResult.Ok)
            {
                Marshal.Copy(_lastFrameData, 0, bufferPtr, Math.Min(_lastFrameData.Length, bufferSize));
                DeckLinkNative.DeckLink_UnlockFrameBuffer(deckLinkFrame);

                DeckLinkNative.DeckLink_ScheduleVideoFrame(
                    _outputHandle,
                    deckLinkFrame,
                    _currentFrameTime,
                    _displayModeInfo.FrameDuration,
                    _displayModeInfo.TimeScale);

                _currentFrameTime += _displayModeInfo.FrameDuration;
            }
            else
            {
                _framePool.Enqueue(deckLinkFrame);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Channel {Channel}: Error repeating last frame", ChannelNumber);
            _framePool.Enqueue(deckLinkFrame);
        }
    }

    private async Task WaitForBufferDrainAsync(CancellationToken cancellationToken)
    {
        const int maxWaitMs = 5000;
        const int pollIntervalMs = 100;
        int elapsed = 0;

        while (elapsed < maxWaitMs && !cancellationToken.IsCancellationRequested)
        {
            var count = await GetBufferedFrameCountAsync();
            if (count == 0)
                break;

            await Task.Delay(pollIntervalMs, cancellationToken);
            elapsed += pollIntervalMs;
        }

        if (elapsed >= maxWaitMs)
        {
            _logger.LogWarning("Channel {Channel}: Buffer drain timeout", ChannelNumber);
        }
    }

    #endregion

    #region Callbacks

    private void OnFrameCompleted(DeckLinkNative.DeckLinkFrameHandle completedFrame, IntPtr userData)
    {
        // 완료된 프레임을 풀에 반환
        _framePool.Enqueue(completedFrame);
    }

    private void OnPlaybackStopped(IntPtr userData)
    {
        _logger.LogInformation("Channel {Channel}: Playback stopped callback", ChannelNumber);
    }

    #endregion

    #region IDisposable

    public void Dispose()
    {
        if (_disposed)
            return;

        _logger.LogInformation("Channel {Channel}: Disposing DeckLink output", ChannelNumber);

        _disposeCts.Cancel();

        // 출력 중지
        StopAsync(CancellationToken.None).GetAwaiter().GetResult();

        // 프레임 풀 정리
        while (_framePool.TryDequeue(out var frame))
        {
            DeckLinkNative.DeckLink_ReleaseFrame(frame);
        }

        // Output 해제
        if (_outputHandle.Handle != IntPtr.Zero)
        {
            DeckLinkNative.DeckLink_ReleaseOutput(_outputHandle);
            _outputHandle = default;
        }

        // 디바이스 해제
        if (_deviceHandle.Handle != IntPtr.Zero)
        {
            DeckLinkNative.DeckLink_ReleaseDevice(_deviceHandle);
            _deviceHandle = default;
        }

        // 콜백 핸들 해제
        if (_callbackHandle.IsAllocated)
        {
            _callbackHandle.Free();
        }

        _initLock.Dispose();
        _disposeCts.Dispose();

        _disposed = true;

        _logger.LogInformation("Channel {Channel}: DeckLink output disposed", ChannelNumber);
    }

    #endregion
}