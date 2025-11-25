using System.Runtime.InteropServices;

namespace SpeedPlayer.Hardware.VideoSources.Ndi;

/// <summary>
/// NDI P/Invoke declarations
/// </summary>
public static class NdiNative
{
    private const string LIB = "ndi";

    [DllImport(LIB, EntryPoint = "NDIlib_initialize")]
    [return: MarshalAs(UnmanagedType.U1)]
    public static extern bool Initialize();

    [DllImport(LIB, EntryPoint = "NDIlib_destroy")]
    public static extern void Destroy();

    // Find
    [StructLayout(LayoutKind.Sequential)]
    public struct FindCreate
    {
        [MarshalAs(UnmanagedType.U1)]
        public bool ShowLocalSources;
        public string? Groups;
        public string? ExtraIps;
    }

    [DllImport(LIB, EntryPoint = "NDIlib_find_create_v2")]
    public static extern IntPtr FindCreateV2(ref FindCreate settings);

    [DllImport(LIB, EntryPoint = "NDIlib_find_destroy")]
    public static extern void FindDestroy(IntPtr instance);

    [DllImport(LIB, EntryPoint = "NDIlib_find_wait_for_sources")]
    [return: MarshalAs(UnmanagedType.U1)]
    public static extern bool FindWaitForSources(IntPtr instance, uint timeoutMs);

    [DllImport(LIB, EntryPoint = "NDIlib_find_get_current_sources")]
    public static extern IntPtr FindGetCurrentSources(IntPtr instance, ref uint count);

    // Source
    [StructLayout(LayoutKind.Sequential)]
    public struct Source
    {
        public IntPtr NamePtr;
        public IntPtr IpPtr;

        public string Name => Marshal.PtrToStringAnsi(NamePtr) ?? "";
        public string Ip => Marshal.PtrToStringAnsi(IpPtr) ?? "";
    }

    // Receiver
    [StructLayout(LayoutKind.Sequential)]
    public struct RecvCreateV3Struct
    {
        public Source Source;
        public int ColorFormat;
        public int Bandwidth;
        [MarshalAs(UnmanagedType.U1)]
        public bool AllowVideoFields;
        public string? Name;
    }

    [DllImport(LIB, EntryPoint = "NDIlib_recv_create_v3")]
    public static extern IntPtr RecvCreateV3(ref RecvCreateV3Struct settings);

    [DllImport(LIB, EntryPoint = "NDIlib_recv_destroy")]
    public static extern void RecvDestroy(IntPtr instance);

    [DllImport(LIB, EntryPoint = "NDIlib_recv_connect")]
    public static extern void RecvConnect(IntPtr instance, ref Source source);

    // Video Frame
    [StructLayout(LayoutKind.Sequential)]
    public struct VideoFrameV2
    {
        public int Width;
        public int Height;
        public int FourCC;
        public int FrameRateN;
        public int FrameRateD;
        public float AspectRatio;
        public int FrameFormatType;
        public long Timecode;
        public IntPtr Data;
        public int LineStride;
        public IntPtr Metadata;
        public long Timestamp;
    }

    // Audio Frame
    [StructLayout(LayoutKind.Sequential)]
    public struct AudioFrameV2
    {
        public int SampleRate;
        public int NumChannels;
        public int NumSamples;
        public long Timecode;
        public IntPtr Data;
        public int ChannelStride;
        public IntPtr Metadata;
        public long Timestamp;
    }

    public enum FrameType
    {
        None = 0,
        Video = 1,
        Audio = 2,
        Metadata = 3,
        Error = 4
    }

    [DllImport(LIB, EntryPoint = "NDIlib_recv_capture_v2")]
    public static extern FrameType RecvCaptureV2(
        IntPtr instance,
        ref VideoFrameV2 videoFrame,
        ref AudioFrameV2 audioFrame,
        IntPtr metadataFrame,
        uint timeoutMs);

    [DllImport(LIB, EntryPoint = "NDIlib_recv_free_video_v2")]
    public static extern void RecvFreeVideoV2(IntPtr instance, ref VideoFrameV2 frame);

    [DllImport(LIB, EntryPoint = "NDIlib_recv_free_audio_v2")]
    public static extern void RecvFreeAudioV2(IntPtr instance, ref AudioFrameV2 frame);

    // Color formats
    public const int ColorFormat_BGRX_BGRA = 0;
    public const int ColorFormat_UYVY_BGRA = 1;
    public const int ColorFormat_RGBX_RGBA = 2;
    public const int ColorFormat_UYVY_RGBA = 3;
    public const int ColorFormat_Fastest = 100;
    public const int ColorFormat_Best = 101;

    // Bandwidth
    public const int Bandwidth_Highest = 100;
    public const int Bandwidth_Lowest = 0;
    public const int Bandwidth_AudioOnly = 10;
}
