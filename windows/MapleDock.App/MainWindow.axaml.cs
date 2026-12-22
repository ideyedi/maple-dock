using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using MapleDock.App.Settings;

namespace MapleDock.App;

public sealed partial class MainWindow : Window
{
    // 켜 둔 채 날짜가 바뀌었는지 이만큼마다 본다.
    private readonly DispatcherTimer dayCheck = new() { Interval = TimeSpan.FromMinutes(10) };

    // 최대화한 채 닫아도 다음에 원래 크기로 돌아갈 수 있게, 보통 상태일 때의 자리를 따로 기억한다.
    private (PixelPoint Position, Size Size)? normal;

    // 최소화하기 전의 상태. 다시 앞으로 꺼낼 때 쓴다.
    private WindowState shownState = WindowState.Normal;

    public MainWindow()
    {
        InitializeComponent();
        PositionChanged += (_, _) => RememberNormal();
        Resized += (_, _) => RememberNormal();
        dayCheck.Tick += async (_, _) =>
        {
            if (DataContext is MainModel model) await model.RefreshIfDayChangedAsync();
        };
    }

    /// <summary>앱을 한 번 더 켰을 때, 이미 떠 있는 이 창을 앞으로 꺼낸다.</summary>
    public void BringToFront()
    {
        if (WindowState == WindowState.Minimized) WindowState = shownState;
        Activate();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == WindowStateProperty && WindowState != WindowState.Minimized) shownState = WindowState;
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (DataContext is MainModel { Placement: { } saved }) Restore(saved);
    }

    protected override async void OnLoaded(RoutedEventArgs e)
    {
        base.OnLoaded(e);
        if (DataContext is not MainModel model) return;
        dayCheck.Start();
        await model.OpenAsync();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        // 글자 칸이나 목록에 초점이 있어도 새로고침이 듣게 한다.
        if (e.Handled || DataContext is not MainModel model) return;
        if (e.Key == Key.F5 || (e.Key == Key.R && e.KeyModifiers == KeyModifiers.Control)) e.Handled = model.RefreshShown();
    }

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        base.OnClosing(e);
        dayCheck.Stop();
        if (DataContext is not MainModel model) return;
        RememberNormalNow();
        if (normal is not { } bounds) return;
        model.Placement = new WindowPlacement(
            bounds.Position.X, bounds.Position.Y, bounds.Size.Width, bounds.Size.Height, shownState == WindowState.Maximized);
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

    /// <summary>
    /// 최대화·최소화할 때는 창 상태가 바뀌기 전에 자리와 크기가 먼저 바뀌었다고 온다. 그때 적으면 화면 가득한 크기가
    /// 보통 크기로 남으므로, 상태까지 바뀐 뒤에 본다.
    /// </summary>
    private void RememberNormal() => Dispatcher.UIThread.Post(RememberNormalNow);

    private void RememberNormalNow()
    {
        if (WindowState == WindowState.Normal && IsVisible) normal = (Position, ClientSize);
    }
}
