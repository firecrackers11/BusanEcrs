using System.Runtime.Serialization;

namespace SpeedPlayer.Shared.Models;

/// <summary>
/// 컨트롤 명령 ID (Panel과 GUI 공통)
/// </summary>
[DataContract]
public enum ControlCommandId
{
    // Selection
    [EnumMember] SelectRound = 0,
    [EnumMember] SelectLap = 1,
    [EnumMember] SelectCorner = 2,
    [EnumMember] SelectCamera = 3,
    [EnumMember] AllCamera = 4,
    [EnumMember] CameraFix = 5,
    [EnumMember] SelectPlayer = 6,

    // Playback
    [EnumMember] Play = 10,
    [EnumMember] Stop = 11,
    [EnumMember] Pause = 12,
    [EnumMember] FastForward = 13,
    [EnumMember] Rewind = 14,
    [EnumMember] StepForward = 15,
    [EnumMember] StepBackward = 16,
    [EnumMember] MiddleForward = 17,
    [EnumMember] MiddleBackward = 18,

    // Recording
    [EnumMember] Record = 20,
    [EnumMember] RecordStop = 21,

    // Mark
    [EnumMember] MarkIn = 30,
    [EnumMember] MarkOut = 31,
    [EnumMember] MarkClear = 32,

    // Special
    [EnumMember] CallPlayerCheck = 40,
    [EnumMember] Jog = 41,

    // GUI Only
    [EnumMember] Seek = 50,
    [EnumMember] Zoom = 51,
    [EnumMember] ZoomIn = 52,
    [EnumMember] ZoomOut = 53,

    [EnumMember] SelectDate = 54,
    [EnumMember] PlayerExit = 55,
    [EnumMember] SystemShutdown = 56,
}
