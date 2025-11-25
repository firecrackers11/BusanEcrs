using SpeedPlayer.Core.Models;

namespace SpeedPlayer.Core.Interfaces;

/// <summary>
/// 단일 채널 비디오 플레이어 인터페이스
/// </summary>
public interface IVideoFilePlayer : IDisposable
{
    /// <summary>비디오 정보</summary>
    VideoInfo VideoInfo { get; }
    
    /// <summary>현재 재생 상태</summary>
    PlaybackState State { get; }
    
    /// <summary>현재 재생 방향</summary>
    PlaybackDirection Direction { get; }
    
    /// <summary>현재 재생 속도</summary>
    double Speed { get; }
    
    /// <summary>현재 프레임 번호</summary>
    long CurrentFrame { get; }
    
    /// <summary>현재 재생 시간 (초)</summary>
    double CurrentTime { get; }
    
    /// <summary>줌 배율 (1~8)</summary>
    int ZoomFactor { get; }
    
    /// <summary>마크 포지션 관리자</summary>
    MarkPositionManager Marks { get; }

    /// <summary>비디오 파일 열기</summary>
    Task<bool> OpenAsync(string filePath, CancellationToken cancellationToken = default);
    
    /// <summary>비디오 파일 닫기</summary>
    void Close();

    /// <summary>재생 시작</summary>
    void Play();
    
    /// <summary>일시정지</summary>
    void Pause();
    
    /// <summary>정지 (처음으로)</summary>
    void Stop();

    /// <summary>재생 속도 설정</summary>
    void SetSpeed(double speed);
    
    /// <summary>재생 방향 설정</summary>
    void SetDirection(PlaybackDirection direction);

    /// <summary>특정 프레임으로 이동</summary>
    Task<bool> SeekToFrameAsync(long frame, CancellationToken cancellationToken = default);
    
    /// <summary>특정 시간으로 이동 (초)</summary>
    Task<bool> SeekToTimeAsync(double seconds, CancellationToken cancellationToken = default);

    /// <summary>다음 프레임으로 이동 (프레임 단위 정밀 이동)</summary>
    Task<bool> StepForwardAsync(CancellationToken cancellationToken = default);
    
    /// <summary>이전 프레임으로 이동 (프레임 단위 정밀 이동)</summary>
    Task<bool> StepBackwardAsync(CancellationToken cancellationToken = default);

    /// <summary>조그 이동 (delta: 양수=정방향, 음수=역방향, 절대값=프레임 수)</summary>
    Task<bool> JogAsync(int deltaFrames, CancellationToken cancellationToken = default);

    /// <summary>줌 설정</summary>
    void SetZoom(int factor, int cropX, int cropY);

    /// <summary>다음 프레임 데이터 가져오기 (Decklink 출력용)</summary>
    Task<FrameData?> GetNextFrameAsync(CancellationToken cancellationToken = default);

    /// <summary>프레임 변경 이벤트</summary>
    event EventHandler<FrameChangedEventArgs>? FrameChanged;
    
    /// <summary>상태 변경 이벤트</summary>
    event EventHandler<PlaybackStateChangedEventArgs>? StateChanged;
}

/// <summary>
/// 디코딩된 프레임 데이터
/// </summary>
public class FrameData : IDisposable
{
    /// <summary>프레임 데이터 (BGR24 또는 UYVY422 포맷)</summary>
    public byte[] Data { get; set; } = Array.Empty<byte>();
    
    /// <summary>프레임 너비</summary>
    public int Width { get; set; }
    
    /// <summary>프레임 높이</summary>
    public int Height { get; set; }
    
    /// <summary>라인당 바이트 수</summary>
    public int Stride { get; set; }
    
    /// <summary>프레임 번호</summary>
    public long FrameNumber { get; set; }
    
    /// <summary>프레임 시간 (초)</summary>
    public double Timestamp { get; set; }
    
    /// <summary>프레젠테이션 타임스탬프 (PTS)</summary>
    public long Pts { get; set; }

    private bool _disposed;

    public void Dispose()
    {
        if (!_disposed)
        {
            Data = Array.Empty<byte>();
            _disposed = true;
        }
        GC.SuppressFinalize(this);
    }
}

/// <summary>
/// 프레임 변경 이벤트 인자
/// </summary>
public class FrameChangedEventArgs : EventArgs
{
    public long FrameNumber { get; init; }
    public double Timestamp { get; init; }
    public long TotalFrames { get; init; }
}

/// <summary>
/// 상태 변경 이벤트 인자
/// </summary>
public class PlaybackStateChangedEventArgs : EventArgs
{
    public PlaybackState OldState { get; init; }
    public PlaybackState NewState { get; init; }
}
