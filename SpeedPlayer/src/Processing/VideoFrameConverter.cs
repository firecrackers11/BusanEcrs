using FFmpeg.AutoGen;
using System.Runtime.InteropServices;

namespace SpeedPlayer.Processing;

/// <summary>
/// 비디오 프레임 포맷 변환기 (예: YUV420P -> BGR24, UYVY422)
/// </summary>
public unsafe class VideoFrameConverter : IDisposable
{
    private readonly int _targetWidth;
    private readonly int _targetHeight;
    private readonly AVPixelFormat _targetPixelFormat;
    private SwsContext* _swsContext;
    private readonly IntPtr _bufferHandle;
    private readonly byte_ptrArray4 _dstData;
    private readonly int_array4 _dstLinesize;
    private bool _disposed;

    /// <summary>
    /// 버퍼 크기
    /// </summary>
    public int BufferSize { get; }

    /// <summary>
    /// 출력 stride
    /// </summary>
    public int OutputStride => _dstLinesize[0];

    public VideoFrameConverter(
        int sourceWidth, 
        int sourceHeight, 
        AVPixelFormat sourcePixelFormat,
        int targetWidth, 
        int targetHeight, 
        AVPixelFormat targetPixelFormat)
    {
        _targetWidth = targetWidth;
        _targetHeight = targetHeight;
        _targetPixelFormat = targetPixelFormat;

        _swsContext = ffmpeg.sws_getContext(
            sourceWidth,
            sourceHeight,
            sourcePixelFormat,
            targetWidth,
            targetHeight,
            targetPixelFormat,
            ffmpeg.SWS_FAST_BILINEAR,
            null,
            null,
            null);

        if (_swsContext == null)
        {
            throw new InvalidOperationException("Could not initialize the conversion context.");
        }

        BufferSize = ffmpeg.av_image_get_buffer_size(targetPixelFormat, targetWidth, targetHeight, 1);
        _bufferHandle = Marshal.AllocHGlobal(BufferSize);
        _dstData = new byte_ptrArray4();
        _dstLinesize = new int_array4();

        ffmpeg.av_image_fill_arrays(
            ref _dstData,
            ref _dstLinesize,
            (byte*)_bufferHandle,
            targetPixelFormat,
            targetWidth,
            targetHeight,
            1);
    }

    /// <summary>
    /// 프레임 변환 (AVFrame 반환)
    /// </summary>
    public AVFrame Convert(AVFrame sourceFrame)
    {
        ffmpeg.sws_scale(
            _swsContext,
            sourceFrame.data,
            sourceFrame.linesize,
            0,
            sourceFrame.height,
            _dstData,
            _dstLinesize);

        var targetData = new byte_ptrArray8();
        targetData.UpdateFrom(_dstData);
        var targetLinesize = new int_array8();
        targetLinesize.UpdateFrom(_dstLinesize);

        return new AVFrame
        {
            data = targetData,
            linesize = targetLinesize,
            width = _targetWidth,
            height = _targetHeight
        };
    }

    /// <summary>
    /// 프레임 변환 후 byte 배열로 반환
    /// </summary>
    public byte[] ConvertToBytes(AVFrame sourceFrame)
    {
        ffmpeg.sws_scale(
            _swsContext,
            sourceFrame.data,
            sourceFrame.linesize,
            0,
            sourceFrame.height,
            _dstData,
            _dstLinesize);

        var dataSize = _dstLinesize[0] * _targetHeight;
        var result = new byte[dataSize];
        Marshal.Copy((IntPtr)_dstData[0], result, 0, dataSize);
        return result;
    }

    /// <summary>
    /// 프레임 변환 후 기존 byte 배열에 복사
    /// </summary>
    public void ConvertToBuffer(AVFrame sourceFrame, byte[] buffer)
    {
        if (sourceFrame.format == (int)AVPixelFormat.AV_PIX_FMT_NV12)
        {
            // NV12 포맷 특별 처리
            ConvertNV12ToTarget(sourceFrame, buffer);
            return;
        }

        ffmpeg.sws_scale(
            _swsContext,
            sourceFrame.data,
            sourceFrame.linesize,
            0,
            sourceFrame.height,
            _dstData,
            _dstLinesize);

        var dataSize = Math.Min(buffer.Length, _dstLinesize[0] * _targetHeight);
        Marshal.Copy((IntPtr)_dstData[0], buffer, 0, dataSize);
    }

    /// <summary>
    /// NV12 포맷을 타겟 포맷으로 변환
    /// </summary>
    private void ConvertNV12ToTarget(AVFrame sourceFrame, byte[] buffer)
    {
        // NV12용 별도 sws 컨텍스트 생성
        var nv12Context = ffmpeg.sws_getContext(
            sourceFrame.width,
            sourceFrame.height,
            AVPixelFormat.AV_PIX_FMT_NV12,
            _targetWidth,
            _targetHeight,
            _targetPixelFormat,
            ffmpeg.SWS_BILINEAR,
            null,
            null,
            null);

        if (nv12Context == null)
            throw new InvalidOperationException("Could not create NV12 conversion context.");

        try
        {
            ffmpeg.sws_scale(
                nv12Context,
                sourceFrame.data,
                sourceFrame.linesize,
                0,
                sourceFrame.height,
                _dstData,
                _dstLinesize);

            var dataSize = Math.Min(buffer.Length, _dstLinesize[0] * _targetHeight);
            Marshal.Copy((IntPtr)_dstData[0], buffer, 0, dataSize);
        }
        finally
        {
            ffmpeg.sws_freeContext(nv12Context);
        }
    }

    /// <summary>
    /// 변환 컨텍스트 재설정 (소스 포맷 변경 시)
    /// </summary>
    public void Reset(int sourceWidth, int sourceHeight, AVPixelFormat sourcePixelFormat)
    {
        if (_swsContext != null)
        {
            ffmpeg.sws_freeContext(_swsContext);
        }

        _swsContext = ffmpeg.sws_getContext(
            sourceWidth,
            sourceHeight,
            sourcePixelFormat,
            _targetWidth,
            _targetHeight,
            _targetPixelFormat,
            ffmpeg.SWS_FAST_BILINEAR,
            null,
            null,
            null);

        if (_swsContext == null)
        {
            throw new InvalidOperationException("Could not reinitialize the conversion context.");
        }
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        if (_swsContext != null)
        {
            ffmpeg.sws_freeContext(_swsContext);
            _swsContext = null;
        }

        if (_bufferHandle != IntPtr.Zero)
        {
            Marshal.FreeHGlobal(_bufferHandle);
        }

        _disposed = true;
        GC.SuppressFinalize(this);
    }
}

/// <summary>
/// 일반적인 픽셀 포맷 변환을 위한 팩토리 클래스
/// </summary>
public static class FrameConverterFactory
{
    /// <summary>
    /// YUV420P -> BGR24 변환기 생성 (화면 표시용)
    /// </summary>
    public static VideoFrameConverter CreateBgr24Converter(int width, int height, AVPixelFormat sourceFormat = AVPixelFormat.AV_PIX_FMT_YUV420P)
    {
        return new VideoFrameConverter(
            width, height, sourceFormat,
            width, height, AVPixelFormat.AV_PIX_FMT_BGR24);
    }

    /// <summary>
    /// YUV420P -> UYVY422 변환기 생성 (Decklink SDI 출력용)
    /// </summary>
    public static VideoFrameConverter CreateUyvy422Converter(int width, int height, AVPixelFormat sourceFormat = AVPixelFormat.AV_PIX_FMT_YUV420P)
    {
        return new VideoFrameConverter(
            width, height, sourceFormat,
            width, height, AVPixelFormat.AV_PIX_FMT_UYVY422);
    }

    /// <summary>
    /// 스케일링 변환기 생성
    /// </summary>
    public static VideoFrameConverter CreateScaler(
        int sourceWidth, int sourceHeight, AVPixelFormat sourceFormat,
        int targetWidth, int targetHeight, AVPixelFormat targetFormat)
    {
        return new VideoFrameConverter(
            sourceWidth, sourceHeight, sourceFormat,
            targetWidth, targetHeight, targetFormat);
    }
}
