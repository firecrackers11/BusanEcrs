using FFmpeg.AutoGen;
using System.Runtime.InteropServices;
using System.Text;

namespace SpeedPlayer.Processing;

/// <summary>
/// FFmpeg 필터를 사용한 줌(확대) 및 크롭 프로세서
/// </summary>
public unsafe class ZoomFrameProcessor : IDisposable
{
    private AVFilterGraph* _filterGraph;
    private AVFilterContext* _bufferSrcContext;
    private AVFilterContext* _bufferSinkContext;
    private AVFrame* _outputFrame;

    private readonly int _width;
    private readonly int _height;
    private readonly AVPixelFormat _pixelFormat;
    
    private int _zoomFactor = 1;
    private int _cropX;
    private int _cropY;
    private bool _initialized;
    private bool _disposed;

    public int ZoomFactor => _zoomFactor;
    public int CropX => _cropX;
    public int CropY => _cropY;

    public ZoomFrameProcessor(int width, int height, AVPixelFormat pixelFormat)
    {
        _width = width;
        _height = height;
        _pixelFormat = pixelFormat;
        _outputFrame = ffmpeg.av_frame_alloc();
    }

    /// <summary>
    /// 줌 영역 설정
    /// </summary>
    /// <param name="zoomFactor">확대 비율 (1~8)</param>
    /// <param name="cropX">크롭 X 시작 위치</param>
    /// <param name="cropY">크롭 Y 시작 위치</param>
    public bool SetZoomRegion(int zoomFactor, int cropX, int cropY)
    {
        _zoomFactor = Math.Clamp(zoomFactor, 1, 8);
        _cropX = Math.Max(0, cropX);
        _cropY = Math.Max(0, cropY);

        return ReconfigureFilterGraph();
    }

    /// <summary>
    /// 필터 그래프 초기화
    /// </summary>
    public bool Initialize()
    {
        return ReconfigureFilterGraph();
    }

    /// <summary>
    /// 프레임 처리 (줌/크롭 적용)
    /// </summary>
    public AVFrame* ProcessFrame(AVFrame* sourceFrame)
    {
        if (!_initialized || sourceFrame == null || _filterGraph == null ||
            _bufferSrcContext == null || _bufferSinkContext == null)
            return null;

        // 줌 배율이 1이면 원본 그대로 반환
        if (_zoomFactor == 1)
            return sourceFrame;

        ffmpeg.av_frame_unref(_outputFrame);

        var ret = ffmpeg.av_buffersrc_add_frame_flags(_bufferSrcContext, sourceFrame, 0);
        if (ret < 0)
            return null;

        ret = ffmpeg.av_buffersink_get_frame(_bufferSinkContext, _outputFrame);
        if (ret < 0)
            return null;

        return _outputFrame;
    }

    /// <summary>
    /// 필터 그래프 재구성
    /// </summary>
    private bool ReconfigureFilterGraph()
    {
        // 기존 필터 그래프 해제
        if (_initialized && _filterGraph != null)
        {
            var filterGraph = _filterGraph;
            ffmpeg.avfilter_graph_free(&filterGraph);
            _filterGraph = null;
        }

        _filterGraph = ffmpeg.avfilter_graph_alloc();
        if (_filterGraph == null)
            return false;

        var bufferSrc = ffmpeg.avfilter_get_by_name("buffer");
        var bufferSink = ffmpeg.avfilter_get_by_name("buffersink");

        if (bufferSrc == null || bufferSink == null)
            return false;

        AVFilterInOut* inputs = ffmpeg.avfilter_inout_alloc();
        AVFilterInOut* outputs = ffmpeg.avfilter_inout_alloc();

        if (inputs == null || outputs == null)
        {
            if (inputs != null) ffmpeg.avfilter_inout_free(&inputs);
            if (outputs != null) ffmpeg.avfilter_inout_free(&outputs);
            return false;
        }

        try
        {
            // 소스 필터 설정
            var srcArgs = $"video_size={_width}x{_height}:pix_fmt={(int)_pixelFormat}:time_base=1/1:pixel_aspect=1/1";

            AVFilterContext* bufferSrcCtx = null;
            var ret = ffmpeg.avfilter_graph_create_filter(
                &bufferSrcCtx, bufferSrc, "in", srcArgs, null, _filterGraph);
            _bufferSrcContext = bufferSrcCtx;

            if (ret < 0)
                return false;

            // 싱크 필터 설정
            AVFilterContext* bufferSinkCtx = null;
            ret = ffmpeg.avfilter_graph_create_filter(
                &bufferSinkCtx, bufferSink, "out", null, null, _filterGraph);
            _bufferSinkContext = bufferSinkCtx;

            if (ret < 0)
                return false;

            // 출력 연결 설정
            outputs->name = ffmpeg.av_strdup("in");
            outputs->filter_ctx = _bufferSrcContext;
            outputs->pad_idx = 0;
            outputs->next = null;

            // 입력 연결 설정
            inputs->name = ffmpeg.av_strdup("out");
            inputs->filter_ctx = _bufferSinkContext;
            inputs->pad_idx = 0;
            inputs->next = null;

            // 크롭 및 스케일 필터 문자열 생성
            var filterDesc = BuildFilterDescription();

            ret = ffmpeg.avfilter_graph_parse_ptr(_filterGraph, filterDesc, &inputs, &outputs, null);
            if (ret < 0)
                return false;

            ret = ffmpeg.avfilter_graph_config(_filterGraph, null);
            if (ret < 0)
                return false;

            _initialized = true;
            return true;
        }
        finally
        {
            ffmpeg.avfilter_inout_free(&inputs);
            ffmpeg.avfilter_inout_free(&outputs);
        }
    }

    /// <summary>
    /// 필터 설명 문자열 생성
    /// </summary>
    private string BuildFilterDescription()
    {
        if (_zoomFactor <= 1)
        {
            // 줌 없음 - null 필터
            return "null";
        }

        // 크롭 크기 계산
        int cropWidth = _width / _zoomFactor;
        int cropHeight = _height / _zoomFactor;

        // 크롭 위치가 범위를 벗어나지 않도록 조정
        int adjustedCropX = Math.Min(Math.Max(_cropX, 0), _width - cropWidth);
        int adjustedCropY = Math.Min(Math.Max(_cropY, 0), _height - cropHeight);

        // 필터 문자열: crop -> scale
        // 스케일링 알고리즘 옵션:
        // - fast_bilinear: 가장 빠름, 품질 낮음
        // - bilinear: 빠름, 보통 품질
        // - bicubic: 보통 속도, 좋은 품질 (기본 사용)
        // - lanczos: 느림, 최고 품질
        return $"crop={cropWidth}:{cropHeight}:{adjustedCropX}:{adjustedCropY},scale={_width}:{_height}:flags=bicubic";
    }

    /// <summary>
    /// 줌 영역 중앙 정렬
    /// </summary>
    public void CenterZoomRegion()
    {
        if (_zoomFactor <= 1)
        {
            _cropX = 0;
            _cropY = 0;
            return;
        }

        int cropWidth = _width / _zoomFactor;
        int cropHeight = _height / _zoomFactor;

        _cropX = (_width - cropWidth) / 2;
        _cropY = (_height - cropHeight) / 2;

        ReconfigureFilterGraph();
    }

    /// <summary>
    /// 줌 영역 이동
    /// </summary>
    public void MoveZoomRegion(int deltaX, int deltaY)
    {
        if (_zoomFactor <= 1)
            return;

        int cropWidth = _width / _zoomFactor;
        int cropHeight = _height / _zoomFactor;

        _cropX = Math.Clamp(_cropX + deltaX, 0, _width - cropWidth);
        _cropY = Math.Clamp(_cropY + deltaY, 0, _height - cropHeight);

        ReconfigureFilterGraph();
    }

    /// <summary>
    /// 리소스 정리
    /// </summary>
    public void Cleanup()
    {
        Dispose();
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        if (_filterGraph != null)
        {
            var filterGraph = _filterGraph;
            ffmpeg.avfilter_graph_free(&filterGraph);
            _filterGraph = null;
        }

        if (_outputFrame != null)
        {
            var frame = _outputFrame;
            ffmpeg.av_frame_free(&frame);
            _outputFrame = null;
        }

        _initialized = false;
        _disposed = true;
        GC.SuppressFinalize(this);
    }
}
