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
    private readonly List<VideoFilePlayer> _players = new();

    public MultiPlayerController(ILogger<MultiPlayerController> logger)
    {
        _logger = logger;
    }

    // 플레이어 등록
    public void RegisterPlayer(VideoFilePlayer player)
    {
        if (!_players.Contains(player))
        {
            _players.Add(player);
        }
    }

    // --- Transport Controls ---

    public void Record(IEnumerable<(int channel, string filepath)>? channels)
    {
        _logger.LogInformation("Record All");
    }

    public void FileOpen(IEnumerable<(int channel, string filepath)>? channels)
    {
        _logger.LogInformation("<Start> File Open All");

        foreach (var channel in channels)
        {
            try
            {
                string fullPath = channel.filepath;
                var videoPlayer = GetPlayer(channel.channel);
                if (videoPlayer == null)
                {
                    _logger.LogWarning("File Open Error: Player not found for ChannelId {ChannelId}", channel.channel);
                    continue;
                }

                if (videoPlayer.LoadFile(fullPath) == false)
                {
                    _logger.LogInformation("File Open fail: {ChannelId}, {FilePath}", videoPlayer.PlayerId, fullPath);
                }
                else
                {
                    _logger.LogInformation("File Open: {ChannelId}, {FilePath}", videoPlayer.PlayerId, fullPath);
                }
            }
            catch (Exception e)
            {
                _logger.LogInformation("File Open Error: {Message}", e.Message);
                throw;
            }
        }

        _logger.LogInformation("<End> File Open All");
    }

    public void Play(IEnumerable<int>? channels)
    {
        _logger.LogInformation("Play All");
        ProcessPlayers(channels, "Play", player => player.Play());
    }

    public void Pause(IEnumerable<int>? channels)
    {
        _logger.LogInformation("Pause All");
        ProcessPlayers(channels, "Pause", player => player.Pause());
    }

    public void Stop()
    {
        _logger.LogInformation("Stop All");
        // 정지는 항상 모든 플레이어에 대해 수행
        foreach (var player in _players) player.Stop();
    }

    public void Step(IEnumerable<int>? channels, long frames)
    {
        // 로그는 한 번만 찍고 동작 수행
        _logger.LogInformation("Step All: {Frames}", frames);
        ProcessPlayers(channels, "Step", player => player.Step(frames));
    }

    public void SetSpeed(IEnumerable<int>? channels, double speed)
    {
        _logger.LogInformation("Set Speed All: {Speed}", speed);
        ProcessPlayers(channels, "SetSpeed", player => player.Speed = speed);
    }


    public void Seek(IEnumerable<int>? channels, long timeMs)
    {
        _logger.LogInformation("Seek All: {TimeMs}", timeMs);
        ProcessPlayers(channels, "Seek", player => player.SeekFromTime(timeMs));
    }

    public void SetZoom(IEnumerable<int>? channels, int factor, int x, int y)
    {
        //foreach (var player in players) player.SetZoom(factor, x, y);
    }

    public long ElapsedTime(IEnumerable<int>? channels)
    {
        var players = ResolvePlayers(channels).Where(x => x.IsLoaded);

        // 플레이어가 하나도 없으면 0
        if (players is null) return 0;

        // 첫 번째 플레이어, 혹은 선택된 플레이어의 프레임을 기준으로 삼음
        // 필요하다면 _players.FirstOrDefault(p => p.PlayerId == _selectedChannelId) 로직 추가
        var master = players.FirstOrDefault();
        if (master is null) return 0;

        // VideoFilePlayer에 CurrentFrameIndex 프로퍼티(public)가 필요함
        // (VideoFilePlayer 수정 필요: _currentFrameIndex를 반환하는 프로퍼티 추가)
        return master.ElapsedTime;
    }

    public bool IsAnyPlaying(IEnumerable<int>? channels)
    {
        var targetPlayers = ResolvePlayers(channels);
        // VideoFilePlayer.IsPlaying 프로퍼티를 직접 확인
        return targetPlayers.Any(p => p.IsPlaying);
    }
    
    private VideoFilePlayer? GetPlayer(int channelId) => _players.FirstOrDefault(p => p.PlayerId == channelId);

    private IEnumerable<VideoFilePlayer> ResolvePlayers(IEnumerable<int>? channelIds)
    {
        if (channelIds == null) return _players;

        var idSet = channelIds as ISet<int> ?? new HashSet<int>(channelIds);
        return _players.Where(p => idSet.Contains(p.PlayerId));
    }

    private void ProcessPlayers(IEnumerable<int>? channels, string actionName, Action<VideoFilePlayer> action)
    {
        var players = ResolvePlayers(channels).ToList();

        _logger.LogInformation("{Action}: {Count} players", actionName, players.Count);

        foreach (var player in players)
        {
            try
            {
                action(player);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "{Action} failed. PlayerId={PlayerId}", actionName, player.PlayerId);
            }
        }
    }
}