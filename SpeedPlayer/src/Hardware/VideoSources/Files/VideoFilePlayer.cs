using FFmpeg.AutoGen;
using Microsoft.Extensions.Logging;
using SpeedPlayer.Core.Interfaces;
using SpeedPlayer.Core.Models;
using SpeedPlayer.Processing;
using System.Collections.Concurrent;

namespace SpeedPlayer.Hardware.VideoSources.Files;

public class VideoFilePlayer : IVideoSource, IDisposable
{
    private readonly ILogger<VideoFilePlayer> _logger;

    // --- 상태 관리 ---
    public bool IsLoaded { get; private set; } = false;
    public bool IsPlaying { get; private set; } = false;

    private double _speed = 1.0;
    public double Speed
    {
        get => _speed;
        set => _speed = Math.Clamp(value, 0.1, 16.0); // 0.1 ~ 16배속 제한
    }

    public PlaybackDirection Direction { get; set; } = PlaybackDirection.Forward;

    // --- 시간/프레임 계산 ---
    private double _virtualFrameIndex = 0.0; // 현재 재생 헤드의 정밀 위치 (소수점 포함)
    private long _lastRenderedFrameIndex = -1; // SDI로 마지막에 보낸 프레임 번호
    private long _totalFrames = 0;

    // --- FFmpeg 모듈 (보내주신 파일 활용) ---
    private VideoStreamDecoder? _decoder;
    private VideoFrameConverter? _converter;

    // --- 줌/크롭 상태 ---
    private int _zoomFactor = 1;
    private int _cropX = 0;
    private int _cropY = 0;

    // --- 버퍼링 및 스레딩 ---
    private readonly ConcurrentDictionary<long, ImageFrame> _frameCache = new();
    private readonly FrameBuffer _memoryPool; // 메모리 재사용 풀
    private Task? _decodingTask;
    private CancellationTokenSource? _decodeCts;
    private readonly object _stateLock = new object();

    // 현재 홀딩 중인 프레임 (일시정지 시 보여줄 이미지)
    private ImageFrame? _currentFrame = null;

    public VideoFilePlayer(ILogger<VideoFilePlayer> logger)
    {
        _logger = logger;
        // SDI 출력용 버퍼 풀 (1920x1080 UYVY = 4MB/frame). 넉넉하게 10개 준비
        _memoryPool = new FrameBuffer(10, 1920 * 1080 * 2);

        // FFmpeg 라이브러리 초기화 (앱 시작시 1회만 호출되면 좋음)
        if (!FFmpegInitializer.IsInitialized)
        {
            FFmpegInitializer.Initialize(logger);
        }
    }

    public bool LoadFile(string filePath)
    {
        Stop();
        CleanupDecoder();

        lock (_stateLock)
        {
            try
            {
                // 1. 디코더 열기
                _decoder = new VideoStreamDecoder(_logger, useHardwareDecoder: true);

                if (!System.IO.File.Exists(filePath))
                {
                    _logger.LogError("파일이 존재하지 않음: {FilePath}", filePath);
                    return false;
                }

                // 초기 줌 상태 반영하여 열기
                if (!_decoder.Open(filePath, _zoomFactor, _cropX, _cropY))
                {
                    _logger.LogError("파일 열기 실패: {FilePath}", filePath);
                    return false;
                }

                _totalFrames = _decoder.TotalFrames;

                // 2. 컨버터 초기화 (Source Format -> SDI UYVY Format)
                // SDI 출력 해상도인 1920x1080에 맞춤
                _converter = new VideoFrameConverter(
                    _decoder.Width, _decoder.Height, _decoder.PixelFormat,
                    1920, 1080, AVPixelFormat.AV_PIX_FMT_UYVY422);

                _virtualFrameIndex = 0;
                IsLoaded = true;

                // 3. 백그라운드 디코딩 시작
                StartBackgroundDecoding();

                _logger.LogInformation("동영상 로드 성공: {File} ({Frames} frames)", filePath, _totalFrames);
                return true;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "동영상 로드 중 예외 발생");
                CleanupDecoder();
                return false;
            }
        }
    }

    public int BufferdFramesCount
    {
        get
        {
            return _frameCache.Count;
        }
    }

    // --- IVideoSource 구현 (SDI에서 호출) ---
    public ImageFrame? GetNextFrame()
    {
        if (!IsLoaded) return null;

        lock (_stateLock)
        {
            // 1. 재생 중이면 가상 인덱스 이동 (속도/방향 적용)
            if (IsPlaying)
            {
                double step = Speed * (int)Direction;
                _virtualFrameIndex += step;

                // 동영상 끝/처음 도달 체크
                if (_virtualFrameIndex >= _totalFrames - 1)
                {
                    _virtualFrameIndex = _totalFrames - 1;
                    Pause();
                }
                else if (_virtualFrameIndex < 0)
                {
                    _virtualFrameIndex = 0;
                    Pause();
                }
            }

            // 2. 보여줘야 할 실제 프레임 번호
            long targetFrameIndex = (long)_virtualFrameIndex;

            // 3. 프레임이 바뀌어야 한다면 캐시에서 검색
            if (targetFrameIndex != _lastRenderedFrameIndex || _currentFrame == null)
            {
                if (_frameCache.TryRemove(targetFrameIndex, out var cachedFrame))
                {
                    // 이전 프레임 반납
                    if (_currentFrame != null) _memoryPool.FinishRendering(_currentFrame);

                    _currentFrame = cachedFrame;
                    _lastRenderedFrameIndex = targetFrameIndex;
                }
                else
                {
                    // 캐시 미스 (Buffer Underrun):
                    // 디코딩이 늦으면 그냥 이전 프레임 유지 (_currentFrame 리턴)
                    // 급하면 여기서 동기적으로 디코딩할 수도 있지만, 끊김 방지를 위해 유지 권장.
                }
            }

            return _currentFrame;
        }
    }

    public void ReturnFrame(ImageFrame frame)
    {
        // 이 클래스는 내부적으로 _currentFrame을 유지하므로
        // 외부에서 반납한다고 해서 바로 메모리를 해제하지 않습니다.
        // (다음 프레임으로 교체될 때 해제됨)
    }

    // --- 재생 제어 ---

    public void Play() => IsPlaying = true;

    public void Pause() => IsPlaying = false;

    public void Stop()
    {
        IsPlaying = false;
        Seek(0);
    }

    public void SetDirection(PlaybackDirection dir)
    {
        if (Direction != dir)
        {
            Direction = dir;
            // 방향이 바뀌면 미리 읽어둔 버퍼(Look-ahead)가 쓸모 없어짐
            ResetBuffer();
        }
    }

    public void Seek(long frameNumber)
    {
        lock (_stateLock)
        {
            // [수정] 파일이 로드되지 않았거나 프레임이 없는 경우 0으로 초기화하고 종료
            if (_totalFrames <= 0)
            {
                _virtualFrameIndex = 0;
                return;
            }

            _virtualFrameIndex = Math.Clamp(frameNumber, 0, _totalFrames - 1);
            _lastRenderedFrameIndex = -1; // 강제 갱신 유도
            ResetBuffer();
        }
    }

    // 한 프레임씩 이동 (Jog)
    public void Step(int frames)
    {
        Pause();
        Seek((long)_virtualFrameIndex + frames);
    }

    public void SetZoom(int zoomFactor, int cropX, int cropY)
    {
        _zoomFactor = zoomFactor;
        _cropX = cropX;
        _cropY = cropY;

        // 디코더에 즉시 반영 (VideoStreamDecoder가 내부적으로 처리)
        _decoder?.SetZoomRegion(_zoomFactor, _cropX, _cropY);

        // 줌 변경 시 현재 보여주는 프레임도 갱신되어야 하므로 캐시 초기화
        // (사용자 경험상 줌 조절 시 즉각 반응을 위해)
         ResetBuffer();
    }

    // --- 백그라운드 디코딩 루프 ---
    private void StartBackgroundDecoding()
    {
        _decodeCts = new CancellationTokenSource();
        _decodingTask = Task.Run(() => DecodingLoop(_decodeCts.Token));
    }

    private async Task DecodingLoop(CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            if (!IsLoaded || _decoder == null)
            {
                await Task.Delay(100, token);
                continue;
            }

            long startFrame;
            double speed;
            PlaybackDirection dir;

            lock (_stateLock)
            {
                startFrame = (long)_virtualFrameIndex;
                speed = Speed;
                dir = Direction;
            }

            // 미리 준비할 프레임 수 (속도가 빠르면 더 많이 준비)
            int lookAheadCount = 5;
            bool decodedAny = false;

            for (int i = 0; i < lookAheadCount; i++)
            {
                if (token.IsCancellationRequested) break;

                // 다음에 필요할 것으로 예상되는 프레임 계산
                // 예: 현재 100, 속도 2.5, 정방향 -> 100, 102, 105, 107 ...
                long nextIndex = startFrame + (long)(i * speed * (int)dir);

                if (nextIndex < 0 || nextIndex >= _totalFrames) continue;

                // 이미 캐시에 있으면 스킵
                if (_frameCache.ContainsKey(nextIndex)) continue;

                // 빈 버퍼 가져오기 (없으면 null)
                var buffer = _memoryPool.GetNextFrameForDecoding();
                if (buffer == null)
                {
                    // 버퍼가 꽉 참 -> 메인 스레드가 소비할 때까지 대기
                    break;
                }

                // *** 핵심: 보내주신 파일들을 이용한 실제 디코딩 ***
                bool success = false;
                try
                {
                    // 디코더 락 (VideoFilePlayer의 락과 분리하여 UI 블로킹 방지)
                    // VideoStreamDecoder 내부에도 lock이 있지만, 여기서 Seek+Decode를 원자적으로 묶기 위함
                     lock (_decoder)
                     {
                         if (_decoder.SeekToFrame(nextIndex))
                         {
                             if (_decoder.TryDecodeNextFrame(out var avFrame, applyZoom: true))
                             {
                                 // YUV -> UYVY (SDI) 변환 후 버퍼에 복사
                                 _converter?.ConvertToBuffer(avFrame, buffer.Data);
                                 success = true;
                             }
                         }
                     }
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "프레임 디코딩 실패: {Frame}", nextIndex);
                }

                if (success)
                {
                    _frameCache.TryAdd(nextIndex, buffer);
                    decodedAny = true;
                }
                else
                {
                    _memoryPool.FinishDecoding(buffer); // 실패 시 버퍼 반납
                }
            }

            // 아무것도 안 했으면(버퍼 꽉 참 or 로드 완료) 잠시 대기하여 CPU 절약
            if (!decodedAny)
            {
                await Task.Delay(10, token);
            }
        }
    }

    private void ResetBuffer()
    {
        // 캐시에 있는 모든 프레임을 메모리 풀로 반납하고 비움
        foreach (var key in _frameCache.Keys)
        {
            if (_frameCache.TryRemove(key, out var frame))
            {
                _memoryPool.FinishRendering(frame);
            }
        }
    }

    private void CleanupDecoder()
    {
        _decodeCts?.Cancel();
        try { _decodingTask?.Wait(500); } catch { }

        _decodingTask = null;
        _decodeCts?.Dispose();
        _decodeCts = null;

        ResetBuffer();

        _converter?.Dispose();
        _converter = null;

        _decoder?.Dispose();
        _decoder = null;

        IsLoaded = false;
    }

    public void Dispose()
    {
        Stop();
        CleanupDecoder();
        GC.SuppressFinalize(this);
    }
}

public enum PlaybackDirection
{
    Forward = 1,
    Backward = -1
}