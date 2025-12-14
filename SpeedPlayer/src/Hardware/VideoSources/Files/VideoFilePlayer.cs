using FFmpeg.AutoGen;
using Microsoft.Extensions.Logging;
using SpeedPlayer.Core.Interfaces;
using SpeedPlayer.Core.Models;
using SpeedPlayer.Processing;
using System.Runtime.InteropServices;

namespace SpeedPlayer.Hardware.VideoSources.Files;

public class VideoFilePlayer : IVideoSource, IDisposable
{
    private readonly ILogger<VideoFilePlayer> _logger;
    private readonly object _lock = new object();

    public int PlayerId { get; set; } = 0;

    // --- 상태 관리 ---
    public bool IsLoaded { get; private set; } = false;
    public bool IsPlaying { get; private set; } = false;
    public PlaybackDirection Direction { get; set; } = PlaybackDirection.Forward;

    // ... (ElapsedTime, Speed, FrameRate 등 기존 프로퍼티 유지) ...
    public long ElapsedTime
    {
        get
        {
            lock (_lock)
            {
                var fps = FrameRate;
                if (fps <= 0.0) return 0;
                var ms = (_currentFrameIndex / fps) * 1000.0;
                return (long)Math.Round(ms, MidpointRounding.AwayFromZero);
            }
        }
    }

    private double _speed = 1.0;
    public double Speed
    {
        get => _speed;
        set => _speed = Math.Clamp(value, -16.0, 16.0);
    }

    private double FrameRate => _decoder?.FrameRate ?? 0.0;

    private double _currentFrameIndex = 0.0;
    private long _totalFrames = 0;

    private VideoStreamDecoder? _decoder;
    private VideoFrameConverter? _converter;
    private ImageFrame? _workingFrame;

    private int _zoomFactor = 1;
    private int _cropX = 0;
    private int _cropY = 0;

    public VideoFilePlayer(ILogger<VideoFilePlayer> logger)
    {
        _logger = logger;
    }

    public bool IsPlaybackReady => true;

    public bool LoadFile(string filePath)
    {
        lock (_lock)
        {
            // 1. 기존 리소스 완벽 제거
            Cleanup();

            try
            {
                if (!File.Exists(filePath))
                {
                    _logger.LogError("File not found: {Path}", filePath);
                    return false;
                }

                // 2. 새 디코더 생성
                _decoder = new VideoStreamDecoder(_logger, useHardwareDecoder: false);

                if (!_decoder.Open(filePath, _zoomFactor, _cropX, _cropY))
                {
                    _logger.LogError("Decoder Open Failed");
                    return false;
                }

                _totalFrames = _decoder.TotalFrames;

                int targetWidth = 1920;
                int targetHeight = 1080;

                _converter = new VideoFrameConverter(
                    _decoder.Width, _decoder.Height, _decoder.PixelFormat,
                    targetWidth, targetHeight, AVPixelFormat.AV_PIX_FMT_UYVY422);

                int bufferSize = targetWidth * targetHeight * 2;
                _workingFrame = new ImageFrame(bufferSize);

                _currentFrameIndex = 0;
                IsLoaded = true;
                
                // 첫 프레임 로드
                DecodeFrame(0);

                _logger.LogInformation("Loaded: {Path}, Frames: {Frames}", filePath, _totalFrames);
                return true;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to load file");
                Cleanup();
                return false;
            }
        }
    }

    // ... (GetNextFrame, DecodeFrame, ReturnFrame 기존 로직 유지) ...

    public ImageFrame? GetNextFrame()
    {
        lock (_lock)
        {
            if (!IsLoaded || _decoder == null || _workingFrame == null)
                return null;

            if (IsPlaying)
            {
                double step = _speed * (int)Direction;
                _currentFrameIndex += step;

                if (_currentFrameIndex >= _totalFrames - 1)
                {
                    _currentFrameIndex = _totalFrames - 1;
                    IsPlaying = false;
                }
                else if (_currentFrameIndex <= 0)
                {
                    _currentFrameIndex = 0;
                    IsPlaying = false;
                }
            }

            // [최적화 추가]
            // 재생 중이 아니고(Pause), 
            // 요청하려는 프레임이 방금 디코딩해둔 프레임과 같다면?
            // -> 무거운 DecodeFrame(Seek 포함)을 건너뛰고 캐시된 _workingFrame 반환
            if (!IsPlaying && (long)_currentFrameIndex == _lastDecodedFrame)
            {
                return _workingFrame;
            }

            // 재생 중이거나, Seek로 인해 위치가 바뀌었을 때만 진짜 디코딩 수행
            bool success = DecodeFrame((long)_currentFrameIndex);
            return success ? _workingFrame : null;
        }
    }

    private long _lastDecodedFrame = -1;

    private bool DecodeFrame(long targetFrameIndex)
    {
        if (_decoder == null || _converter == null) return false;

        try
        {
            bool needSeek = true;

            // [최적화 핵심]
            // 만약 정방향 재생 중이고, 목표 프레임이 바로 다음 프레임이라면 Seek를 하지 않습니다.
            // (단, 재생 속도가 1배속이 아니거나 역방향이면 무조건 Seek해야 함)
            if (targetFrameIndex == _lastDecodedFrame + 1)
            {
                needSeek = false;
            }

            // 강제 Seek가 필요하거나, 프레임이 연속되지 않은 경우에만 Seek 수행
            if (needSeek)
            {
                if (!_decoder.SeekToFrame(targetFrameIndex))
                {
                    _logger.LogWarning($"Seek failed to frame {targetFrameIndex}");
                    return false;
                }
            }

            // [중요] Seek를 안 했다면 그냥 TryDecodeNextFrame을 호출하면 자연스럽게 다음 장을 가져옴
            if (_decoder.TryDecodeNextFrame(out AVFrame avFrame, applyZoom: false))
            {
                // 성공했다면 버퍼 변환
                _converter.ConvertToBuffer(avFrame, _workingFrame.Data);
            
                // 현재 디코딩한 프레임 번호 갱신
                _lastDecodedFrame = targetFrameIndex;
                return true;
            }
            else
            {
                // 디코딩 실패 (파일 끝 등) -> 로그 남기지 말고 false 리턴 (루프 종료용)
                return false; 
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error decoding frame {Index}", targetFrameIndex);
        }
        return false;
    }

    public void ReturnFrame(ImageFrame frame) { }

    public void Play()
    {
        lock (_lock) IsPlaying = true;
    }

    public void Pause()
    {
        lock (_lock) IsPlaying = false;
    }

    // [수정] Stop 호출 시 리소스 완전 제거
    public void Stop()
    {
        lock (_lock)
        {
            _logger.LogInformation("Stop called. Cleaning up resources.");
            IsPlaying = false;
            Cleanup(); // 여기서 리소스를 날려버립니다.
        }
    }

    public void Seek(long frameNumber)
    {
        lock (_lock)
        {
            if (!IsLoaded) return;
            _currentFrameIndex = Math.Clamp(frameNumber, 0, _totalFrames - 1);
        }
    }

    public void SeekFromTime(long timeMs)
    {
        lock (_lock)
        {
            if (!IsLoaded) return;
            var frameRate = _decoder.FrameRate;
            long targetFrame = (long)((double)timeMs / 1000.0 * frameRate);
            _currentFrameIndex = Math.Clamp(targetFrame, 0, _totalFrames - 1);
        }
    }
    
    // ... (Step, SetZoom 등 기존 로직 유지) ...
    public void Step(long frames)
    {
        lock (_lock)
        {
            IsPlaying = false; 
            Seek((long)_currentFrameIndex + frames);
        }
    }

    public void SetZoom(int zoomFactor, int cropX, int cropY)
    {
        lock (_lock)
        {
            _zoomFactor = zoomFactor;
            _cropX = cropX;
            _cropY = cropY;
            _decoder?.SetZoomRegion(_zoomFactor, _cropX, _cropY);
        }
    }

    // [핵심 수정] 리소스 해제 로직 강화
    private void Cleanup()
    {
        IsLoaded = false;
        IsPlaying = false;

        if (_converter != null)
        {
            _converter.Dispose();
            _converter = null;
        }

        if (_decoder != null)
        {
            _decoder.Dispose();
            _decoder = null;
        }

        _workingFrame = null;

        // [중요] FFmpeg/Hardware Decoder 사용 시 필수적인 강제 GC
        // Unmanaged 리소스(C++ 힙, GPU 핸들)가 즉시 해제되지 않아
        // 재로딩 시 메모리 부족이나 GPU 컨텍스트 충돌로 느려지는 현상을 막습니다.
        GC.Collect();
        GC.WaitForPendingFinalizers();
    }

    public void Dispose()
    {
        lock (_lock)
        {
            Cleanup();
        }
    }
}