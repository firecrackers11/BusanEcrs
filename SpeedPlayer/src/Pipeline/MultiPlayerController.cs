using Microsoft.Extensions.Logging;
using SpeedPlayer.Hardware.VideoSources.Files;
using SpeedPlayer.Core.Models;
using SpeedPlayer.Pipeline;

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

    public void Record(IEnumerable<(int channelId, string filepath)>? channels)
    {
        _logger.LogInformation("Record All");
    }

    public void FileOpen(IEnumerable<(int channelId, string filepath)>? channels)
    {

        foreach (var player in _players)
        {
            try
            {
                var ch = channels.FirstOrDefault(x => x.channelId == player.PlayerId);
                //string fullPath = Path.Combine(AppContext.BaseDirectory, ch.filepath);
                string fullPath = Path.Combine(AppContext.BaseDirectory, "50.mp4");
                player.LoadFile(fullPath);//ch.filepath);
                _logger.LogInformation("File Open: {ChannelId}, {FilePath}", ch.channelId, fullPath);
            }
            catch (Exception e)
            {
                _logger.LogInformation("File Open Error: {Message}", e.Message);
                throw;
            }

        }

        _logger.LogInformation("File Open All");
    }

    public void Play(IEnumerable<int>? channelIds)
    {
        _logger.LogInformation("Play All");
        foreach (var player in _players) player.Play();
    }

    public void Pause(IEnumerable<int>? channelIds)
    {
        _logger.LogInformation("Pause All");
        foreach (var player in _players) player.Pause();
    }

    public void Stop()
    {
        _logger.LogInformation("Stop All");
        //foreach (var player in _players) player.Stop();
    }

    public void Step(IEnumerable<int> channelIds, long frames)
    {
        // 로그는 한 번만 찍고 동작 수행
        _logger.LogInformation("Step All: {Frames}", frames);
        foreach (var player in _players) player.Step(frames);
    }

    public void SetSpeed(IEnumerable<int> channelIds, double speed)
    {
        foreach (var player in _players) player.Speed = speed;
    }


    public void Seek(IEnumerable<int> channelIds, long timeMs)
    {
        foreach (var player in _players) player.Seek(timeMs);
    }

    public void SetZoom(IEnumerable<int> channelIds, int factor, int x, int y)
    {
        //foreach (var player in _players) player.SetZoom(factor, x, y);
    }
}