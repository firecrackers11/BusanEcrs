using FFmpeg.AutoGen;
using Microsoft.Extensions.Logging;
using SpeedPlayer.Core.Models;

namespace SpeedPlayer.Processing;

/// <summary>
/// FFmpeg.AutoGen 기반 비디오 스트림 디코더
/// </summary>
public unsafe class VideoStreamDecoder : IDisposable
{
    private readonly ILogger? _logger;
    private readonly bool _useHardwareDecoder;
    private readonly object _decoderLock = new(); // 스레드 동기화용 lock

    private AVFormatContext* _formatContext;
    private AVCodecContext* _codecContext;
    private AVPacket* _packet;
    private AVFrame* _frame;
    private AVFrame* _swFrame;
    private AVBufferRef* _hwDeviceCtx;
    
    private int _streamIndex;
    private AVRational _timeBase;
    private double _avgFrameDuration;

    private ZoomFrameProcessor? _zoomProcessor;
    private int _zoomFactor = 1;
    private int _cropX;
    private int _cropY;

    private bool _disposed;

    public string CodecName { get; private set; } = string.Empty;
    public int Width { get; private set; }
    public int Height { get; private set; }
    public AVPixelFormat PixelFormat { get; private set; } = AVPixelFormat.AV_PIX_FMT_YUV420P;
    public double FrameRate { get; private set; }
    public long TotalFrames { get; private set; }
    public double Duration { get; private set; }
    public double FrameDuration => _avgFrameDuration;

    public VideoStreamDecoder(ILogger? logger = null, bool useHardwareDecoder = false)
    {
        _logger = logger;
        _useHardwareDecoder = useHardwareDecoder;

        // FFmpeg 로그 레벨 설정
        ffmpeg.av_log_set_level(ffmpeg.AV_LOG_WARNING);
    }

    /// <summary>
    /// 비디오 파일 열기
    /// </summary>
    public bool Open(string filePath, int zoomFactor = 1, int cropX = 0, int cropY = 0)
    {
        lock (_decoderLock)
        {
            try
            {
                _zoomFactor = zoomFactor;
                _cropX = cropX;
                _cropY = cropY;

                _formatContext = ffmpeg.avformat_alloc_context();
                var formatContext = _formatContext;

                var result = ffmpeg.avformat_open_input(&formatContext, filePath, null, null);
                if (result < 0)
                {
                    _logger?.LogError("Failed to open file: {FilePath}, error: {Error}", filePath, result);
                    return false;
                }

                result = ffmpeg.avformat_find_stream_info(_formatContext, null);
                if (result < 0)
                {
                    _logger?.LogError("Failed to find stream info, error: {Error}", result);
                    return false;
                }

                // 비디오 스트림 찾기
                AVStream* videoStream = null;
                for (var i = 0; i < _formatContext->nb_streams; i++)
                {
                    if (_formatContext->streams[i]->codecpar->codec_type == AVMediaType.AVMEDIA_TYPE_VIDEO)
                    {
                        videoStream = _formatContext->streams[i];
                        _streamIndex = i;
                        _timeBase = videoStream->time_base;
                        break;
                    }
                }

                if (videoStream == null)
                {
                    _logger?.LogError("No video stream found in file: {FilePath}", filePath);
                    return false;
                }

                // 코덱 찾기 및 설정
                var codecId = videoStream->codecpar->codec_id;
                var codec = ffmpeg.avcodec_find_decoder(codecId);
                if (codec == null)
                {
                    _logger?.LogError("Unsupported codec: {CodecId}", codecId);
                    return false;
                }

                _codecContext = ffmpeg.avcodec_alloc_context3(codec);
                ffmpeg.avcodec_parameters_to_context(_codecContext, videoStream->codecpar);

                // 에러 무시 플래그 설정 (손상된 비디오 파일 처리)
                _codecContext->err_recognition = ffmpeg.AV_EF_IGNORE_ERR;

                // 스레드 설정 - 싱글 스레드로 설정하여 동기화 문제 방지
                _codecContext->thread_count = 1;
                _codecContext->thread_type = 0; // 멀티스레딩 비활성화

                // 스트림 에러 복구를 위한 플래그 설정
                _formatContext->flags |= ffmpeg.AVFMT_FLAG_GENPTS;

                // 하드웨어 디코딩 설정 (옵션)
                if (_useHardwareDecoder)
                {
                    SetupHardwareDecoder();
                }

                result = ffmpeg.avcodec_open2(_codecContext, codec, null);
                if (result < 0)
                {
                    _logger?.LogError("Failed to open codec, error: {Error}", result);
                    return false;
                }

                // 속성 설정
                CodecName = ffmpeg.avcodec_get_name(codecId);
                Width = _codecContext->width;
                Height = _codecContext->height;
                PixelFormat = _codecContext->pix_fmt;

                // 프레임 레이트 계산
                var avgFrameRate = ffmpeg.av_q2d(videoStream->avg_frame_rate);
                
                // 59.94fps 특별 처리
                if (Math.Abs(avgFrameRate - 59.94) < 0.1 || Math.Abs(avgFrameRate - 60) < 0.1)
                {
                    FrameRate = 59.94;
                    _avgFrameDuration = 1.0 / 59.94;
                }
                else
                {
                    FrameRate = avgFrameRate;
                    _avgFrameDuration = avgFrameRate > 0 ? 1.0 / avgFrameRate : 0;
                }

                Duration = (double)_formatContext->duration / ffmpeg.AV_TIME_BASE;
                TotalFrames = (long)Math.Round(Duration * FrameRate);

                // 패킷 및 프레임 할당
                _packet = ffmpeg.av_packet_alloc();
                _frame = ffmpeg.av_frame_alloc();
                _swFrame = ffmpeg.av_frame_alloc();

                // 줌 프로세서 초기화
                _zoomProcessor = new ZoomFrameProcessor(Width, Height, PixelFormat);
                _zoomProcessor.SetZoomRegion(_zoomFactor, _cropX, _cropY);
                _zoomProcessor.Initialize();

                _logger?.LogInformation("Opened video: {FilePath}, {Width}x{Height} @ {FrameRate}fps, Duration: {Duration}s",
                    filePath, Width, Height, FrameRate, Duration);

                return true;
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Exception while opening video: {FilePath}", filePath);
                return false;
            }
        }
    }

    /// <summary>
    /// 다음 프레임 디코딩
    /// </summary>
    public bool TryDecodeNextFrame(out AVFrame frame, bool applyZoom = true)
    {
        lock (_decoderLock)
        {
            frame = default;

            if (_formatContext == null || _codecContext == null)
                return false;

            ffmpeg.av_frame_unref(_frame);
            ffmpeg.av_frame_unref(_swFrame);

            int errorCode;
            AVFrame* decodedFrame = null;

            do
            {
                try
                {
                    // 비디오 스트림의 패킷을 읽을 때까지 반복
                    do
                    {
                        errorCode = ffmpeg.av_read_frame(_formatContext, _packet);
                        if (errorCode == ffmpeg.AVERROR_EOF)
                        {
                            ffmpeg.av_packet_unref(_packet);
                            return false;
                        }

                        // 읽기 에러 시 건너뛰고 계속
                        if (errorCode < 0)
                        {
                            ffmpeg.av_packet_unref(_packet);
                            continue;
                        }
                    }
                    while (_packet->stream_index != _streamIndex);

                    errorCode = ffmpeg.avcodec_send_packet(_codecContext, _packet);
                }
                finally
                {
                    ffmpeg.av_packet_unref(_packet);
                }

                if (errorCode < 0 && errorCode != ffmpeg.AVERROR(ffmpeg.EAGAIN))
                {
                    // 패킷 전송 실패 시 다음 패킷 시도
                    continue;
                }

                errorCode = ffmpeg.avcodec_receive_frame(_codecContext, _frame);
            }
            while (errorCode == ffmpeg.AVERROR(ffmpeg.EAGAIN));

            if (errorCode < 0)
                return false;

            // 하드웨어 프레임인 경우 소프트웨어 프레임으로 변환
            if (_frame->format == (int)AVPixelFormat.AV_PIX_FMT_D3D11 ||
                _frame->format == (int)AVPixelFormat.AV_PIX_FMT_VAAPI)
            {
                if (ffmpeg.av_hwframe_transfer_data(_swFrame, _frame, 0) < 0)
                {
                    _logger?.LogError("Failed to transfer hardware frame to system memory");
                    return false;
                }
                decodedFrame = _swFrame;
            }
            else
            {
                decodedFrame = _frame;
            }

            // 줌 처리 적용
            if (applyZoom && _zoomProcessor != null && _zoomFactor > 1)
            {
                var zoomedFrame = _zoomProcessor.ProcessFrame(decodedFrame);
                if (zoomedFrame != null)
                {
                    frame = *zoomedFrame;
                    return true;
                }
            }

            frame = *decodedFrame;
            return true;
        }
    }
    
    /// <summary>
    /// 특정 시간으로 시크
    /// </summary>
    public bool SeekToTime(double seconds)
    {
        lock (_decoderLock)
        {
            if (_formatContext == null || _codecContext == null)
                return false;

            // [추가됨] 요청한 시간이 전체 길이보다 크거나 같으면 시도하지 않음
            // (음수 시간 요청도 방지)
            if (seconds < 0 || seconds >= Duration)
            {
                _logger?.LogWarning("SeekToTime skipped: Request {Seconds}s is out of bounds (Duration: {Duration}s)", 
                    seconds, Duration);
                return false;
            }

            ffmpeg.av_frame_unref(_frame);
            ffmpeg.avcodec_flush_buffers(_codecContext);

            var timestamp = _formatContext->start_time + (long)(seconds * ffmpeg.AV_TIME_BASE);
            var result = ffmpeg.av_seek_frame(_formatContext, -1, timestamp, ffmpeg.AVSEEK_FLAG_BACKWARD);

            if (result < 0)
            {
                _logger?.LogError("Seek failed to time: {Seconds}, error: {Error}", seconds, result);
                return false;
            }

            return true;
        }
    }

    /// <summary>
    /// 특정 프레임으로 시크
    /// </summary>
    public bool SeekToFrame(long frameNumber)
    {
        lock (_decoderLock)
        {
            if (_formatContext == null || _codecContext == null)
                return false;

            // [추가됨] 요청한 프레임이 전체 프레임 수보다 크거나 같으면 시도하지 않음
            if (frameNumber < 0 || frameNumber >= TotalFrames)
            {
                _logger?.LogWarning("SeekToFrame skipped: Request {Frame} is out of bounds (TotalFrames: {TotalFrames})", 
                    frameNumber, TotalFrames);
                return false;
            }

            ffmpeg.av_frame_unref(_frame);
            ffmpeg.avcodec_flush_buffers(_codecContext);

            var stream = _formatContext->streams[_streamIndex];
            long targetTimestamp;

            // 59.94fps 특별 처리 (기존 로직 유지)
            if (Math.Abs(FrameRate - 59.94) < 0.1)
            {
                var timeInSeconds = frameNumber / 59.94;
                targetTimestamp = (long)(timeInSeconds * stream->time_base.den / stream->time_base.num);
            }
            else
            {
                // [수정 권장] 기존 로직이 복잡하여 FFmpeg 공식 리스케일링 함수 사용 권장
                // targetTimestamp = ffmpeg.av_rescale_q(frameNumber, 
                //     ffmpeg.av_make_q(stream->avg_frame_rate.den, stream->avg_frame_rate.num), 
                //     stream->time_base);
                
                // 기존 로직 유지
                 targetTimestamp = ffmpeg.av_rescale(
                    frameNumber, 
                    stream->time_base.den, 
                    stream->time_base.num * stream->codecpar->framerate.num);
            }

            int seekFlags = ffmpeg.AVSEEK_FLAG_FRAME;
            if (Math.Abs(FrameRate - 59.94) < 0.1)
            {
                seekFlags |= ffmpeg.AVSEEK_FLAG_ANY;
            }

            var result = ffmpeg.av_seek_frame(_formatContext, _streamIndex, targetTimestamp, seekFlags);

            if (result < 0)
            {
                // 실패 시 로그에 타임스탬프 정보 추가 (디버깅용)
                _logger?.LogError("Seek failed to frame: {Frame}/{TotalFrame} (TS: {Timestamp}), error: {Error}", 
                    frameNumber, TotalFrames, targetTimestamp, result);
                return false;
            }

            return true;
        }
    }
    
    /// <summary>
    /// 줌 영역 설정
    /// </summary>
    public void SetZoomRegion(int zoomFactor, int cropX, int cropY)
    {
        lock (_decoderLock)
        {
            if (_zoomFactor != zoomFactor || _cropX != cropX || _cropY != cropY)
            {
                _zoomFactor = zoomFactor;
                _cropX = cropX;
                _cropY = cropY;
                _zoomProcessor?.SetZoomRegion(zoomFactor, cropX, cropY);
            }
        }
    }

    /// <summary>
    /// 시간을 프레임 번호로 변환
    /// </summary>
    public long TimeToFrame(double seconds)
    {
        return (long)Math.Round(seconds * FrameRate);
    }

    /// <summary>
    /// 프레임 번호를 시간으로 변환
    /// </summary>
    public double FrameToTime(long frameNumber)
    {
        return FrameRate > 0 ? frameNumber / FrameRate : 0;
    }

    private void SetupHardwareDecoder()
    {
        // Linux에서는 VAAPI 사용
        AVHWDeviceType hwType = AVHWDeviceType.AV_HWDEVICE_TYPE_VAAPI;
        AVBufferRef* hwDeviceCtx = null;

        var result = ffmpeg.av_hwdevice_ctx_create(&hwDeviceCtx, hwType, null, null, 0);
        if (result < 0)
        {
            _logger?.LogWarning("Failed to create hardware device context, falling back to software decoding");
            return;
        }

        _codecContext->hw_device_ctx = ffmpeg.av_buffer_ref(hwDeviceCtx);
        _hwDeviceCtx = hwDeviceCtx;

        _logger?.LogInformation("Hardware decoder enabled: VAAPI");
    }

    public void Dispose()
    {
        lock (_decoderLock)
        {
            if (_disposed)
                return;

            _zoomProcessor?.Cleanup();

            if (_frame != null)
            {
                ffmpeg.av_frame_unref(_frame);
                var frame = _frame;
                ffmpeg.av_frame_free(&frame);
            }

            if (_swFrame != null)
            {
                ffmpeg.av_frame_unref(_swFrame);
                var swFrame = _swFrame;
                ffmpeg.av_frame_free(&swFrame);
            }

            if (_packet != null)
            {
                ffmpeg.av_packet_unref(_packet);
                var packet = _packet;
                ffmpeg.av_packet_free(&packet);
            }

            if (_codecContext != null)
            {
                var codecContext = _codecContext;
                ffmpeg.avcodec_free_context(&codecContext);
            }

            if (_formatContext != null)
            {
                var formatContext = _formatContext;
                ffmpeg.avformat_close_input(&formatContext);
            }

            if (_hwDeviceCtx != null)
            {
                var hwDeviceCtx = _hwDeviceCtx;
                ffmpeg.av_buffer_unref(&hwDeviceCtx);
            }

            _disposed = true;
        }
        GC.SuppressFinalize(this);
    }
}