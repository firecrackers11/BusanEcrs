using SpeedPlayer.Core.Models;
using SpeedPlayer.Hardware.VideoSources.Files;
using SpeedPlayer.Helper;
using SpeedPlayer.Protos;
using SpeedPlayer.Shared.Models;
using System.Globalization;
using System.Security.Cryptography;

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
                await ExecutePlay();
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
                if (_state.IsRecording) break;
                
                _state.IsRecording = true;
                _state.InitCornerData();
                _state.RecordingStartTime = DateTime.Now;
                _logger.LogInformation($"Start Recording for Round {_state.SelectedRound}");

                // 1. 현재 라운드의 녹화 인덱스를 가져오거나 0으로 초기화
                int currentRound = _state.SelectedRound;
                if (!_state.RecordingIndexPerRound.ContainsKey(currentRound))
                {
                    _state.RecordingIndexPerRound[currentRound] = 0;
                }

                // 2. 인덱스 증가 (새로운 녹화 시작을 의미)
                // 현재 녹화 인덱스(0부터 시작)는 증가시키기 '전'의 값으로 사용합니다.
                // 하지만 요청하신 대로 '처리할 때마다' 인덱스를 증가시키고 싶다면,
                // 인코더로 전송할 때 사용할 값을 먼저 준비합니다.
                //int newRecordingIndex = _state.RecordingIndexPerRound[currentRound] + 1;
                
                // TODO. 2025.12.05 인덱스 증가를 하면 테스트 중 복잡하다
                // 따라서 일단 0으로 설정하고 나중에 코드를 수정해야한다
                // 마지막 인덱스를 별도의 파일로 저장하는 방안도 생각하자
                int newRecordingIndex = 0;
                
                var date = DateTime.Now.ToString($"yyyy_MM_dd_R{currentRound:D2}_I{newRecordingIndex}");
                var filename = $"{date}.mp4";
                // 3. 인코더 명령 전송
                await EncoderServiceImpl.BroadcastCommandAsync(
                    new EncoderCommand
                    {
                        CommandType = EncoderCommand.Types.CommandType.StartRecording,
                        // 파일 이름에 라운드 번호와 증가된 인덱스를 포함
                        Date = date,
                        // 요구사항: 증가된 인덱스를 RetryCount로 사용 (0부터 시작하려면 newRecordingIndex - 1을 사용)
                        // 여기서는 1부터 시작하는 인덱스를 RetryCount에 대입합니다.
                        RetryCount = newRecordingIndex, 
                        Round = currentRound,
                        RecordingFileName = filename
                    });

                _logger.LogInformation("send recording start {RecordingFileName} {RetryCount}", filename, currentRound);
                // 4. 상태 저장소에 최종 증가된 인덱스 반영
                _state.RecordingIndexPerRound[currentRound] = newRecordingIndex;
                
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

            case ControlCommandId.SelectRound:
            {
                if (_state.CurrentMode == SystemMode.Live)
                {
                    _state.SelectedRound = cmd.IntValue;
                }
                else if (_state.CurrentMode == SystemMode.Playback)
                {
                    _state.SelectedRound = cmd.IntValue;
                    // TODO. 재생 중 라운드가 바뀌면 재생을 멈추고 해당 라운드를 읽어와야한다.
                    _player.Stop();
                }
                else if (_state.CurrentMode == SystemMode.Recording)
                {
                    // TODO. 커맨드가 무시되고 현재 상태를 유지해야한다.
                }
                
                break;
            }
            
            case ControlCommandId.SelectLap:
            {
                if (_state.CurrentMode == SystemMode.Live)
                {
                    _state.SelectedLap = cmd.IntValue;
                }
                else if (_state.CurrentMode == SystemMode.Playback)
                {
                    _state.SelectedLap = cmd.IntValue;
                    Seek(_state.SelectedLap, _state.SelectedCorner);
                }
                
                break;
            }

            case ControlCommandId.SelectCorner:
            {
                if (_state.CurrentMode == SystemMode.Live)
                {
                    _state.SelectedLap = cmd.IntValue;
                }
                else if (_state.CurrentMode == SystemMode.Playback)
                {
                    Seek(_state.SelectedLap, _state.SelectedCorner);
                }
                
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

            case ControlCommandId.CornetData:
            {
                var cornerData = cmd.IntValue;
                var elapsedTime = DateTime.Now - _state.RecordingStartTime;
                if (_state.UpdateCornerAndLap(cornerData))
                {
                    var lap = _state.LapInRacing;
                    var corner = _state.CornerInRacing;
                    await EncoderServiceImpl.BroadcastCommandAsync(
                        new EncoderCommand
                        {
                            CommandType = EncoderCommand.Types.CommandType.UpdateCorner,
                            TextData = $"{lap},{corner},{elapsedTime}"
                        });
                }

                break;
            }
            
            // from text overlay machine
            case ControlCommandId.ResetGame:
                await EncoderServiceImpl.BroadcastCommandAsync(
                    new EncoderCommand
                    {
                        CommandType = EncoderCommand.Types.CommandType.ResetGame,
                        TextData = cmd.TextData
                    });
                break;

            case ControlCommandId.StartGame:
                await EncoderServiceImpl.BroadcastCommandAsync(
                    new EncoderCommand
                    {
                        CommandType = EncoderCommand.Types.CommandType.StartGame
                    });
                break;
            
            case ControlCommandId.UpdateLapText:
                await EncoderServiceImpl.BroadcastCommandAsync(
                    new EncoderCommand
                    {
                        CommandType = EncoderCommand.Types.CommandType.UpdateLapText,
                        TextData = cmd.TextData
                    });
                break;
            
            case ControlCommandId.UpdateLast200m:
                await EncoderServiceImpl.BroadcastCommandAsync(
                    new EncoderCommand
                    {
                        CommandType = EncoderCommand.Types.CommandType.UpdateLast200M,
                        TextData = cmd.TextData
                    });
                break;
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

    // TODO. Live 상태에서는 파일만 읽어오고 실제 재생은 하지 않는게 맞다.
    // 하지만 재생 중에 라운드가 바뀌어도 똑같이 파일 로드만 하고 재생하지 않아야한다.
    // 따라서 이 함수를 bool playNow 인자를 받도록 수정해야한다.
    // 수정된 ExecutePlay 메소드 제안
    private async Task ExecutePlay()
    {
        if (_state.CurrentMode == SystemMode.Live)
        {
            _logger.LogInformation("Switching from Live to Playback mode. Searching for files...");
            var channels = SelectedChannels().ToList();
            
            // --- [수정] 파일 찾기 재시도 로직 추가 시작 ---
            int maxRetries = 10; // 5초 (500ms * 10)
            int delayMs = 500;
            bool filesReady = false;
            
            List<(int ChannelNumber, string Path)> fileOpenList = new();
            string validCornerFile = null;
            
            _logger.LogInformation(string.Join(",", channels.Select(x => x.ChannelNumber)));
            for (int i = 0; i < maxRetries; i++)
            {
                // 1. 영상 파일 찾기
                // 모든 선택된 채널에 대해 파일이 존재하는지 확인합니다.
                // (요구사항에 따라 일부 채널만 있어도 재생할지, 모두 있어야 할지 결정 필요. 여기서는 '하나라도 있으면' 진행하거나 '주요 채널' 위주로 판단)
                var currentAttemptFiles = channels.Select(x =>
                    (x.ChannelNumber,
                     FileFinder.FindLatestFile(_logger, x.RecordedDirectory, DateTime.Now, round: _state.SelectedRound, x.CameraName, ".mp4")))
                    .ToList();

                // 2. 코너 데이터(.txt) 찾기
                var currentAttemptCorner = channels
                    .Select(x =>
                        FileFinder.FindLatestFile(_logger, x.RecordedDirectory, DateTime.Now, round: 1, x.CameraName, ".txt"))
                    .FirstOrDefault(path => !string.IsNullOrEmpty(path) && File.Exists(path));

                // 조건: 최소한 하나의 영상 파일이라도 발견되었는가?
                // (엄격한 조건을 원하시면 currentAttemptFiles.All(x => !string.IsNullOrEmpty(x.Item2)) 로 변경)
                if (currentAttemptFiles.Any(x => !string.IsNullOrEmpty(x.Item2)))
                {
                    fileOpenList = currentAttemptFiles;
                    validCornerFile = currentAttemptCorner;
                    filesReady = true;
                    break; // 파일을 찾았으므로 루프 탈출
                }

                // 파일을 못 찾았으면 대기
                _logger.LogWarning($"Files not ready yet. Retrying {i + 1}/{maxRetries}...");
                await Task.Delay(delayMs);
            }

            if (!filesReady)
            {
                _logger.LogError("Timeout: Failed to find recording files after 5 seconds.");
                // 여기서 리턴하여 재생을 시도하지 않거나, UI에 에러 상태를 알리는 로직이 필요합니다.
                return; 
            }
            // --- [수정] 파일 찾기 재시도 로직 추가 끝 ---

            // 3. 데이터 파싱 및 로드 (validCornerFile 사용)
            if (validCornerFile != null)
            {
                try
                {
                    var lines = await File.ReadAllLinesAsync(validCornerFile);
                    _state.CornetData.Clear();

                    foreach (var line in lines)
                    {
                        var parts = line.Split(',');
                        if (parts.Length >= 3)
                        {
                            if (int.TryParse(parts[0], out int lap) &&
                                int.TryParse(parts[1], out int corner))
                            {
                                if (TimeSpan.TryParseExact(parts[2].Trim(), @"mm\:ss\.ff",
                                        CultureInfo.InvariantCulture, TimeSpanStyles.None, out TimeSpan ts))
                                {
                                    _state.CornetData.Add((lap, corner, (long)ts.TotalMilliseconds));
                                }
                            }
                        }
                    }
                    _logger.LogInformation($"Corner Data Loaded: {_state.CornetData.Count} points.");
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Failed to parse corner data file.");
                }
            }
            else
            {
                _logger.LogWarning("No valid corner data file found (even after retries). Proceeding with video only.");
            }

            // 영상 재생 시작
            _player.FileOpen(fileOpenList);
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
    }

    private void Seek(int lap, int corner)
    {
        // 리스트에서 lap과 corner가 일치하는 튜플을 찾습니다.
        // 찾지 못하면 기본값(0, 0, 0)이 반환됩니다.
        var targetData = _state.CornetData.FirstOrDefault(x => x.lap == lap && x.corner == corner);
                    
        long time = targetData.time; // 튜플의 'time' 요소 추출

        if (time != 0)
        {
            // 해당 시간으로 플레이어 시크
            _player.Seek(SelectedChannelNumbers(), time);
        }        
    }
}
