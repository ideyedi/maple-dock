using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;

namespace MapleDock.App.Overview;

public sealed partial class OverviewView : UserControl
{
    public OverviewView() => InitializeComponent();

    private async void OnCopySummary(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not OverviewModel { SummaryText: { } text }) return;
        if (TopLevel.GetTopLevel(this)?.Clipboard is not { } clipboard) return;
        await clipboard.SetTextAsync(text);
        CopySummaryButton.Content = "요약 복사됨";
        await Task.Delay(TimeSpan.FromSeconds(1.5));
        CopySummaryButton.Content = "요약 복사";
    }
}
