using SpeedPlayer.Core.Models;
using SpeedPlayer.Helper;
using SpeedPlayer.Shared.Models;

namespace SpeedPlayer.Pipeline;

public sealed class CoreBackend : ICoreBackend
{
    private ILogger<CoreBackend> _logger;
    private readonly MultiChannelManager _channels;   // 기존 파일
    private readonly MultiPlayerController _player;   // 기존 파일(혹은 그 안의 기능)

    private SystemState _state = new();

    public CoreBackend(
        ILogger<CoreBackend> logger,
        MultiChannelManager channels,
        MultiPlayerController player)
    {
        _logger = logger;
        _channels = channels;
        _player = player;
    }

    public SystemState GetState() => _state;

    public ControlResult CanExecute(ControlCommand cmd, SystemState state)
    {
        // TODO: state를 SystemState로 캐스팅해서 정책 적용
        // 예: 녹화중 FF/REW 불가
        // if (st.IsRecording && (cmd.Id==FastForward||cmd.Id==Rewind)) return Reject(...);

        return ControlResult.Ok();
    }

    public void Execute(ControlCommand cmd)
    {
        switch (cmd.CommandId)
        {
            case ControlCommandId.Play:
            {
                if (_state.CurrentMode == SystemMode.Live)
                {
                    _logger.LogInformation("Switching from Live to Playback mode.");
                    var channels = SelectedChannels().ToList();
                    var fileopen = channels.Select(x =>
                        (x.ChannelNumber,
                            FileFinder.FindLatestFile("", DateTime.Now, round: 0, x.CameraName)));
                    _player.FileOpen(fileopen);
                    _player.Play(channels.Select(x => x.ChannelNumber));

                    _channels.SwitchAllToFile();
                    _state.CurrentMode = SystemMode.Playback;
                }
                else if (_state.CurrentMode == SystemMode.Playback)
                {
                    _player.Play(null);
                }

                break;
            }

            case ControlCommandId.Stop:
                _player.Stop();
                break;

            case ControlCommandId.Record:
            {
                var channels = SelectedChannels().ToList();
                var fileopen = channels.Select(x =>
                    (x.ChannelNumber,
                        FileFinder.FindLatestFile("", DateTime.Now, round: 0, x.CameraName)));
                _player.Record(fileopen);
                break;
            }

            case ControlCommandId.Jog:
            {
                var channelIds = SelectedChannels().Select(x => x.ChannelNumber).ToList();
                _player.Step(channelIds, cmd.IntValue);
                break;
            }

            case ControlCommandId.Seek:
            {
                var channelIds = SelectedChannels().Select(x => x.ChannelNumber).ToList();
                _player.Seek(channelIds, cmd.IntValue);
                break;
            }
        }

        // TODO: Execute 후 _state 갱신(가능하면 실제 객체로)
    }

    private IReadOnlyList<ChannelStatus> SelectedChannels()
    {
        return _state.Channels.Values
            .Where(x => x.IsSelected)
            .Select(x => x.Copy())
            .ToList();
    }
}
