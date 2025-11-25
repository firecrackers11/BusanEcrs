using Microsoft.Extensions.Logging;
using SpeedPlayer.Hardware.VideoSources.Ndi; // NdiNative
using SpeedPlayer.Core.Models;
using SpeedPlayer.Core.Interfaces;
using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace SpeedPlayer.Hardware.VideoSources.Ndi;

public class NdiReceiver : IVideoSource, IDisposable
{
    private readonly ILogger<NdiReceiver> _logger;
    private readonly FrameBuffer _memoryPool; // 메모리 재사용 풀

    private IntPtr _receiverHandle = IntPtr.Zero;
    private Task? _receiveTask;
    private CancellationTokenSource? _cts;
    private bool _isRunning = false;

    // 현재 SDI로 내보낼 최신 프레임
    private ImageFrame? _latestFrame = null;
    private readonly object _lock = new object();

    // NDI 연결 상태
    public bool IsConnected => _receiverHandle != IntPtr.Zero;
    public string ConnectedSourceName { get; private set; } = string.Empty;

    public NdiReceiver(ILogger<NdiReceiver> logger)
    {
        _logger = logger;
        // NDI는 1080p UYVY 포맷을 사용. 버퍼 5개 정도면 충분
        _memoryPool = new FrameBuffer(5, 1920 * 1080 * 2);
    }

    public bool Connect(NdiNative.Source source)
    {
        Stop();

        try
        {
            var recvSettings = new NdiNative.RecvCreateV3Struct
            {
                Source = source,
                ColorFormat = NdiNative.ColorFormat_UYVY_BGRA, // SDI 호환 포맷
                Bandwidth = NdiNative.Bandwidth_Highest,
                AllowVideoFields = false,
                Name = "NDI Receiver"
            };

            _receiverHandle = NdiNative.RecvCreateV3(ref recvSettings);
            if (_receiverHandle == IntPtr.Zero)
            {
                _logger.LogError("NDI Receiver 생성 실패");
                return false;
            }

            ConnectedSourceName = source.Name;
            _isRunning = true;
            _cts = new CancellationTokenSource();
            _receiveTask = Task.Run(() => ReceiveLoop(_cts.Token));

            _logger.LogInformation("NDI 연결 성공: {Name}", source.Name);
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "NDI 연결 중 예외 발생");
            return false;
        }
    }

    // --- IVideoSource 구현 ---

    public ImageFrame? GetNextFrame()
    {
        if (!_isRunning) return null;

        lock (_lock)
        {
            // 가장 최신 프레임을 반환.
            // 주의: NDI는 실시간이므로 VideoFilePlayer와 달리
            // 호출 시점의 "가장 최신"을 주면 됩니다.
            // 만약 프레임이 아직 안 들어왔으면 null 또는 이전 프레임 유지.
            return _latestFrame;
        }
    }

    public void ReturnFrame(ImageFrame frame)
    {
        // Channel이나 SDI Output에서 사용이 끝난 프레임은
        // NdiReceiverApp이 소유하고 있으므로 여기서 처리 안 함.
        // 대신 ReceiveLoop에서 _latestFrame을 교체할 때
        // 이전 프레임을 반납하는 로직으로 메모리 순환을 시킴.
    }

    // --- 백그라운드 수신 루프 ---

    private void ReceiveLoop(CancellationToken token)
    {
        var videoFrame = new NdiNative.VideoFrameV2();
        var audioFrame = new NdiNative.AudioFrameV2(); // 오디오는 무시하지만 구조체는 필요

        while (!token.IsCancellationRequested && _isRunning)
        {
            // 1. NDI SDK로부터 프레임 캡처 (블로킹 아님, 타임아웃 지정)
            var frameType = NdiNative.RecvCaptureV2(
                _receiverHandle,
                ref videoFrame,
                ref audioFrame,
                IntPtr.Zero,
                100); // 100ms 대기

            if (frameType == NdiNative.FrameType.Video)
            {
                // 해상도 체크 (1920x1080만 처리한다고 가정)
                if (videoFrame.Width == 1920 && videoFrame.Height == 1080)
                {
                    ProcessVideoFrame(ref videoFrame);
                }

                // NDI SDK 메모리 해제
                NdiNative.RecvFreeVideoV2(_receiverHandle, ref videoFrame);
            }
            else if (frameType == NdiNative.FrameType.Audio)
            {
                NdiNative.RecvFreeAudioV2(_receiverHandle, ref audioFrame);
            }
            else if (frameType == NdiNative.FrameType.Error)
            {
                // 연결 끊김 등 처리
                Task.Delay(100).Wait();
            }
        }
    }

    private void ProcessVideoFrame(ref NdiNative.VideoFrameV2 ndiFrame)
    {
        // 1. 빈 버퍼 가져오기
        var buffer = _memoryPool.GetNextFrameForDecoding();
        if (buffer == null) return; // 버퍼 꽉 참 (드롭)

        try
        {
            // 2. NDI 데이터(포인터) -> 내 버퍼(배열)로 복사
            // UYVY는 stride * height
            int dataSize = 1920 * 1080 * 2;
            unsafe
            {
                // NDI stride가 다를 수 있으므로 라인별 복사 혹은 통복사 고려
                // 여기선 간단히 통복사 (NDI UYVY는 보통 Packed)
                Marshal.Copy(ndiFrame.Data, buffer.Data, 0, dataSize);
            }

            // 3. 최신 프레임 교체
            lock (_lock)
            {
                var oldFrame = _latestFrame;
                _latestFrame = buffer;

                // 이전에 들고 있던 최신 프레임은 이제 구식이므로 반납
                if (oldFrame != null)
                {
                    _memoryPool.FinishRendering(oldFrame);
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "NDI 프레임 복사 실패");
            _memoryPool.FinishDecoding(buffer); // 실패 시 반납
        }
    }

    public void Stop()
    {
        _isRunning = false;
        _cts?.Cancel();
        try { _receiveTask?.Wait(1000); } catch { }

        if (_receiverHandle != IntPtr.Zero)
        {
            NdiNative.RecvDestroy(_receiverHandle);
            _receiverHandle = IntPtr.Zero;
        }

        _cts?.Dispose();
        _cts = null;
    }

    public void Dispose()
    {
        Stop();
    }
}