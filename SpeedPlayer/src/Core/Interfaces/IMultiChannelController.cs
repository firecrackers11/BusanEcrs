using SpeedPlayer.Core.Models;

namespace SpeedPlayer.Core.Interfaces;

/// <summary>
/// 다중 채널 비디오 플레이어 컨트롤러 인터페이스
/// </summary>
public interface IMultiChannelController : IDisposable
{
    /// <summary>총 채널 수</summary>
    int ChannelCount { get; }
    
    /// <summary>현재 선택된 채널 번호들</summary>
    IReadOnlyList<int> SelectedChannels { get; }

    /// <summary>특정 채널의 플레이어 가져오기</summary>
    IVideoFilePlayer? GetPlayer(int channel);
    
    /// <summary>특정 채널의 상태 가져오기</summary>
    ChannelStatus GetChannelStatus(int channel);

    /// <summary>채널 선택/해제</summary>
    void SelectChannel(int channel, bool selected);
    
    /// <summary>단일 채널만 선택</summary>
    void SelectSingleChannel(int channel);
    
    /// <summary>모든 채널 선택 해제</summary>
    void DeselectAllChannels();

    /// <summary>특정 채널에 파일 열기</summary>
    Task<bool> OpenFileAsync(int channel, string filePath, CancellationToken cancellationToken = default);
    
    /// <summary>모든 채널에 경기 파일 열기 (경로 패턴으로)</summary>
    Task<OpenResult> OpenRaceFilesAsync(string basePath, string filePattern, CancellationToken cancellationToken = default);
    
    /// <summary>특정 채널 파일 닫기</summary>
    void CloseFile(int channel);
    
    /// <summary>모든 채널 파일 닫기</summary>
    void CloseAllFiles();

    /// <summary>선택된 채널들 재생</summary>
    void PlaySelected();
    
    /// <summary>선택된 채널들 일시정지</summary>
    void PauseSelected();
    
    /// <summary>선택된 채널들 정지</summary>
    void StopSelected();

    /// <summary>선택된 채널들 속도 설정</summary>
    void SetSpeedSelected(double speed);
    
    /// <summary>선택된 채널들 방향 설정</summary>
    void SetDirectionSelected(PlaybackDirection direction);

    /// <summary>선택된 채널들 특정 프레임으로 이동</summary>
    Task SeekToFrameSelectedAsync(long frame, CancellationToken cancellationToken = default);
    
    /// <summary>선택된 채널들 특정 시간으로 이동</summary>
    Task SeekToTimeSelectedAsync(double seconds, CancellationToken cancellationToken = default);

    /// <summary>선택된 채널들 다음 프레임으로 이동</summary>
    Task StepForwardSelectedAsync(CancellationToken cancellationToken = default);
    
    /// <summary>선택된 채널들 이전 프레임으로 이동</summary>
    Task StepBackwardSelectedAsync(CancellationToken cancellationToken = default);

    /// <summary>선택된 채널들 조그 이동</summary>
    Task JogSelectedAsync(int deltaFrames, CancellationToken cancellationToken = default);

    /// <summary>선택된 채널들 줌 설정</summary>
    void SetZoomSelected(int factor, int cropX, int cropY);

    /// <summary>선택된 채널들에 MarkIn 설정</summary>
    void SetMarkInSelected(int markNumber);
    
    /// <summary>선택된 채널들에 MarkOut 설정</summary>
    void SetMarkOutSelected(int markNumber);
    
    /// <summary>선택된 채널들 마크 위치로 이동</summary>
    Task MoveToMarkSelectedAsync(int markNumber, CancellationToken cancellationToken = default);

    /// <summary>모든 채널 동기화 재생 (같은 프레임에서 시작)</summary>
    Task SyncPlayAllAsync(long startFrame, CancellationToken cancellationToken = default);

    /// <summary>채널 상태 변경 이벤트</summary>
    event EventHandler<ChannelStateChangedEventArgs>? ChannelStateChanged;
}

/// <summary>
/// 파일 열기 결과
/// </summary>
public class OpenResult
{
    public bool Success { get; set; }
    public int OpenedCount { get; set; }
    public int FailedCount { get; set; }
    public Dictionary<int, string> Errors { get; set; } = new();
}

/// <summary>
/// 채널 상태 변경 이벤트 인자
/// </summary>
public class ChannelStateChangedEventArgs : EventArgs
{
    public int Channel { get; init; }
    public ChannelStatus Status { get; init; } = null!;
}
