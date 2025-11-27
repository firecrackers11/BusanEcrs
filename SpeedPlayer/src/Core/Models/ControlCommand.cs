namespace SpeedPlayer.Core.Models;

public enum ControlCommandId
{
    // --- Playback Controls ---
    Play,
    Stop,
    Pause,
    Record,
    RecordStop,

    FastForward,
    Rewind,

    // 세부 속도 제어
    StepForward,       // Slow Forward
    StepBackward,      // Slow Backward
    MiddleForward,
    MiddleBackward,

    // --- Navigation & Selection ---
    Jog,            // Value: +1 or -1
    SelectRound,    // Value: 1 ~ 20
    SelectLap,      // Value: 1 ~ 6
    SelectCorner,   // Value: Corner Index (Home=0)
    SelectCamera,   // Value: Camera Index (All, Fix 등 별도 처리 필요 시 분리)
    CameraFix,      // 고정 카메라 모드
    AllCamera,      // 전체 카메라 모드

    // --- Editor / Markers ---
    MarkIn,
    MarkOut,
    MarkClear,

    // --- Player Marking ---
    SelectPlayer,   // Value: Player Index
    CallPlayerCheck,

    // Only from GUI
    Seek,
    SelectDate,
    Zoom
}

/// <param name="Channel">-1 means "current selected channel"</param>
/// <param name="Value">Used for Jog/Seek/SelectChannel..</param>
public readonly record struct ControlCommand(
    ControlCommandId Id,
    long IntValue = 0,
    double DoubleValue = 0.0,
    string StringValue = "",
    string SenderId = ""
);
