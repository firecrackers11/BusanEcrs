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

    public long ElapsedTime
    {
        get
        {
            var fps = FrameRate;
            if (fps <= 0.0) return 0;

            // frame -> seconds -> milliseconds
            var ms = (_currentFrameIndex / fps) * 1000.0;

            // 소수점 반올림(원하면 Floor로 바꿔도 됩니다)
            return (long)Math.Round(ms, MidpointRounding.AwayFromZero);
        }
    }

    private double _speed = 1.0;
    public double Speed
    {
        get => _speed;
        set => _speed = Math.Clamp(value, -16.0, 16.0);
    }

    private double FrameRate => _decoder?.FrameRate ?? 0.0;

    // --- 프레임 위치 ---
    private double _currentFrameIndex = 0.0; // 소수점 단위의 정밀 위치
    private long _totalFrames = 0;

    // --- FFmpeg 및 메모리 ---
    private VideoStreamDecoder? _decoder;
    private VideoFrameConverter? _converter;

    // 단 하나의 재사용 가능한 버퍼 (Just-In-Time 디코딩용)
    private ImageFrame? _workingFrame;

    // 줌/크롭
    private int _zoomFactor = 1;
    private int _cropX = 0;
    private int _cropY = 0;

    public VideoFilePlayer(ILogger<VideoFilePlayer> logger)
    {
        _logger = logger;
    }

    // VideoChannel에서 버퍼링 대기 루프를 통과시키기 위해 항상 충분한 수 반환
    public bool IsPlaybackReady => true;

    public bool LoadFile(string filePath)
    {
        lock (_lock)
        {
            Cleanup();

            try
            {
                if (!File.Exists(filePath))
                {
                    _logger.LogError("File not found: {Path}", filePath);
                    return false;
                }

                _decoder = new VideoStreamDecoder(_logger, useHardwareDecoder: true);

                // 초기 줌 상태 반영하여 오픈
                if (!_decoder.Open(filePath, _zoomFactor, _cropX, _cropY))
                {
                    return false;
                }

                _totalFrames = _decoder.TotalFrames;

                // SDI 출력(DeckLink)에 맞춘 1920x1080 UYVY 변환기 생성
                // 필요하다면 해상도를 Config에서 받아오도록 수정 가능
                int targetWidth = 1920;
                int targetHeight = 1080;

                _converter = new VideoFrameConverter(
                    _decoder.Width, _decoder.Height, _decoder.PixelFormat,
                    targetWidth, targetHeight, AVPixelFormat.AV_PIX_FMT_UYVY422);

                // 단일 버퍼 할당 (UYVY는 픽셀당 2바이트)
                int bufferSize = targetWidth * targetHeight * 2;

                // ImageFrame 껍데기 생성 (데이터는 _bufferData를 계속 덮어씀)
                _workingFrame = new ImageFrame(bufferSize);

                _currentFrameIndex = 0;
                IsLoaded = true;

                // 로드 직후 첫 프레임 디코딩 준비 (썸네일 등)
                DecodeFrame((long)_currentFrameIndex);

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

    public ImageFrame? GetNextFrame()
    {
        lock (_lock)
        {
            if (!IsLoaded || _decoder == null || _workingFrame == null)
                return null;

            // 1. 재생 중이라면 위치 이동 계산
            if (IsPlaying)
            {
                double step = _speed * (int)Direction;
                _currentFrameIndex += step;

                // 루프 또는 정지 처리
                if (_currentFrameIndex >= _totalFrames - 1)
                {
                    _currentFrameIndex = _totalFrames - 1;
                    IsPlaying = false; // 끝에 도달하면 일시정지 (또는 Loop 옵션 처리)
                }
                else if (_currentFrameIndex <= 0)
                {
                    _currentFrameIndex = 0;
                    IsPlaying = false;
                }
            }

            long targetFrame = (long)_currentFrameIndex;

            // 2. 즉시 디코딩 (GOP=1 이므로 Seek 비용이 매우 낮음)
            // 반환값은 항상 내부 _workingFrame 인스턴스입니다.
            // VideoChannel 루프가 순차적(Get -> Output -> Return)이므로 데이터 오염 없음.
            bool success = DecodeFrame(targetFrame);

            return success ? _workingFrame : null;
        }
    }

    /// <summary>
    /// 내부적으로 Seek 후 Decode 수행하여 _bufferData 채움
    /// </summary>
    private bool DecodeFrame(long frameIndex)
    {
        if (_decoder == null || _converter == null) return false;

        try
        {
            // GOP=1 파일은 이 Seek가 매우 빠름
            if (_decoder.SeekToFrame(frameIndex))
            {
                // 줌/크롭 적용하여 디코딩
                if (_decoder.TryDecodeNextFrame(out AVFrame avFrame, applyZoom: true))
                {
                    // YUV/RGB -> UYVY 변환하여 _bufferData에 쓰기
                    _converter.ConvertToBuffer(avFrame, _workingFrame.Data);
                    return true;
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error decoding frame {Index}", frameIndex);
        }
        return false;
    }

    public void ReturnFrame(ImageFrame frame)
    {
        // 단일 버퍼 재사용 방식이므로 별도 해제 불필요.
        // 다음 GetNextFrame 호출 시 데이터가 덮어씌워짐.
    }

    // --- 제어 명령 ---

    public void Play()
    {
        lock (_lock) IsPlaying = true;
    }

    public void Pause()
    {
        lock (_lock) IsPlaying = false;
    }

    public void Stop()
    {
        lock (_lock)
        {
            IsPlaying = false;
            _currentFrameIndex = 0;
            DecodeFrame(0); // 정지 시 첫 프레임 보여주기
        }
    }

    public void Seek(long frameNumber)
    {
        lock (_lock)
        {
            if (!IsLoaded) return;
            _currentFrameIndex = Math.Clamp(frameNumber, 0, _totalFrames - 1);
            // Seek 후 즉시 화면 갱신을 원한다면 여기서 DecodeFrame을 호출할 수도 있음
            // 하지만 보통 Pipeline 루프가 돌면서 GetNextFrame에서 처리됨.
        }
    }
    
    public void SeekFromTime(long timeMs)
    {
        lock (_lock)
        {
            if (!IsLoaded) return;

            // 1. 프레임 레이트 가져오기
            var frameRate = _decoder.FrameRate;

            // 2. 밀리초(ms)를 프레임 번호로 변환
            // 예: 1500ms(1.5초) * 60fps = 90번째 프레임
            // 정밀도를 위해 1000.0(double)으로 나누어 계산 후 long으로 캐스팅합니다.
            long targetFrame = (long)((double)timeMs / 1000.0 * frameRate);

            // 3. 유효 범위(0 ~ 전체 프레임 수) 내로 제한하여 적용
            _currentFrameIndex = Math.Clamp(targetFrame, 0, _totalFrames - 1);
        }
    }

    public void Step(long frames)
    {
        lock (_lock)
        {
            IsPlaying = false; // Step은 보통 일시정지 상태에서 수행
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

            // 줌 변경 즉시 반영을 위해 현재 프레임 다시 디코딩
            // (Pipeline 루프가 Pause 상태여도 화면이 갱신되게 하려면
            //  VideoChannel 구조상 Pause 중에도 GetNextFrame을 계속 호출해야 함)
        }
    }

    private void Cleanup()
    {
        IsLoaded = false;
        IsPlaying = false;

        _converter?.Dispose();
        _converter = null;

        _decoder?.Dispose();
        _decoder = null;

        _workingFrame = null;
    }

    public void Dispose()
    {
        lock (_lock)
        {
            Cleanup();
        }
    }
}