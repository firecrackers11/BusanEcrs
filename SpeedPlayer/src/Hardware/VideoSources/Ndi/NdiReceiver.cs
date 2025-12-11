using Microsoft.Extensions.Logging;
using SpeedPlayer.Hardware.VideoSources.Ndi; // NdiNative
using SpeedPlayer.Core.Models;
using SpeedPlayer.Core.Interfaces;
using System;
using System.Collections.Concurrent;
using System.Diagnostics;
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

    private readonly ConcurrentQueue<ImageFrame> _frameQueue = new ConcurrentQueue<ImageFrame>();
    private readonly int _maxBufferSize = 20;
    private readonly object _lock = new object();
    
    public int ChannelId { get; set; }

    // NDI 연결 상태
    public bool IsConnected => _receiverHandle != IntPtr.Zero;
    public string ConnectedSourceName { get; private set; } = string.Empty;
    public bool IsPlaybackReady => _frameQueue.Count >= 10;

    // 성능 모니터링
    private long _totalFramesReceived = 0;
    private long _totalFramesDropped = 0;
    private DateTime _lastLogTime = DateTime.Now;

    public NdiReceiver(ILogger<NdiReceiver> logger)
    {
        _logger = logger;
        // NDI는 1080p UYVY 포맷을 사용
        _memoryPool = new FrameBuffer(_maxBufferSize * 4, 1920 * 1080 * 2);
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

            // [수정] Task.Run 대신 LongRunning 옵션 사용
            // 이것은 스레드 풀이 아니라 '전용 스레드'를 하나 새로 만듭니다.
            _receiveTask = Task.Factory.StartNew(
                () => ReceiveLoop(_cts.Token),
                _cts.Token,
                TaskCreationOptions.LongRunning,
                TaskScheduler.Default
            );

            _logger.LogInformation("NDI 연결 성공: {Name}", source.Name);
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "NDI 연결 중 예외 발생");
            return false;
        }
    }

    public ImageFrame? GetNextFrame()
    {
        if (!_isRunning) return null;
        
        // 큐에서 가장 오래된 프레임을 가져옴 (FIFO)
        if (_frameQueue.TryDequeue(out var frame))
        {
            return frame;
        }

        return null;
    }

    public void ReturnFrame(ImageFrame frame)
    {
        // SDI 출력에서 사용이 끝난 프레임은 메모리 풀에 반납
        if (frame != null)
        {
            _memoryPool.FinishRendering(frame);
        }
    }

    // --- 백그라운드 수신 루프 (성능 최적화) ---
    private void ReceiveLoop(CancellationToken token)
    {
        // [추가] 이 스레드의 우선순위를 높임 (OS에게 끊기지 않게 해달라고 요청)
        Thread.CurrentThread.Priority = ThreadPriority.AboveNormal;
        
        var videoFrame = new NdiNative.VideoFrameV2();
        var audioFrame = new NdiNative.AudioFrameV2();
        
        int consecutiveNoFrames = 0;
        const int MAX_NO_FRAMES_BEFORE_DELAY = 5; // 5번 연속 프레임 없으면 대기

        while (!token.IsCancellationRequested && _isRunning)
        {
            // 1. NDI SDK로부터 프레임 캡처 (타임아웃 10ms - 실시간 처리)
            var frameType = NdiNative.RecvCaptureV2(
                _receiverHandle,
                ref videoFrame,
                ref audioFrame,
                IntPtr.Zero,
                100); // 10ms 타임아웃으로 변경 (100ms -> 10ms)

            if (frameType == NdiNative.FrameType.Video)
            {
                consecutiveNoFrames = 0; // 프레임 받았으니 카운터 리셋
                
                // 해상도 체크 (1920x1080만 처리)
                if (videoFrame.Width == 1920 && videoFrame.Height == 1080)
                {
                    ProcessVideoFrame(ref videoFrame);
                    _totalFramesReceived++;
                }

                // NDI SDK 메모리 해제
                NdiNative.RecvFreeVideoV2(_receiverHandle, ref videoFrame);
                
                // *** 중요: 프레임을 받았을 때는 지연 없이 바로 다음 프레임 수신 ***
            }
            else if (frameType == NdiNative.FrameType.Audio)
            {
                NdiNative.RecvFreeAudioV2(_receiverHandle, ref audioFrame);
                // 오디오만 있을 때도 계속 수신
            }
            else // FrameType.None 또는 Error
            {
                consecutiveNoFrames++;
                
                // 연속으로 여러 번 프레임이 없을 때만 짧은 대기
                if (consecutiveNoFrames >= MAX_NO_FRAMES_BEFORE_DELAY)
                {
                    //Thread.Sleep(1); // Task.Delay보다 Thread.Sleep이 더 정확
                    consecutiveNoFrames = 0;
                }
            }

            // 주기적으로 통계 로그 (10초마다)
            var now = DateTime.Now;
            if ((now - _lastLogTime).TotalSeconds >= 10)
            {
                var dropRate = _totalFramesReceived > 0 
                    ? (_totalFramesDropped * 100.0 / (_totalFramesReceived + _totalFramesDropped))
                    : 0;
                    
                // _logger.LogInformation(
                //     "채널 {Channel} NDI 통계 - 수신: {Received}, 드롭: {Dropped} ({Rate:F2}%), 버퍼: {Buffer}/{Max}",
                //     ChannelId, _totalFramesReceived, _totalFramesDropped, dropRate, 
                //     _frameQueue.Count, _maxBufferSize);
                    
                _lastLogTime = now;
            }
        }
    }
    
    private void ProcessVideoFrame(ref NdiNative.VideoFrameV2 ndiFrame)
    {
        // 1. 빈 버퍼 가져오기    
        var buffer = _memoryPool.GetNextFrameForDecoding();
        if (buffer == null)
        {
            // 버퍼 풀이 비었음 - 프레임 드롭
            _totalFramesDropped++;
            
            // 10개마다 한 번씩만 로그 (로그 스팸 방지)
            if (_totalFramesDropped % 10 == 1)
            {
                _logger.LogWarning(
                    "채널 {Channel} NDI 프레임 드롭 - 디코드 버퍼 부족 (총 드롭: {Dropped})",
                    ChannelId, _totalFramesDropped);
            }
            return;
        }

        try
        {
            // 2. NDI 데이터 복사 (stride 고려)
            int expectedDataSize = 1920 * 1080 * 2; // UYVY
            int actualStride = ndiFrame.LineStride; // NDI가 제공하는 실제 stride
            int height = ndiFrame.Height;

            unsafe
            {
                // stride가 예상과 다르면 라인별 복사, 같으면 통복사
                if (actualStride == 1920 * 2)
                {
                    // 통복사 (더 빠름)
                    Marshal.Copy(ndiFrame.Data, buffer.Data, 0, expectedDataSize);
                }
                else
                {
                    // 라인별 복사 (stride 불일치 대응)
                    byte* srcPtr = (byte*)ndiFrame.Data.ToPointer();
                    fixed (byte* dstPtr = buffer.Data)
                    {
                        int lineWidth = 1920 * 2;
                        for (int y = 0; y < height; y++)
                        {
                            Buffer.MemoryCopy(
                                srcPtr + (y * actualStride),
                                dstPtr + (y * lineWidth),
                                lineWidth,
                                lineWidth);
                        }
                    }
                }
            }

            // 3. 디코딩 완료
            _memoryPool.FinishDecoding(buffer);

            // 4. 프레임을 큐에 추가
            if (_frameQueue.Count >= _maxBufferSize)
            {
                // 큐가 꽉 찬 경우 가장 오래된 프레임을 버림
                if (_frameQueue.TryDequeue(out var oldFrame))
                {
                    _memoryPool.FinishRendering(oldFrame);
                    _totalFramesDropped++;
                    
                    // 출력 버퍼 가득참 경고 (10개마다)
                    if (_totalFramesDropped % 10 == 1)
                    {
                        // _logger.LogWarning(
                        //     "채널 {Channel} NDI 프레임 드롭 - 출력 버퍼 가득참 (큐: {Count}/{Max})",
                        //     ChannelId, _frameQueue.Count, _maxBufferSize);
                    }
                }
            }

            _frameQueue.Enqueue(buffer);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "NDI 프레임 복사 실패");
            _memoryPool.FinishDecoding(buffer); // 실패 시 반납
            _totalFramesDropped++;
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

        // 큐에 남아있는 프레임들을 모두 메모리 풀에 반납
        while (_frameQueue.TryDequeue(out var frame))
        {
            _memoryPool.FinishRendering(frame);
        }

        _cts?.Dispose();
        _cts = null;
        
        // 최종 통계 로그
        if (_totalFramesReceived > 0 || _totalFramesDropped > 0)
        {
            var dropRate = _totalFramesReceived > 0 
                ? (_totalFramesDropped * 100.0 / (_totalFramesReceived + _totalFramesDropped))
                : 0;
                
            _logger.LogInformation(
                "채널 {Channel} NDI 종료 - 총 수신: {Received}, 총 드롭: {Dropped} ({Rate:F2}%)",
                ChannelId, _totalFramesReceived, _totalFramesDropped, dropRate);
        }
    }

    public void Dispose()
    {
        Stop();
    }
}