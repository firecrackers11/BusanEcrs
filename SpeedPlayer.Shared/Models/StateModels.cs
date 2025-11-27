using System.Runtime.Serialization;

namespace SpeedPlayer.Shared.Models;

/// <summary>
/// Host -> GUI 상태 업데이트
/// </summary>
[DataContract]
public record StateUpdate
{
    [DataMember(Order = 1)]
    public string StateType { get; init; } = "";

    [DataMember(Order = 2)]
    public LedState? LedState { get; init; }

    [DataMember(Order = 3)]
    public PlaybackState? PlaybackState { get; init; }

    [DataMember(Order = 4)]
    public TimeCodeState? TimeCodeState { get; init; }
}

/// <summary>
/// LED 상태 (버튼 선택)
/// </summary>
[DataContract]
public record LedState
{
    [DataMember(Order = 1)]
    public int SelectedRound { get; init; }

    [DataMember(Order = 2)]
    public int SelectedLap { get; init; }

    [DataMember(Order = 3)]
    public int SelectedCorner { get; init; }

    [DataMember(Order = 4)]
    public int SelectedCamera { get; init; }

    [DataMember(Order = 5)]
    public int SelectedPlayer { get; init; }

    [DataMember(Order = 6)]
    public bool IsRecording { get; init; }

    [DataMember(Order = 7)]
    public bool IsPlaying { get; init; }

    [DataMember(Order = 8)]
    public bool IsPaused { get; init; }
}

/// <summary>
/// 재생 상태
/// </summary>
[DataContract]
public record PlaybackState
{
    [DataMember(Order = 1)]
    public bool IsPlaying { get; init; }

    [DataMember(Order = 2)]
    public bool IsRecording { get; init; }

    [DataMember(Order = 3)]
    public bool IsPaused { get; init; }

    [DataMember(Order = 4)]
    public double Speed { get; init; }
}

/// <summary>
/// 타임코드 상태
/// </summary>
[DataContract]
public record TimeCodeState
{
    [DataMember(Order = 1)]
    public long ElapsedTicks { get; init; }

    [DataMember(Order = 2)]
    public long DurationTicks { get; init; }

    [DataMember(Order = 3)]
    public string FormattedTime { get; init; } = "00:00:00:00";

    [DataMember(Order = 4)]
    public long StartFrame { get; init; }

    [DataMember(Order = 5)]
    public long EndFrame { get; init; }

    [DataMember(Order = 6)]
    public long CurrentFrame { get; init; }
}
