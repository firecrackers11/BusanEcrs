using Avalonia.Controls;
using SpeedPlayerGui;

namespace SpeedPlayerGui.Views;

public partial class ExitConfirmDialog : Window
{
    public ExitConfirmDialog()
    {
        InitializeComponent();
    }

    private void OnPlayerExit(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
        => Close(ExitChoice.PlayerExit);

    private void OnSystemShutdown(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
        => Close(ExitChoice.SystemShutdown);

    private void OnCancel(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
        => Close(ExitChoice.Cancel);
}