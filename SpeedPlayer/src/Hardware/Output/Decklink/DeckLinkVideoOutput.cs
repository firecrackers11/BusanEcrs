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

    // [추가] 상태 변수
    private bool _isInterlacedMode = false; // 인터레이스 모드 여부
    private byte[]? _compositionBuffer;     // 인터레이스 합성을 위한 버퍼
    private int _fieldCounter = 0;          // 0=Upper, 1=Lower
    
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

    // [추가] 명시적으로 재생을 시작하는 메서드
    public void StartPlayback()
    {
        if (!_isInitialized || !_isOutputEnabled) return;

        _fieldCounter = 0;
        
        // Preroll이 끝난 후 이 메서드를 호출하여 하드웨어 클럭을 시작시킵니다.
        // 시작 시간(0)은 첫 번째 프레임의 시간과 맞춰야 합니다.
        var result = DeckLinkNative.DeckLink_StartScheduledPlayback(
            _outputHandle, 0, _displayModeInfo.TimeScale, 1.0);

        if (result != DeckLinkNative.DeckLinkResult.Ok)
        {
            _logger.LogError("Failed to start playback");
        }
        else
        {
            _logger.LogInformation("Channel {Ch}: Playback Started!", ChannelNumber);
        }
    }

    // [추가] 현재 버퍼링된(스케줄된) 프레임 수를 확인하는 메서드 (외부 공개)
    public async Task<uint> GetBufferedFrameCountAsync()
    {
        // 기존의 private 메서드를 public으로 변경하거나 래핑
        var result = DeckLinkNative.DeckLink_GetBufferedVideoFrameCount(
            _outputHandle, out var count);
        return result == DeckLinkNative.DeckLinkResult.Ok ? count : 0;
    }

    public async Task<bool> IsBufferedFrameFullAsync()
    {
        var bufferedCount = await GetBufferedFrameCountAsync();
        return bufferedCount >= _config.MaxBufferedFrames;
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

            var displayMode = _config.DisplayMode;
    
            // 인터레이스 모드인지 확인 (BMD SDK 상수 값에 따라 조건 추가 가능)
            _isInterlacedMode = displayMode == DeckLinkNative.DisplayModeEnum.Mode1080i5994;
            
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
            
            _displayModeInfo.Width = 1920;
            _displayModeInfo.Height = 1080;
            _displayModeInfo.RowBytes = 1920 * 2;
            
            if (displayMode == DeckLinkNative.DisplayModeEnum.Mode1080p50)
            {
                _displayModeInfo.FrameDuration = 1000;
                _displayModeInfo.TimeScale = 50000;    
            }
            else if (displayMode == DeckLinkNative.DisplayModeEnum.Mode1080p5994)
            {
                _displayModeInfo.FrameDuration = 1001;
                _displayModeInfo.TimeScale = 60000; 
            }
            else if (displayMode == DeckLinkNative.DisplayModeEnum.Mode1080i5994)
            {
                _displayModeInfo.FrameDuration = 1001;
                _displayModeInfo.TimeScale = 30000; 
            }
            
            if (_isInterlacedMode)
            {
                _compositionBuffer = new byte[_displayModeInfo.RowBytes * _displayModeInfo.Height];
                _fieldCounter = 0;
                _logger.LogInformation("Output Mode is Interlaced. Interleaving logic enabled.");
            }
            else
            {
                _compositionBuffer = null; // 프로그레시브면 불필요
                _logger.LogInformation("Output Mode is Progressive. Direct pass-through enabled.");
            }
            
            _logger.LogInformation(
                "Channel {Channel}: Display mode: {Width}x{Height}, " +
                "FrameDuration: {Duration}, TimeScale: {Scale}",
                ChannelNumber, _displayModeInfo.Width, _displayModeInfo.Height,
                _displayModeInfo.FrameDuration, _displayModeInfo.TimeScale);
            
            // 3. 출력 초기화
            var result = DeckLinkNative.DeckLink_InitializeOutput(
                _outputHandle,
                //DeckLinkNative.DisplayModeEnum.Mode1080p5994,
                displayMode,
                _config.PixelFormat,
                out _displayModeInfo);
            
            if (result != DeckLinkNative.DeckLinkResult.Ok)
            {
                throw new InvalidOperationException(
                    $"Channel {ChannelNumber}: Failed to initialize output: {result}. " +
                    $"Error: {DeckLinkNative.GetLastErrorMessage()}");
            }

            // 4. 콜백 설정
            SetupCallbacks();
            
            // 5. 비디오 출력 활성화
            result = DeckLinkNative.DeckLink_EnableVideoOutput(_outputHandle, displayMode);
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

    // [수정] 메인 출력 함수 (분기 처리)
    public async Task<bool> OutputFrameAsync(ImageFrame frame, CancellationToken cancellationToken = default)
    {
        if (!_isInitialized || !_isOutputEnabled) return false;
        if (frame == null) return false;

        // 공통: 버퍼 꽉 참 방지 (Back-pressure)
        var bufferedCount = await GetBufferedFrameCountAsync();
        if (bufferedCount >= _config.MaxBufferedFrames)
        {
            return false; 
        }

        // 모드에 따라 다른 처리
        if (_isInterlacedMode)
        {
            return ProcessInterlacedFrame(frame);
        }
        else
        {
            return ProcessProgressiveFrame(frame);
        }
    }
    
    // [A] 기존 로직 (Progressive: 1 Input -> 1 Output)
    private bool ProcessProgressiveFrame(ImageFrame frame)
    {
        if (!_framePool.TryDequeue(out var deckLinkFrame)) return false;

        try
        {
            DeckLinkNative.DeckLink_LockFrameBuffer(
                deckLinkFrame, out var bufferPtr, out var bufferSize);

            // 들어온 프레임 그대로 복사
            Marshal.Copy(frame.Data, 0, bufferPtr, frame.Data.Length);

            // (필요 시 LastFrame 저장 로직 유지)

            DeckLinkNative.DeckLink_UnlockFrameBuffer(deckLinkFrame);

            var scheduleResult = DeckLinkNative.DeckLink_ScheduleVideoFrame(
                _outputHandle,
                deckLinkFrame,
                _currentFrameTime,
                _displayModeInfo.FrameDuration,
                _displayModeInfo.TimeScale);

            if (scheduleResult == DeckLinkNative.DeckLinkResult.Ok)
            {
                _currentFrameTime += _displayModeInfo.FrameDuration;
                return true;
            }
            else
            {
                _framePool.Enqueue(deckLinkFrame);
                return false;
            }
        }
        catch
        {
            _framePool.Enqueue(deckLinkFrame);
            return false;
        }
    }

    // [B] 신규 로직 (Interlaced: 2 Input -> 1 Output)
    private bool ProcessInterlacedFrame(ImageFrame frame)
    {
        // 안전 장치
        if (_compositionBuffer == null) return false;

        unsafe
        {
            int height = _displayModeInfo.Height;
            int rowBytes = _displayModeInfo.RowBytes;

            fixed (byte* srcPtr = frame.Data)
            fixed (byte* destPtr = _compositionBuffer)
            {
                // _fieldCounter가 0이면 짝수 줄(Upper), 1이면 홀수 줄(Lower)
                int startLine = (_fieldCounter == 0) ? 0 : 1;

                for (int line = startLine; line < height; line += 2)
                {
                    byte* srcLine = srcPtr + (line * rowBytes);
                    byte* destLine = destPtr + (line * rowBytes);
                    Buffer.MemoryCopy(srcLine, destLine, rowBytes, rowBytes);
                }
            }
        }

        if (_fieldCounter == 0)
        {
            // 첫 번째 장(Upper) 처리 완료. 홀수 장 대기.
            _fieldCounter = 1;
            return true; // VideoChannel에게는 성공으로 보고하여 다음 장을 받음
        }
        else
        {
            // 두 번째 장(Lower) 처리 완료 -> 진짜 전송

            if (!_framePool.TryDequeue(out var deckLinkFrame)) return false;

            try
            {
                DeckLinkNative.DeckLink_LockFrameBuffer(
                    deckLinkFrame, out var bufferPtr, out var bufferSize);

                // 완성된 _compositionBuffer를 하드웨어 버퍼로 복사
                Marshal.Copy(_compositionBuffer, 0, bufferPtr, _compositionBuffer.Length);

                DeckLinkNative.DeckLink_UnlockFrameBuffer(deckLinkFrame);

                var scheduleResult = DeckLinkNative.DeckLink_ScheduleVideoFrame(
                    _outputHandle,
                    deckLinkFrame,
                    _currentFrameTime,
                    _displayModeInfo.FrameDuration,
                    _displayModeInfo.TimeScale);

                if (scheduleResult == DeckLinkNative.DeckLinkResult.Ok)
                {
                    _currentFrameTime += _displayModeInfo.FrameDuration;
                    _fieldCounter = 0; // 리셋
                    return true;
                }
                else
                {
                    _framePool.Enqueue(deckLinkFrame);
                    return false;
                }
            }
            catch
            {
                _framePool.Enqueue(deckLinkFrame);
                return false;
            }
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
            _fieldCounter = 0;

            _logger.LogInformation("Channel {Channel}: Output stopped", ChannelNumber);
        }
        finally
        {
            _initLock.Release();
        }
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