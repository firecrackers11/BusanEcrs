namespace SpeedPlayer.Core.Models;

/// <summary>
/// 마크 포지션 정보 (MarkIn/MarkOut)
/// </summary>
public class MarkPosition
{
    /// <summary>마크 번호 (1~7)</summary>
    public int MarkNumber { get; set; }
    
    /// <summary>MarkIn 프레임 번호</summary>
    public long? MarkInFrame { get; set; }
    
    /// <summary>MarkOut 프레임 번호</summary>
    public long? MarkOutFrame { get; set; }
    
    /// <summary>MarkIn 시간 (초)</summary>
    public double? MarkInTime { get; set; }
    
    /// <summary>MarkOut 시간 (초)</summary>
    public double? MarkOutTime { get; set; }
    
    /// <summary>마크가 설정되었는지 여부</summary>
    public bool HasMarkIn => MarkInFrame.HasValue;
    
    /// <summary>MarkOut이 설정되었는지 여부</summary>
    public bool HasMarkOut => MarkOutFrame.HasValue;
    
    /// <summary>마크 구간 길이 (프레임)</summary>
    public long? DurationFrames => 
        HasMarkIn && HasMarkOut ? MarkOutFrame - MarkInFrame : null;
    
    /// <summary>마크 구간 길이 (초)</summary>
    public double? DurationSeconds => 
        HasMarkIn && HasMarkOut ? MarkOutTime - MarkInTime : null;

    /// <summary>
    /// 현재 위치 기준 경과 시간 계산 (MarkOut 설정 전 표시용)
    /// </summary>
    public double GetElapsedTime(double currentTime)
    {
        if (!MarkInTime.HasValue)
            return 0;
            
        if (MarkOutTime.HasValue)
            return MarkOutTime.Value - MarkInTime.Value;
            
        return Math.Max(0, currentTime - MarkInTime.Value);
    }

    /// <summary>
    /// 표시용 문자열 생성 (예: "Mark 1 00:01.23")
    /// </summary>
    public string GetDisplayString(double currentTime)
    {
        var elapsed = GetElapsedTime(currentTime);
        var ts = TimeSpan.FromSeconds(elapsed);
        return $"Mark {MarkNumber} {ts:mm\\:ss\\.ff}";
    }

    public void Clear()
    {
        MarkInFrame = null;
        MarkOutFrame = null;
        MarkInTime = null;
        MarkOutTime = null;
    }
}

/// <summary>
/// 마크 포지션 관리자 (채널당 최대 7개)
/// </summary>
public class MarkPositionManager
{
    public const int MaxMarks = 7;
    
    private readonly MarkPosition[] _marks;

    public MarkPositionManager()
    {
        _marks = new MarkPosition[MaxMarks];
        for (int i = 0; i < MaxMarks; i++)
        {
            _marks[i] = new MarkPosition { MarkNumber = i + 1 };
        }
    }

    /// <summary>인덱서로 마크 접근 (1-based index)</summary>
    public MarkPosition this[int markNumber]
    {
        get
        {
            ValidateMarkNumber(markNumber);
            return _marks[markNumber - 1];
        }
    }

    /// <summary>MarkIn 설정</summary>
    public void SetMarkIn(int markNumber, long frame, double time)
    {
        ValidateMarkNumber(markNumber);
        var mark = _marks[markNumber - 1];
        mark.MarkInFrame = frame;
        mark.MarkInTime = time;
    }

    /// <summary>MarkOut 설정</summary>
    public void SetMarkOut(int markNumber, long frame, double time)
    {
        ValidateMarkNumber(markNumber);
        var mark = _marks[markNumber - 1];
        mark.MarkOutFrame = frame;
        mark.MarkOutTime = time;
    }

    /// <summary>특정 마크 클리어</summary>
    public void ClearMark(int markNumber)
    {
        ValidateMarkNumber(markNumber);
        _marks[markNumber - 1].Clear();
    }

    /// <summary>모든 마크 클리어</summary>
    public void ClearAll()
    {
        foreach (var mark in _marks)
        {
            mark.Clear();
        }
    }

    /// <summary>설정된 마크 목록 반환</summary>
    public IEnumerable<MarkPosition> GetActiveMarks()
    {
        return _marks.Where(m => m.HasMarkIn);
    }

    /// <summary>설정된 마크 개수</summary>
    public int ActiveMarkCount => _marks.Count(m => m.HasMarkIn);

    private static void ValidateMarkNumber(int markNumber)
    {
        if (markNumber < 1 || markNumber > MaxMarks)
            throw new ArgumentOutOfRangeException(nameof(markNumber), 
                $"Mark number must be between 1 and {MaxMarks}");
    }
}
