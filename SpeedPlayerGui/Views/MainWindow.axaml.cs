using Avalonia.Controls;
using Avalonia.Input;
using SpeedPlayerGui.ViewModels;
using Avalonia.Interactivity;
using Avalonia.Controls.Primitives;
using System;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using System.Threading.Tasks;
using System.Reactive;
namespace SpeedPlayerGui.Views;

public partial class MainWindow : Window
{
    private IDisposable? _exitInteractionSub;
    private IDisposable? _closeAppSub; // [추가] 종료 요청 구독용
    private bool _canClose = false;    // [추가] 무한 루프 방지용 플래그

    public MainWindow()
    {
        InitializeComponent();
        
        // 윈도우 드래그 가능
        this.PointerPressed += Window_PointerPressed;

        DatePicker.AddHandler(InputElement.PointerPressedEvent,
            DatePicker_OnPointerPressed,
            RoutingStrategies.Tunnel);

        // ✅ X 버튼(창 닫기)도 동일하게 확인창 띄우기
        Closing += MainWindow_OnClosing;
        
        this.Opened += (_, _) =>
        {
            this.Focus(); // 최상위 Window에 포커스
        };
    }

    private async void MainWindow_OnClosing(object? sender, WindowClosingEventArgs e)
    {
        // 1. 일단 무조건 OS의 기본 닫기 동작을 취소합니다.
        // (사용자가 다이얼로그에서 무엇을 선택할지 아직 모르기 때문)
        e.Cancel = true;

        // 2. 종료 확인 다이얼로그 띄우기
        // e.Cancel = true 덕분에 윈도우가 살아있는 상태에서 안전하게 await 할 수 있습니다.
        var dlg = new ExitConfirmDialog(); // ExitConfirmDialog가 구현되어 있다고 가정
        var choice = await dlg.ShowDialog<ExitChoice>(this);

        // 3. 사용자가 '취소'를 누른 경우 -> 아무것도 안 하고 리턴 (창은 계속 열려 있음)
        if (choice == ExitChoice.Cancel)
        {
            return;
        }

        // 4. '종료' 또는 '시스템 종료'를 선택한 경우 -> ViewModel에 실행 위임
        if (DataContext is MainWindowViewModel vm)
        {
            // ViewModel의 커맨드를 즉시 실행 (Environment.Exit(0)가 호출됨)
            vm.ExitCommand.Execute(choice).Subscribe();
        }
    }

    private void Window_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            BeginMoveDrag(e);
        }
    }
    
    private void DatePicker_OnPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is CalendarDatePicker cdp)
        {
            cdp.IsDropDownOpen = true; // 드롭다운 캘린더 열기
            //e.Handled = true;
        }
    }

    private void DatePicker_OnSelectedDateChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (sender is not CalendarDatePicker cdp) return;

        var date = cdp.SelectedDate;          // ✅ 여기서 날짜를 꺼냄
        if (date is null) return;

        if (DataContext is MainWindowViewModel vm)
            vm.SelectDateCommand.Execute(date).Subscribe();

        //cdp.IsDropDownOpen = false;           // 선택 즉시 닫기(원하시면)
    }

    private void ButtonExit_OnClick(object? sender, RoutedEventArgs e)
    {
        this.Close();
    }
}
