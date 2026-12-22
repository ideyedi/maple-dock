using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using MapleDock.App.Settings;

namespace MapleDock.App;

public sealed partial class MainWindow : Window
{
    // 최대화한 채 닫아도 다음에 원래 크기로 돌아갈 수 있게, 보통 상태일 때의 자리를 따로 기억한다.
    private (PixelPoint Position, Size Size)? normal;

    public MainWindow()
    {
        InitializeComponent();
        PositionChanged += (_, _) => RememberNormal();
        Resized += (_, _) => RememberNormal();
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (DataContext is MainModel { Placement: { } saved }) Restore(saved);
    }

    protected override async void OnLoaded(RoutedEventArgs e)
    {
        base.OnLoaded(e);
        if (DataContext is MainModel model) await model.OpenAsync();
    }

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        base.OnClosing(e);
        if (DataContext is not MainModel model) return;
        RememberNormal();
        if (normal is not { } bounds) return;
        model.Placement = new WindowPlacement(
            bounds.Position.X, bounds.Position.Y, bounds.Size.Width, bounds.Size.Height, WindowState == WindowState.Maximized);
    }

    /// <summary>창을 보이기 전에 부른다. 저장한 자리가 지금의 화면 밖이면 크기만 되살리고 가운데에 띄운다.</summary>
    private void Restore(WindowPlacement saved)
    {
        Width = Math.Max(saved.Width, MinWidth);
        Height = Math.Max(saved.Height, MinHeight);
        var screens = Screens.All.Select(screen => (screen.WorkingArea.X, screen.WorkingArea.Y, screen.WorkingArea.Width, screen.WorkingArea.Height));
        if (saved.IsReachable(screens))
        {
            WindowStartupLocation = WindowStartupLocation.Manual;
            Position = new PixelPoint(saved.X, saved.Y);
        }
        if (saved.IsMaximized) WindowState = WindowState.Maximized;
    }

    private void RememberNormal()
    {
        if (WindowState == WindowState.Normal && IsVisible) normal = (Position, ClientSize);
    }
}
