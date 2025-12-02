using SpeedPlayer.Core.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace SpeedPlayer.Pipeline;

public class MultiChannelManager
{
    private readonly List<VideoChannel> _channels = new();

    public MultiChannelManager(
        ILogger<MultiChannelManager> logger)
    {

    }

    public void RegisterChannel(VideoChannel channel)
    {
        if (!_channels.Contains(channel))
        {
            _channels.Add(channel);
        }
    }

    public void StartAllOutputs()
    {
        foreach (var ch in _channels) ch.StartOutput();
    }

    public void StopAllOutputs()
    {
        foreach (var ch in _channels) ch.StopOutput();
    }

    // 전체 채널 Live 전환
    public void SwitchAllToLive()
    {
        foreach (var ch in _channels) ch.SwitchToLive();
    }

    // 전체 채널 File 전환
    public void SwitchAllToFile()
    {
        foreach (var ch in _channels) ch.SwitchToFile();
    }

    // 특정 채널만 제어할 경우
    public VideoChannel? GetChannel(int id)
    {
        return _channels.Find(c => c.ChannelId == id);
    }

    public IEnumerable<VideoChannel> GetAllChannels()
    {
        return _channels;
    }
}