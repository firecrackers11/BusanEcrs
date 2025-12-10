using SpeedPlayer.Core.Events;
using SpeedPlayer.Shared.Models;

namespace SpeedPlayer.Core.Models;

/// <summary>
/// 전체 시스템 상태 정보
/// </summary>
public class SystemState
{
    private bool _isFirstCorner = true;
    private int _prevCorner;
    private bool _gameEnd = false;

    public SystemMode CurrentMode { get; set; }
    public DateTime LastModeChangeAt { get; set; }
    public Dictionary<int, ChannelStatus> Channels { get; set; } = new();
    public bool IsRecording { get; set; }
    public DateTime Timestamp { get; set; }
    public DateTime RecordingStartTime { get; set; }

    public bool IsPlaying { get; set; }
    public bool IsPaused { get; set; }
    public long ElapsedTime { get; set; }
    public long TotalTime { get; set; }
    public int SelectedRound { get; set; } = 1; // 1번부터 index
    public int SelectedLap { get; set; } = 1; // 1번부터 index
    public int SelectedCorner { get; set; } = 0; // 0번부터 index
    public int SelectedPlayer { get; set; }
    public string CornerDataInRacing { get; set; } = "";
    
    public int LapInRacing { get; private set; }
    public int CornerInRacing { get; private set; }
    
    public Dictionary<int, int> RecordingIndexPerRound { get; set; } = new();
    public List<(int lap, int corner, long time)> CornerData = new();

    public SystemState()
    {
        Timestamp = DateTime.UtcNow;
    }

    // 저장된 변수가 아니라, 호출될 때마다 원본 데이터를 기반으로 '새로' 만듭니다.
    public AppStateSnapshot ToSnapshot()
    {
        var cornerData = "";
        if (IsRecording)
        {
            cornerData = this.CornerDataInRacing;
        }
        else
        {
            var list = CornerData.Select(x => 
                $"{x.lap:D2}-{x.corner:D2} {TimeSpan.FromMilliseconds(x.time).ToString(@"mm\:ss\.ff")}"
            ).ToList();
            cornerData = string.Join("\n", list);
        }
        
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
            ElapsedTime = this.ElapsedTime,
            TotalTime = this.TotalTime,
            // ★ 복잡한 로직 처리 (Dictionary -> Int Bitmask)
            // Channels 딕셔너리를 뒤져서 비트마스크를 즉석에서 계산합니다.
            SelectedCamera = CalculateCameraBitmask(),
            CornerData = cornerData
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
                int shift = kvp.Key;
                if (shift >= 0) mask |= (1 << shift);
            }
        }

        return mask;
    }

    private void ResetRaceState()
    {
        _isFirstCorner = true;
        _gameEnd = false;
        _prevCorner = -1;
        CornerInRacing = 0;
        LapInRacing = 0;
        CornerDataInRacing = "";
    }
    
    public void InitCornerData()
    {
        ResetRaceState();
    }

    public bool UpdateCornerAndLap(int corner)
    {
        if (_isFirstCorner)
        {
            if (corner == (int)Corner.C1)
            {
                _isFirstCorner = false;
                CornerInRacing = corner;
                return true;
            }
            else
                return false;
        }
        else if (_gameEnd == false)
        {
            UpdateLap(corner);
            if (_gameEnd) return false;
            CornerInRacing = corner;
            return true;
        }
        else
            return false;
    }
    
    private void UpdateLap(int corner)
    {
        if (!_isFirstCorner && _prevCorner == (int)Corner.Home && corner == (int)Corner.C1)
        {
            var lap = LapInRacing;
            lap++;
            if (lap >= 5)
            {
                _gameEnd = true;
                _prevCorner = corner;
                return;
            }
            else
            {
                LapInRacing = lap;
            }
        }

        _prevCorner = corner;
    }
}