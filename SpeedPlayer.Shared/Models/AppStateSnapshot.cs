using ProtoBuf;

namespace SpeedPlayer.Shared.Models;

/// <summary>
/// Core -> GUI 로 전송되는 상태 스냅샷
/// (GUI는 이 정보를 받아서 화면을 갱신합니다)
/// </summary>
[ProtoContract]
public class AppStateSnapshot
{
    // --- 1. 재생 관련 상태 ---
    [ProtoMember(1)]
    public bool IsPlaying { get; set; }

    [ProtoMember(2)]
    public bool IsRecording { get; set; }

    [ProtoMember(3)]
    public bool IsPaused { get; set; }

    [ProtoMember(4)]
    public long ElapsedTime { get; set; }

    [ProtoMember(5)]
    public long TotalTime { get; set; }

    // --- 2. 선택(Selection) 상태 (LED 점등용) ---
    // 0이면 선택 안됨, 1~N이면 해당 번호 선택됨

    [ProtoMember(6)]
    public int SelectedRound { get; set; }

    [ProtoMember(7)]
    public int SelectedLap { get; set; }

    [ProtoMember(8)]
    public int SelectedCorner { get; set; }

    [ProtoMember(9)]
    public int SelectedCamera { get; set; }

    [ProtoMember(10)]
    public int SelectedPlayer { get; set; }

    // --- 3. 기타 상태 ---
    [ProtoMember(11)]
    public bool IsCameraFixMode { get; set; }

    [ProtoMember(12)]
    public bool IsAllCameraMode { get; set; }

    // 필요하다면 타임코드 문자열도 서버에서 만들어 보낼 수 있음
    [ProtoMember(13)]
    public string TimeDisplay { get; set; } = "00:00:00:00";
    
    [ProtoMember(14)]
    public long RecordingStartTime { get; set; }

    [ProtoMember(15)]
    public string CornerData { get; set; } = "";
    
    [ProtoMember(16)]
    public double Speed { get; set; } = 0.0;
    
    [ProtoMember(17)]
    public int SelectedDate  { get; set; } = 0;
    
    [ProtoMember(18)]
    public long ResetTrigger { get; set; } = 0;
    
    [ProtoMember(19)]
    public long StartGameTrigger { get; set; } = 0;
    
    [ProtoMember(20)]
    public string LapText { get; set; } = "";
    
    [ProtoMember(21)]
    public string Last200MText { get; set; } = "";
    
    [ProtoMember(22)]
    public string RecordingFileName { get; set; } = "";
    
    [ProtoMember(23)]
    public string UpdateCorner { get; set; } = "";

    [ProtoMember(24)]
    public string RoundInfo { get; set; } = "";
}