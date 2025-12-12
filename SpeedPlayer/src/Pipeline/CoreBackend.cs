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
            case ControlCommandId.TogglePlayback:
                await ExecuteTogglePlaybackCommand();
                break;
            
            case ControlCommandId.Play:
            {
                _state.InitSpeed();
                await ExecutePlay();
                break;
            }

            case ControlCommandId.Pause:
            {
                ExecutePause();
                break;
            }

            case ControlCommandId.Stop:
                _player.Stop();
                _channels.SwitchAllToLive();
                _state.CurrentMode = SystemMode.Live;
                break;

            case ControlCommandId.Jog:
            {
                if (cmd.IntValue == 1)
                {
                    var channelIds = SelectedChannels().Select(x => x.ChannelNumber).ToList();
                    _player.Step(channelIds, 1);
                }
                else
                {
                    var channelIds = SelectedChannels().Select(x => x.ChannelNumber).ToList();
                    _player.Step(channelIds, -1);
                }
                
                break;
            }
            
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

            case ControlCommandId.MiddleBackward:
            {
                var channelIds = SelectedChannels().Select(x => x.ChannelNumber).ToList();
                var speed = _state.SpeedDown();
                _player.SetSpeed(channelIds, speed);
                break;
            }
                
            case ControlCommandId.MiddleForward:
            {
                var channelIds = SelectedChannels().Select(x => x.ChannelNumber).ToList();
                var speed = _state.SpeedUp();
                _player.SetSpeed(channelIds, speed);
                break;
            }
            
            case ControlCommandId.Record:
            {
                if (_state.IsRecording) break;
                
                _state.CornerDataInRacing = "";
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
                    _state.SelectedLap = cmd.IntValue - 1;
                    Seek(_state.SelectedLap, _state.SelectedCorner);
                    ExecutePause();
                }
                
                break;
            }

            case ControlCommandId.SelectCorner:
            {
                if (_state.CurrentMode == SystemMode.Live)
                {
                    _state.SelectedCorner = cmd.IntValue;
                }
                else if (_state.CurrentMode == SystemMode.Playback)
                {
                    _state.SelectedCorner = cmd.IntValue;
                    Seek(_state.SelectedLap, _state.SelectedCorner);
                    ExecutePause();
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
                var ts = DateTime.Now - _state.RecordingStartTime;

                // 예: "05.30.12" (분.초.1/100초)
                var elapsedTime = $"{(int)ts.TotalMinutes:D2}:{ts.Seconds:D2}.{ts.Milliseconds:D2}";
                if (_state.UpdateCornerAndLap(cornerData))
                {
                    var lap = _state.LapInRacing;
                    var corner = _state.CornerInRacing;
                    var textCornerData = $"{lap},{corner},{elapsedTime}";
                    _state.CornerDataInRacing += textCornerData + "\n";
                    
                    await EncoderServiceImpl.BroadcastCommandAsync(
                        new EncoderCommand
                        {
                            CommandType = EncoderCommand.Types.CommandType.UpdateCorner,
                            TextData = textCornerData
                        });
                }

                break;
            }
            
            // from text overlay machine
            case ControlCommandId.ResetGame:
                _logger.LogInformation("reset game");
                _state.CornerDataInRacing = "";
                await EncoderServiceImpl.BroadcastCommandAsync(
                    new EncoderCommand
                    {
                        CommandType = EncoderCommand.Types.CommandType.ResetGame,
                        TextData = cmd.TextData
                    });
                _logger.LogInformation("end reset game");
                break;

            case ControlCommandId.StartGame:
                _logger.LogInformation("start game");
                await EncoderServiceImpl.BroadcastCommandAsync(
                    new EncoderCommand
                    {
                        CommandType = EncoderCommand.Types.CommandType.StartGame
                    });
                _logger.LogInformation("end start game");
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

    private async Task ExecuteTogglePlaybackCommand()
    {
        if (_state.CurrentMode == SystemMode.Live)
        {
            await SwitchToPlaybackMode();
        }
        else if (_state.CurrentMode == SystemMode.Playback)
        {
            if (_state.IsPaused)
                ResumePlayback();
            else
                ExecutePause();
        }
    }
    
    // TODO. Live 상태에서는 파일만 읽어오고 실제 재생은 하지 않는게 맞다.
    // 하지만 재생 중에 라운드가 바뀌어도 똑같이 파일 로드만 하고 재생하지 않아야한다.
    // 따라서 이 함수를 bool playNow 인자를 받도록 수정해야한다.
    // 수정된 ExecutePlay 메소드 제안
    private async Task ExecutePlay()
    {
        _state.IsPaused = false;
        if (_state.CurrentMode == SystemMode.Live)
        {
            await SwitchToPlaybackMode();
        }
        else if (_state.CurrentMode == SystemMode.Playback)
        { 
            ResumePlayback();
        }
    }

    private void ExecutePause()
    {
        _state.IsPaused = true;
        var channels = SelectedChannels().ToList();
        _player.Pause(channels.Select(x => x.ChannelNumber));
    }

    private async Task SwitchToPlaybackMode()
    {
        _logger.LogInformation("Switching from Live to Playback mode. Searching for files...");

        // 1. 파일 탐색 (재시도 로직 포함)
        // cornerFiles는 이제 List<string> 입니다.
        var (videoFiles, cornerFiles) = await FindPlayableFilesAsync();

        if (videoFiles.Count == 0)
        {
            _logger.LogError("Timeout: Failed to find recording files after retries.");
            return;
        }

        // 2. 코너 데이터 로드 (List<string> 전달)
        await LoadCornerDataAsync(cornerFiles);

        // 3. 플레이어 재생 시작 및 하드웨어 전환
        var channelNumbers = videoFiles.Select(x => x.ChannelNumber).ToList();

        _player.FileOpen(videoFiles);
        _player.Play(channelNumbers);

        _channels.SwitchAllToFile();
        _state.CurrentMode = SystemMode.Playback;
    }

    // 단순 재생 재개
    private void ResumePlayback()
    {
        _state.IsPaused = false;
        var selectedChannelNumbers = SelectedChannelNumbers().ToList();
        _player.SetSpeed(selectedChannelNumbers, 1);
        _player.Play(selectedChannelNumbers);
    }
    
    // 반환 타입 변경: string? CornerFile -> List<string> CornerFiles
    private async Task<(List<(int ChannelNumber, string Path)> Videos, List<string> CornerFiles)> FindPlayableFilesAsync()
    {
        var channels = SelectedChannels().ToList();
        int maxRetries = 10;
        int delayMs = 500;

        _logger.LogInformation(string.Join(",", channels.Select(x => x.ChannelNumber)));

        var selectedRound = _state.SelectedRound;
        for (int i = 0; i < maxRetries; i++)
        {
            // 영상 파일 찾기
            var currentAttemptFiles = channels.Select(x =>
                    (x.ChannelNumber,
                        FileFinder.FindLatestFile(_logger, x.RecordedDirectory, DateTime.Now,
                            round: selectedRound, x.CameraName, ".mp4")))
                .ToList();

            // [수정됨] 코너 데이터 파일 찾기: FirstOrDefault 제거하고 Where로 유효한 것 모두 수집
            var currentAttemptCornerFiles = channels
                .Select(x =>
                    FileFinder.FindLatestFile(_logger, x.RecordedDirectory, DateTime.Now, round: selectedRound, x.CameraName,
                        ".txt"))
                .Where(path => !string.IsNullOrEmpty(path) && File.Exists(path))
                .ToList();

            // 유효한 영상 파일이 하나라도 있는지 확인
            if (currentAttemptFiles.Any(x => !string.IsNullOrEmpty(x.Item2)))
            {
                var validVideoFiles = currentAttemptFiles
                    .Where(x => !string.IsNullOrEmpty(x.Item2))
                    .ToList();

                // 영상 파일 리스트와 코너 파일 리스트 반환
                return (validVideoFiles, currentAttemptCornerFiles);
            }

            _logger.LogWarning($"Files not ready yet. Retrying {i + 1}/{maxRetries}...");
            await Task.Delay(delayMs);
        }

        // 실패 시 빈 리스트 반환
        return (new List<(int, string)>(), new List<string>());
    }

    // 코너 데이터 파싱 로직 (다중 파일 병합 및 중복 처리)
private async Task LoadCornerDataAsync(List<string> filePaths)
{
    if (filePaths == null || filePaths.Count == 0)
    {
        _logger.LogWarning("No valid corner data files found. Proceeding with video only.");
        return;
    }

    _state.CornerData.Clear();

    // 중복 체크를 위한 HashSet (Lap, Corner)
    var processedKeys = new HashSet<(int, int)>();

    foreach (var filePath in filePaths)
    {
        if (!File.Exists(filePath)) continue;

        try
        {
            var lines = await File.ReadAllLinesAsync(filePath);

            foreach (var line in lines)
            {
                if (string.IsNullOrWhiteSpace(line)) continue;

                // 1. 태그 제거 로직 (예: "[TAG]0,5,00:01.163" -> "0,5,00:01.163")
                var cleanLine = line;
                int bracketIndex = line.IndexOf(']');
                if (bracketIndex >= 0)
                {
                    cleanLine = line[(bracketIndex + 1)..].Trim();
                }

                var parts = cleanLine.Split(',');
                if (parts.Length < 3) continue;

                if (!int.TryParse(parts[0], out int lap))   continue;
                if (!int.TryParse(parts[1], out int corner)) continue;

                var timePart = parts[2];

                // ★ 여기서 파일 포맷 "mm:ss.fff"에 맞게 직접 파싱
                if (!TryParseCornerTime(timePart, out long ms))
                    continue;

                // 2. 중복 검사: 이미 등록된 (lap, corner) 조합이면 무시 (처음 것 유지)
                var key = (lap, corner);
                if (processedKeys.Contains(key))
                    continue;

                processedKeys.Add(key);
                _state.CornerData.Add((lap, corner, ms));
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, $"Failed to parse corner data file: {filePath}");
        }
    }

    // 보기 좋게 정렬: Lap 오름차순 -> Corner 오름차순
    _state.CornerData.Sort((a, b) =>
    {
        int ret = a.lap.CompareTo(b.lap);
        return ret != 0 ? ret : a.corner.CompareTo(b.corner);
    });

    _logger.LogInformation(
        $"Corner Data Merged & Loaded: {_state.CornerData.Count} points from {filePaths.Count} files.");
}


    private void Seek(int lap, int corner)
    {
        // 리스트에서 lap과 corner가 일치하는 튜플을 찾습니다.
        // 찾지 못하면 기본값(0, 0, 0)이 반환됩니다.
        var targetData = _state.CornerData.FirstOrDefault(x => x.lap == lap && x.corner == corner);
                    
        long time = targetData.time; // 튜플의 'time' 요소 추출

        if (time != 0)
        {
            // 해당 시간으로 플레이어 시크
            _player.Seek(SelectedChannelNumbers(), time);
        }        
    }
    
    private static bool TryParseCornerTime(string raw, out long totalMilliseconds)
    {
        totalMilliseconds = 0;

        if (string.IsNullOrWhiteSpace(raw))
            return false;

        raw = raw.Trim(); // "00:01.163" 같은 문자열

        // "mm:ss.fff" 를 직접 파싱
        // 1) 분/초 분리
        var mainAndMs = raw.Split('.');
        if (mainAndMs.Length == 0 || mainAndMs.Length > 2)
            return false;

        var mmss = mainAndMs[0].Split(':');
        if (mmss.Length != 2)
            return false;

        if (!int.TryParse(mmss[0], out int minutes))
            return false;
        if (!int.TryParse(mmss[1], out int seconds))
            return false;

        int milliseconds = 0;
        if (mainAndMs.Length == 2 && !string.IsNullOrWhiteSpace(mainAndMs[1]))
        {
            var msPart = mainAndMs[1].Trim();

            // "1" -> "10", "16" -> "16", "163" -> "163" 처럼
            // 자리수가 1~3개일 수 있으니 맞춰줍니다.
            if (msPart.Length == 1)
                msPart += "0";       // "1" -> "10" (100ms로 보고 싶으면 "00"를 더하거나 로직 수정)
            else if (msPart.Length > 3)
                msPart = msPart[..3]; // 3자리 이상이면 앞 3자리만

            if (!int.TryParse(msPart, out milliseconds))
                return false;
        }

        totalMilliseconds =
            (long)minutes * 60_000L +
            (long)seconds * 1_000L +
            (long)milliseconds;

        return true;
    }

}
