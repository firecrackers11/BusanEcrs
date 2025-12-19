using ReactiveUI;
using System;
using System.Reactive;
using System.Threading.Tasks;
using SpeedPlayerGui.Services;
using SpeedPlayer.Shared.Models;
using Avalonia.Media;
using System.Linq;
using System.Reactive.Linq;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia;
using Avalonia.Threading;
using System.Globalization;

namespace SpeedPlayerGui.ViewModels;

public class MainWindowViewModel : ViewModelBase
{
    private readonly GuiInputAdapter _inputAdapter;
    private readonly GuiSink _sink;
    private readonly ControllerClient _client;

    // 상태 프로퍼티
    private int _selectedDateInt = int.Parse(DateTime.Now.ToString("yyyyMMdd"));
    private string _selectedDate = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
    private int _selectedRound;
    private int _selectedLap;
    private int _selectedCorner;
    private int _selectedCamera; // 비트 플래그: bit 0~5 = Camera 1~6
    private int _selectedPlayer;
    private bool _isRecording;
    private bool _isPlaying;
    private bool _isPaused;
    private string _elapsedTime = "00:00:00:00";
    private long _currentFrame;
    private long _startFrame;
    private long _endFrame = 100000;
    private bool _isConnected;
    private string _connectionStatus = "연결 중...";
    private string _statusMessage = "";
    private IBrush _statusMessageColor = Brushes.White;
    private bool _suppressDateSend;
    private string _recordingElapsed = "00:00.00";
    private readonly DispatcherTimer _recordingTimer;
    private bool _wasRecording;
    private long _recordingBaseMs;              // 서버에서 받은 기준 ms
    private DateTime _recordingBaseWallClock;    // 이 기준 ms를 받은 시각 (벽시계)
    private string _cornerData;
    
    public Interaction<Unit, Unit> CloseAppRequest { get; } = new();
    public Interaction<Unit, SpeedPlayerGui.ExitChoice> ConfirmExit { get; } = new();

    public MainWindowViewModel()
    {
        // 서비스 초기화
        _inputAdapter = new GuiInputAdapter(null!); // 잠시 후 재설정
        _sink = new GuiSink();
        _client = new ControllerClient("http://127.0.0.1:50051", _sink);

        // GuiInputAdapter에 클라이언트 연결
        typeof(GuiInputAdapter)
            .GetField("_client", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
            .SetValue(_inputAdapter, _client);

        // 상태 수신 이벤트 연결
        _sink.StateReceived += OnStateReceived;

        // [추가] 연결 상태 변경 이벤트 구독
        _client.ConnectionStatusChanged += OnConnectionStatusChanged;

        InitializeCommands();

        // [수정] 기존 ConnectToHost() 호출 대신 루프 시작 요청
        _client.StartConnectionLoop();
        
        // 녹화 시간 갱신용 타이머
        _recordingTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(50) // 1/100초 표시면 10~50ms 정도로 충분
        };
        _recordingTimer.Tick += OnRecordingTimerTick;

        // [수정] 기존 ConnectToHost() 호출 대신 루프 시작 요청
        _client.StartConnectionLoop();
    }

    private void OnConnectionStatusChanged(bool isConnected)
    {
        // UI 스레드에서 실행 보장
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            IsConnected = isConnected;
            if (isConnected)
            {
                ConnectionStatus = "연결됨";
                ShowStatusMessage("Host에 연결되었습니다", true);
            }
            else
            {
                ConnectionStatus = "연결 끊김 (재접속 중...)";
                ShowStatusMessage("서버와의 연결이 끊어졌습니다.", false);
            }
        });
    }

    private void InitializeCommands()
    {
        // RxApp.MainThreadScheduler를 사용하여 모든 Command가 UI 스레드에서 실행되도록 보장
        SelectDateCommand = ReactiveCommand.Create<DateTimeOffset?>(date =>
        {
            if (date is null) return;

            // UI 표시용(기존 string 프로퍼티 유지)
            SelectedDate = date.Value.ToString("yyyy-MM-dd");
            // 서버 전송용: int(yyyymmdd)로 보내면 기존 패턴과 동일 (round/lap처럼 int)
            var yyyymmdd = int.Parse(date.Value.ToString("yyyyMMdd"));
            _selectedDateInt = yyyymmdd;
            _inputAdapter.Send(ControlCommandId.SelectDate, yyyymmdd);
        }, outputScheduler: RxApp.MainThreadScheduler);

        // Selection Commands - object를 받아서 int로 변환
        SelectRoundCommand = ReactiveCommand.Create<object>(param =>
        {
            var round = param is int i ? i : int.Parse(param?.ToString() ?? "0");
            _inputAdapter.Send(ControlCommandId.SelectRound, round);
        }, outputScheduler: RxApp.MainThreadScheduler);

        SelectLapCommand = ReactiveCommand.Create<object>(param =>
        {
            var lap = param is int i ? i : int.Parse(param?.ToString() ?? "0");
            _inputAdapter.Send(ControlCommandId.SelectLap, lap);
        }, outputScheduler: RxApp.MainThreadScheduler);

        SelectCornerCommand = ReactiveCommand.Create<object>(param =>
        {
            var corner = param is int i ? i : int.Parse(param?.ToString() ?? "0");
            _inputAdapter.Send(ControlCommandId.SelectCorner, corner);
        }, outputScheduler: RxApp.MainThreadScheduler);

        SelectCameraCommand = ReactiveCommand.Create<object>(param =>
        {
            var camera = param is int i ? i : int.Parse(param?.ToString() ?? "0");
            // 서버에 카메라 번호 전송 (서버에서 비트 플래그 토글 처리)
            _inputAdapter.Send(ControlCommandId.SelectCamera, camera);
        }, outputScheduler: RxApp.MainThreadScheduler);

        AllCameraCommand = ReactiveCommand.Create(() =>
            _inputAdapter.Send(ControlCommandId.AllCamera), outputScheduler: RxApp.MainThreadScheduler);

        SelectPlayerCommand = ReactiveCommand.Create<object>(param =>
        {
            //var player = param is int i ? i : int.Parse(param?.ToString() ?? "0");
            //_inputAdapter.Send(ControlCommandId.SelectPlayer, player);
        }, outputScheduler: RxApp.MainThreadScheduler);

        // Playback Commands
        TogglePlaybackCommand = ReactiveCommand.Create(() =>
            _inputAdapter.Send(ControlCommandId.TogglePlayback), outputScheduler: RxApp.MainThreadScheduler);
        PlayCommand = ReactiveCommand.Create(() =>
            _inputAdapter.Send(ControlCommandId.Play), outputScheduler: RxApp.MainThreadScheduler);
        StopCommand = ReactiveCommand.Create(() =>
            _inputAdapter.Send(ControlCommandId.Stop), outputScheduler: RxApp.MainThreadScheduler);
        PauseCommand = ReactiveCommand.Create(() =>
            _inputAdapter.Send(ControlCommandId.Pause), outputScheduler: RxApp.MainThreadScheduler);
        FastForwardCommand = ReactiveCommand.Create(() =>
            _inputAdapter.Send(ControlCommandId.FastForward), outputScheduler: RxApp.MainThreadScheduler);
        FastBackwardCommand = ReactiveCommand.Create(() =>
            _inputAdapter.Send(ControlCommandId.Rewind), outputScheduler: RxApp.MainThreadScheduler);
        StepForwardCommand = ReactiveCommand.Create(() =>
            _inputAdapter.Send(ControlCommandId.StepForward), outputScheduler: RxApp.MainThreadScheduler);
        StepBackwardCommand = ReactiveCommand.Create(() =>
            _inputAdapter.Send(ControlCommandId.StepBackward), outputScheduler: RxApp.MainThreadScheduler);
        
        SpeedUpCommand = ReactiveCommand.Create(() =>
            _inputAdapter.Send(ControlCommandId.MiddleForward), outputScheduler: RxApp.MainThreadScheduler);
        SpeedDownCommand = ReactiveCommand.Create(() =>
            _inputAdapter.Send(ControlCommandId.MiddleBackward), outputScheduler: RxApp.MainThreadScheduler);
        
        RecordCommand = ReactiveCommand.Create(() =>
        {
            _inputAdapter.Send(ControlCommandId.Record);
        }, outputScheduler: RxApp.MainThreadScheduler);

        RecordCommandStop = ReactiveCommand.Create(() =>
        {
            _inputAdapter.Send(ControlCommandId.RecordStop);
        }, outputScheduler: RxApp.MainThreadScheduler);

        // Mark Commands
        MarkInCommand = ReactiveCommand.Create(() =>
            _inputAdapter.Send(ControlCommandId.ResetGame), outputScheduler: RxApp.MainThreadScheduler);
        MarkOutCommand = ReactiveCommand.Create(() =>
            _inputAdapter.Send(ControlCommandId.StartGame), outputScheduler: RxApp.MainThreadScheduler);
        MarkClearCommand = ReactiveCommand.Create(() =>
            _inputAdapter.Send(ControlCommandId.MarkClear), outputScheduler: RxApp.MainThreadScheduler);

        // GUI Only Commands
        SeekCommand = ReactiveCommand.Create<long>(frame =>
            _inputAdapter.Seek(frame), outputScheduler: RxApp.MainThreadScheduler);
        ZoomInCommand = ReactiveCommand.Create(() =>
            _inputAdapter.Send(ControlCommandId.ZoomIn), outputScheduler: RxApp.MainThreadScheduler);
        ZoomOutCommand = ReactiveCommand.Create(() =>
            _inputAdapter.Send(ControlCommandId.ZoomOut), outputScheduler: RxApp.MainThreadScheduler);

        ExitCommand = ReactiveCommand.Create<SpeedPlayerGui.ExitChoice>(choice =>
        {
            if (choice == SpeedPlayerGui.ExitChoice.Cancel)
                return;

            // 1) 서버에 전달 (여기서는 CommandId를 새로 추가한다고 가정)
            // switch (choice)
            // {
            //     case SpeedPlayerGui.ExitChoice.PlayerExit:
            //         _inputAdapter.Send(ControlCommandId.PlayerExit);
            //         break;
            //
            //     case SpeedPlayerGui.ExitChoice.SystemShutdown:
            //         _inputAdapter.Send(ControlCommandId.SystemShutdown);
            //         break;
            // }

            // 2) 리소스 정리
            _client?.Dispose();
            _inputAdapter?.Dispose();

            Environment.Exit(0);
        }, outputScheduler: RxApp.MainThreadScheduler);
    }

    #region Properties

    public string SelectedDate
    {
        get => _selectedDate;
        set => this.RaiseAndSetIfChanged(ref _selectedDate, value);
    }

    public int SelectedRound
    {
        get => _selectedRound;
        set => this.RaiseAndSetIfChanged(ref _selectedRound, value);
    }

    public int SelectedLap
    {
        get => _selectedLap;
        set => this.RaiseAndSetIfChanged(ref _selectedLap, value);
    }

    public int SelectedCorner
    {
        get => _selectedCorner;
        set => this.RaiseAndSetIfChanged(ref _selectedCorner, value);
    }

    public int SelectedCamera
    {
        get => _selectedCamera;
        set
        {
            this.RaiseAndSetIfChanged(ref _selectedCamera, value);
            // 개별 카메라 속성 변경 알림
            this.RaisePropertyChanged(nameof(IsCamera1Selected));
            this.RaisePropertyChanged(nameof(IsCamera2Selected));
            this.RaisePropertyChanged(nameof(IsCamera3Selected));
            this.RaisePropertyChanged(nameof(IsCamera4Selected));
            this.RaisePropertyChanged(nameof(IsCamera5Selected));
            this.RaisePropertyChanged(nameof(IsCamera6Selected));
        }
    }

    // 개별 카메라 선택 상태 (비트 플래그 체크)
    public bool IsCamera1Selected
    {
        get => (_selectedCamera & (1 << 0)) != 0;
    }

    public bool IsCamera2Selected
    {
        get => (_selectedCamera & (1 << 1)) != 0;
    }

    public bool IsCamera3Selected
    {
        get => (_selectedCamera & (1 << 2)) != 0;
    }

    public bool IsCamera4Selected
    {
        get => (_selectedCamera & (1 << 3)) != 0;
    }

    public bool IsCamera5Selected
    {
        get => (_selectedCamera & (1 << 4)) != 0;
    }

    public bool IsCamera6Selected
    {
        get => (_selectedCamera & (1 << 5)) != 0;
    }

    public int SelectedPlayer
    {
        get => _selectedPlayer;
        set => this.RaiseAndSetIfChanged(ref _selectedPlayer, value);
    }

    public bool IsRecording
    {
        get => _isRecording;
        set => this.RaiseAndSetIfChanged(ref _isRecording, value);
    }

    public bool IsPlaying
    {
        get => _isPlaying;
        set => this.RaiseAndSetIfChanged(ref _isPlaying, value);
    }

    public bool IsPaused
    {
        get => _isPaused;
        set => this.RaiseAndSetIfChanged(ref _isPaused, value);
    }

    public string ElapsedTime
    {
        get => _elapsedTime;
        set => this.RaiseAndSetIfChanged(ref _elapsedTime, value);
    }
    
    public string RecordingElapsed
    {
        get => _recordingElapsed;
        set => this.RaiseAndSetIfChanged(ref _recordingElapsed, value);
    }

    public long CurrentFrame
    {
        get => _currentFrame;
        set => this.RaiseAndSetIfChanged(ref _currentFrame, value);
    }

    public long StartFrame
    {
        get => _startFrame;
        set => this.RaiseAndSetIfChanged(ref _startFrame, value);
    }

    public long EndFrame
    {
        get => _endFrame;
        set => this.RaiseAndSetIfChanged(ref _endFrame, value);
    }

    public bool IsConnected
    {
        get => _isConnected;
        set => this.RaiseAndSetIfChanged(ref _isConnected, value);
    }

    public string ConnectionStatus
    {
        get => _connectionStatus;
        set => this.RaiseAndSetIfChanged(ref _connectionStatus, value);
    }

    public string StatusMessage
    {
        get => _statusMessage;
        set => this.RaiseAndSetIfChanged(ref _statusMessage, value);
    }

    public IBrush StatusMessageColor
    {
        get => _statusMessageColor;
        set => this.RaiseAndSetIfChanged(ref _statusMessageColor, value);
    }
    
    public string CornerData
    {
        get => _cornerData;
        set => this.RaiseAndSetIfChanged(ref _cornerData, value);
    }
    #endregion

    #region Commands

    public ReactiveCommand<DateTimeOffset?, Unit> SelectDateCommand { get; private set; } = null!;
    public ReactiveCommand<object, Unit> SelectRoundCommand { get; private set; } = null!;
    public ReactiveCommand<object, Unit> SelectLapCommand { get; private set; } = null!;
    public ReactiveCommand<object, Unit> SelectCornerCommand { get; private set; } = null!;
    public ReactiveCommand<object, Unit> SelectCameraCommand { get; private set; } = null!;
    public ReactiveCommand<Unit, Unit> AllCameraCommand { get; private set; } = null!;
    public ReactiveCommand<object, Unit> SelectPlayerCommand { get; private set; } = null!;

    public ReactiveCommand<Unit, Unit> TogglePlaybackCommand { get; private set; } = null!;
    public ReactiveCommand<Unit, Unit> PlayCommand { get; private set; } = null!;
    public ReactiveCommand<Unit, Unit> StopCommand { get; private set; } = null!;
    public ReactiveCommand<Unit, Unit> PauseCommand { get; private set; } = null!;
    public ReactiveCommand<Unit, Unit> FastForwardCommand { get; private set; } = null!;
    public ReactiveCommand<Unit, Unit> FastBackwardCommand { get; private set; } = null!;
    public ReactiveCommand<Unit, Unit> StepForwardCommand { get; private set; } = null!;
    public ReactiveCommand<Unit, Unit> StepBackwardCommand { get; private set; } = null!;
    public ReactiveCommand<Unit, Unit> SpeedUpCommand { get; private set; } = null!;
    public ReactiveCommand<Unit, Unit> SpeedDownCommand { get; private set; } = null!;
    public ReactiveCommand<Unit, Unit> RecordCommand { get; private set; } = null!;
    public ReactiveCommand<Unit, Unit> RecordCommandStop { get; private set; } = null!;

    public ReactiveCommand<Unit, Unit> MarkInCommand { get; private set; } = null!;
    public ReactiveCommand<Unit, Unit> MarkOutCommand { get; private set; } = null!;
    public ReactiveCommand<Unit, Unit> MarkClearCommand { get; private set; } = null!;

    // GUI Only
    public ReactiveCommand<long, Unit> SeekCommand { get; private set; } = null!;
    public ReactiveCommand<Unit, Unit> ZoomInCommand { get; private set; } = null!;
    public ReactiveCommand<Unit, Unit> ZoomOutCommand { get; private set; } = null!;

    public ReactiveCommand<SpeedPlayerGui.ExitChoice, Unit> ExitCommand { get; private set; } = null!;

    #endregion

    // private async Task ConnectToHost()
    // {
    //     try
    //     {
    //         await _client.ConnectAsync();
    //         // 이제 그냥 호출해도 UpdateStatus 내부에서 알아서 처리함
    //         ShowStatusMessage("Host에 연결되었습니다", true);
    //
    //         // 단, 다른 프로퍼티(IsConnected 등)는 여전히 Post로 감싸야 함
    //         Avalonia.Threading.Dispatcher.UIThread.Post(() =>
    //         {
    //             IsConnected = true;
    //             ConnectionStatus = "연결됨";
    //         });
    //     }
    //     catch (Exception ex)
    //     {
    //         ShowStatusMessage($"연결 실패: {ex.Message}", false);
    //         Avalonia.Threading.Dispatcher.UIThread.Post(() =>
    //         {
    //             IsConnected = false;
    //             ConnectionStatus = "연결 실패";
    //         });
    //     }
    // }

    private void OnStateReceived(AppStateSnapshot state)
    {
        // GuiSink.OnState()에서 이미 Dispatcher.UIThread.Post()로 감싸서 호출하므로
        // 여기서는 직접 속성 업데이트
        if (state != null)
        {
            SelectedRound = state.SelectedRound;
            SelectedLap = state.SelectedLap;
            SelectedCorner = state.SelectedCorner;
            SelectedCamera = state.SelectedCamera;
            SelectedPlayer = state.SelectedPlayer;
            IsRecording = state.IsRecording;
            IsPlaying = state.IsPlaying;
            IsPaused = state.IsPaused;
            ElapsedTime = FormatTimecode(state.ElapsedTime);

            // ---- 녹화 시간 처리 ----
            // RecordingStartTime 을 "현재까지 진행된 ms" 로 가정
            if (state.IsRecording)
            {
                // 새로 녹화 시작했거나 서버 기준값이 바뀐 경우 기준 재설정
                if (!_wasRecording || state.RecordingStartTime != _recordingBaseMs)
                {
                    _recordingBaseMs = state.RecordingStartTime;
                    _recordingBaseWallClock = DateTime.UtcNow;

                    if (!_recordingTimer.IsEnabled)
                        _recordingTimer.Start();
                }
            }
            else
            {
                // 방금 막 녹화가 끝난 경우 서버 값으로 최종 정리
                if (_wasRecording)
                {
                    _recordingTimer.Stop();
                    RecordingElapsed = FormatTimecode(state.RecordingStartTime);
                }
            }

            _wasRecording = state.IsRecording;

            CornerData = state.CornerData;
            
            if (_selectedDateInt != state.SelectedDate)
            {
                if (DateTime.TryParseExact(state.SelectedDate.ToString(), "yyyyMMdd", 
                        CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime selectedDate))
                {
                    _selectedDateInt = state.SelectedDate;
                    SelectedDate = selectedDate.ToString("yyyy-MM-dd");
                }
            }
        }
    }

    private void ShowStatusMessage(string message, bool success)
    {
        UpdateStatus(message, success);
    }

    private void UpdateStatus(string message, bool success)
    {
        // [핵심 수정] 현재 스레드가 UI 스레드가 아니면, UI 스레드로 작업을 보냅니다.
        if (!Avalonia.Threading.Dispatcher.UIThread.CheckAccess())
        {
            Avalonia.Threading.Dispatcher.UIThread.Post(() => UpdateStatus(message, success));
            return;
        }

        // --- 여기부터는 안전하게 UI 스레드임이 보장됩니다 ---
        StatusMessage = message;
        StatusMessageColor = success ? Brushes.Lime : Brushes.OrangeRed;

        // 3초 뒤 메시지 지우기
        // (Task.Delay 후에도 스레드가 바뀔 수 있으므로 다시 Post 사용)
        Task.Delay(3000).ContinueWith(_ =>
        {
            Avalonia.Threading.Dispatcher.UIThread.Post(() => StatusMessage = "");
        });
    }

    private string FormatTimecode(long ms)
    {
        if (ms < 0) ms = 0;
        var ts = TimeSpan.FromMilliseconds(ms);

        // 00:00.00 (mm:ss.ff)
        int mm = (int)ts.TotalMinutes;
        int ss = ts.Seconds;
        int ff = ts.Milliseconds / 10; // 1/100초

        return $"{mm:00}:{ss:00}.{ff:00}";
    }
    
    private void OnRecordingTimerTick(object? sender, EventArgs e)
    {
        // 녹화 중이 아니면 타이머 정지
        if (!_isRecording)
        {
            _recordingTimer.Stop();
            return;
        }

        // 현재 시각 기준으로 얼마나 흘렀는지 계산
        var delta = DateTime.UtcNow - _recordingBaseWallClock;
        if (delta < TimeSpan.Zero)
            delta = TimeSpan.Zero;

        var currentMs = _recordingBaseMs + (long)delta.TotalMilliseconds;
        RecordingElapsed = FormatTimecode(currentMs);
    }
}