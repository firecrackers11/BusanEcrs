using Microsoft.Extensions.Logging;
using SpeedPlayer.Hardware.VideoSources.Files;

namespace SpeedPlayer.Pipeline;

/// <summary>
/// 여러 VideoFilePlayer의 Transport(재생/정지/탐색)를 동시 제어하는 컨트롤러
/// </summary>
public class MultiPlayerController
{
    private readonly ILogger<MultiPlayerController> _logger;
    // VideoChannel이 아닌 VideoFilePlayer만 직접 관리
    private readonly List<VideoFilePlayer> _players = new();

    public MultiPlayerController(ILogger<MultiPlayerController> logger)
    {
        _logger = logger;
    }

    // 플레이어 등록
    public void RegisterPlayer(VideoFilePlayer player)
    {
        if (player != null && !_players.Contains(player))
        {
            _players.Add(player);
        }
    }

    // --- Transport Controls ---

    public void PlayAll()
    {
        _logger.LogInformation("Play All");
        foreach (var player in _players) player.Play();
    }

    public void PauseAll()
    {
        _logger.LogInformation("Pause All");
        foreach (var player in _players) player.Pause();
    }

    public void StopAll()
    {
        _logger.LogInformation("Stop All");
        foreach (var player in _players) player.Stop();
    }

    public void StepAll(int frames)
    {
        // 로그는 한 번만 찍고 동작 수행
        _logger.LogInformation("Step All: {Frames}", frames);
        foreach (var player in _players) player.Step(frames);
    }

    public void SetSpeedAll(double speed)
    {
        foreach (var player in _players) player.Speed = speed;
    }

    public void SetDirectionAll(PlaybackDirection dir)
    {
        foreach (var player in _players) player.SetDirection(dir);
    }

    public void SeekAll(long frameNumber)
    {
        foreach (var player in _players) player.Seek(frameNumber);
    }

    public void SetZoomAll(int factor, int x, int y)
    {
        foreach (var player in _players) player.SetZoom(factor, x, y);
    }
}