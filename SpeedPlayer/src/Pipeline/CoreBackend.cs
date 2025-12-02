using SpeedPlayer.Core.Models;
using SpeedPlayer.Hardware.VideoSources.Files;
using SpeedPlayer.Helper;
using SpeedPlayer.Protos;
using SpeedPlayer.Shared.Models;

namespace SpeedPlayer.Pipeline;

public sealed class CoreBackend : ICoreBackend
{
    private const double MaxSpeed = 16;

    private readonly ILogger<CoreBackend> _logger;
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

    public SystemState GetState()
    {
        _state.ElapsedTime = _player.ElapsedTime(SelectedChannelNumbers());
        return _state;
    }

    public void RegisterChannel(ChannelStatus channel)
    {
        _state.Channels.Add(channel.ChannelNumber, channel);
    }

    public ControlResult CanExecute(ControlCommand cmd, SystemState state)
    {
        // TODO: state를 SystemState로 캐스팅해서 정책 적용
        // 예: 녹화중 FF/REW 불가
        // if (st.IsRecording && (cmd.Id==FastForward||cmd.Id==Rewind)) return Reject(...);

        return ControlResult.Ok();
    }

    public async Task Execute(ControlCommand cmd)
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
                            FileFinder.FindLatestFile(_logger, x.RecordedDirectory, DateTime.Now, round: 1, "CAM_1")));

                    _player.FileOpen(fileopen);
                    _player.Play(channels.Select(x => x.ChannelNumber));

                    _channels.SwitchAllToFile();
                    _state.CurrentMode = SystemMode.Playback;
                }
                else if (_state.CurrentMode == SystemMode.Playback)
                {
                    var channels = SelectedChannels().ToList();
                    var selectedChannelNumbers = channels.Select(x => x.ChannelNumber).ToList();
                    _player.SetSpeed(selectedChannelNumbers, 1);
                    _player.Play(selectedChannelNumbers);
                }

                break;
            }

            case ControlCommandId.Pause:
            {
                var channels = SelectedChannels().ToList();
                _player.Pause(channels.Select(x => x.ChannelNumber));
                break;
            }

            case ControlCommandId.Stop:
                _player.Stop();
                _channels.SwitchAllToLive();
                _state.CurrentMode = SystemMode.Live;
                break;

            case ControlCommandId.StepBackward:
            {
                var channelIds = SelectedChannels().Select(x => x.ChannelNumber).ToList();
                _player.Step(channelIds, -1);
                break;
            }

            case ControlCommandId.StepForward:
            {
                var channelIds = SelectedChannels().Select(x => x.ChannelNumber).ToList();
                _player.Step(channelIds, 1);
                break;
            }

            case ControlCommandId.Record:
            {
                _state.IsRecording = true;
                _logger.LogInformation("Start Recording");
                await EncoderServiceImpl.BroadcastCommandAsync(
                    new EncoderCommand
                    {
                        CommandType = EncoderCommand.Types.CommandType.StartRecording,
                        Date = DateTime.Now.ToString("yyyy_MM_dd"),
                        Round = 0,
                    });

                break;
            }

            case ControlCommandId.RecordStop:
            {
                _state.IsRecording = false;
                await EncoderServiceImpl.BroadcastCommandAsync(
                    new EncoderCommand
                    {
                        CommandType = EncoderCommand.Types.CommandType.StopRecording,
                    });
                break;
            }

            case ControlCommandId.FastForward:
            {
                var channelIds = SelectedChannelNumbers();
                _player.SetSpeed(channelIds, MaxSpeed);
                _player.Play(channelIds);
                break;
            }

            case ControlCommandId.Rewind:
            {
                var channelIds = SelectedChannelNumbers();
                _player.SetSpeed(channelIds, -MaxSpeed);
                _player.Play(channelIds);
                break;
            }

            case ControlCommandId.Seek:
            {
                var channelIds = SelectedChannels().Select(x => x.ChannelNumber).ToList();
                _player.Seek(channelIds, cmd.IntValue);
                break;
            }

            case ControlCommandId.SelectCamera:
            {
                var channel = _state.Channels.Values.FirstOrDefault(x => x.ChannelNumber == cmd.IntValue);
                if (channel != null)
                {
                    channel.IsSelected = !channel.IsSelected;
                }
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

    private IReadOnlyList<int> SelectedChannelNumbers()
    {
        return _state.Channels.Values
            .Where(x => x.IsSelected)
            .Select(x => x.ChannelNumber)
            .ToList();
    }
}
