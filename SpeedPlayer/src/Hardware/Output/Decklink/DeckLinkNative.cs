using System.Runtime.InteropServices;

namespace SpeedPlayer.Hardware.Output.Decklink;

/// <summary>
/// DeckLink SDK 15.2 C Wrapper P/Invoke bindings
/// </summary>
public static class DeckLinkNative
{
    private const string LibraryName = "decklink_wrapper";

    #region Opaque Handles

    public struct DeckLinkDeviceHandle
    {
        public IntPtr Handle;
    }

    public struct DeckLinkOutputHandle
    {
        public IntPtr Handle;
    }

    public struct DeckLinkFrameHandle
    {
        public IntPtr Handle;
    }

    public struct DeckLinkIteratorHandle
    {
        public IntPtr Handle;
    }

    #endregion

    #region Enums

    public enum DisplayModeEnum
    {
        Mode1080p50 = 0x48703530,
        Mode1080p5994 = 0x48703539,
        Mode1080i5994 = 0x48693539,
        Mode1080p60 = 2,
        Mode1080p25 = 3,
        Mode1080p2997 = 4,
        Mode1080p30 = 5
    }

    public enum PixelFormatEnum
    {
        Format8BitYUV = 0,
        Format10BitYUV = 1,
        Format8BitARGB = 2,
        Format8BitBGRA = 3
    }

    public enum DeckLinkResult
    {
        Ok = 0,
        ErrorGeneral = -1,
        ErrorNoDevice = -2,
        ErrorNoOutput = -3,
        ErrorNoMode = -4,
        ErrorInitFailed = -5,
        ErrorStartFailed = -6,
        ErrorStopFailed = -7,
        ErrorFrameFailed = -8,
        ErrorInvalidParam = -9
    }

    #endregion

    #region Structs

    [StructLayout(LayoutKind.Sequential)]
    public struct DisplayModeInfo
    {
        public int Width;
        public int Height;
        public int RowBytes;
        public long FrameDuration;
        public long TimeScale;
    }

    #endregion

    #region Callbacks

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    public delegate void FrameCompletedCallback(DeckLinkFrameHandle completedFrame, IntPtr userData);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    public delegate void PlaybackStoppedCallback(IntPtr userData);

    #endregion

    #region Device Enumeration

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern DeckLinkIteratorHandle DeckLink_CreateIterator();

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern DeckLinkDeviceHandle DeckLink_GetNextDevice(DeckLinkIteratorHandle iterator);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern int DeckLink_GetDeviceDisplayName(
        DeckLinkDeviceHandle device,
        [MarshalAs(UnmanagedType.LPStr)] System.Text.StringBuilder nameBuffer,
        int bufferSize);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern void DeckLink_ReleaseIterator(DeckLinkIteratorHandle iterator);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern void DeckLink_ReleaseDevice(DeckLinkDeviceHandle device);

    #endregion

    #region Output Interface

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern DeckLinkOutputHandle DeckLink_GetOutputInterface(DeckLinkDeviceHandle device);
    
    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern DeckLinkResult DeckLink_InitializeOutput(
        DeckLinkOutputHandle output,
        [MarshalAs(UnmanagedType.U4)] DisplayModeEnum displayMode, // 4바이트 Unsigned로 강제
        [MarshalAs(UnmanagedType.U4)] PixelFormatEnum pixelFormat,
        out DisplayModeInfo outModeInfo);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern DeckLinkResult DeckLink_SetFrameCompletionCallback(
        DeckLinkOutputHandle output,
        FrameCompletedCallback callback,
        PlaybackStoppedCallback stoppedCallback,
        IntPtr userData);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern DeckLinkResult DeckLink_EnableVideoOutput(DeckLinkOutputHandle output,
        [MarshalAs(UnmanagedType.U4)] DeckLinkNative.DisplayModeEnum mode);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern DeckLinkResult DeckLink_DisableVideoOutput(DeckLinkOutputHandle output);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern void DeckLink_ReleaseOutput(DeckLinkOutputHandle output);

    #endregion

    #region Playback Control

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern DeckLinkResult DeckLink_StartScheduledPlayback(
        DeckLinkOutputHandle output,
        long startTime,
        long timeScale,
        double playbackSpeed);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern DeckLinkResult DeckLink_StopScheduledPlayback(
        DeckLinkOutputHandle output,
        long stopTime,
        long timeScale);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern DeckLinkResult DeckLink_GetScheduledStreamTime(
        DeckLinkOutputHandle output,
        long timeScale,
        out long outStreamTime,
        out double outPlaybackSpeed);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern DeckLinkResult DeckLink_GetBufferedVideoFrameCount(
        DeckLinkOutputHandle output,
        out uint outBufferedFrameCount);

    #endregion

    #region Frame Management

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern DeckLinkFrameHandle DeckLink_CreateVideoFrame(
        DeckLinkOutputHandle output,
        int width,
        int height,
        int rowBytes,
        PixelFormatEnum pixelFormat);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern DeckLinkResult DeckLink_LockFrameBuffer(
        DeckLinkFrameHandle frame,
        out IntPtr outBuffer,
        out int outBufferSize);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern DeckLinkResult DeckLink_UnlockFrameBuffer(DeckLinkFrameHandle frame);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern DeckLinkResult DeckLink_ScheduleVideoFrame(
        DeckLinkOutputHandle output,
        DeckLinkFrameHandle frame,
        long displayTime,
        long frameDuration,
        long timeScale);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern void DeckLink_ReleaseFrame(DeckLinkFrameHandle frame);

    #endregion

    #region Utility Functions

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern IntPtr DeckLink_GetLastError();

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern void DeckLink_GetSDKVersion(out int major, out int minor);

    public static string GetLastErrorMessage()
    {
        var errorPtr = DeckLink_GetLastError();
        return errorPtr != IntPtr.Zero ? Marshal.PtrToStringAnsi(errorPtr) ?? "Unknown error" : "No error";
    }

    #endregion
}