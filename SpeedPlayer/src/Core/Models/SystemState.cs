using SpeedPlayer.Core.Events;
using SpeedPlayer.Shared.Models;

namespace SpeedPlayer.Core.Models;

/// <summary>
/// 전체 시스템 상태 정보
/// </summary>
public class SystemState
{
    public SystemMode CurrentMode { get; set; }
    public DateTime LastModeChangeAt { get; set; }
    public Dictionary<int, ChannelStatus> Channels { get; set; } = new();
    public bool IsRecording { get; set; }
    public DateTime Timestamp { get; set; }

    public bool IsPlaying { get; set; }
    public bool IsPaused { get; set; }
    public long CurrentTime { get; set; }
    public long TotalTime { get; set; }
    public int SelectedRound { get; set; }
    public int SelectedLap { get; set; }
    public int SelectedCorner { get; set; }
    public int SelectedPlayer { get; set; }

    public SystemState()
    {
        Timestamp = DateTime.UtcNow;
    }

    // 저장된 변수가 아니라, 호출될 때마다 원본 데이터를 기반으로 '새로' 만듭니다.
    public AppStateSnapshot ToSnapshot()
    {
        return new AppStateSnapshot
        {
            // 단순 매핑
            SelectedRound = this.SelectedRound,
            SelectedLap = this.SelectedLap,
            SelectedCorner = this.SelectedCorner,
            SelectedPlayer = this.SelectedPlayer,
            IsRecording = this.IsRecording,
            IsPlaying = this.IsPlaying,
            IsPaused = this.IsPaused,
            CurrentTime = this.CurrentTime,
            TotalTime = this.TotalTime,
            // ★ 복잡한 로직 처리 (Dictionary -> Int Bitmask)
            // Channels 딕셔너리를 뒤져서 비트마스크를 즉석에서 계산합니다.
            SelectedCamera = CalculateCameraBitmask()
        };
    }

    private int CalculateCameraBitmask()
    {
        int mask = 0;
        foreach (var kvp in Channels)
        {
            // 채널이 선택되어 있다면 해당 비트를 켬
            if (kvp.Value.IsSelected)
            {
                // 예: 채널 1 -> 0번 비트 (1 << 0)
                int shift = kvp.Key - 1;
                if (shift >= 0) mask |= (1 << shift);
            }
        }
        return mask;
    }
}