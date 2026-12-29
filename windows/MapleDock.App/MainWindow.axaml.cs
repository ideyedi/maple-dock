using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform;
using Avalonia.Threading;
using MapleDock.App.Settings;
using MapleDock.App.Shared;

namespace MapleDock.App;

public sealed partial class MainWindow : Window
{
    // 켜 둔 채 날짜가 바뀌었는지 이만큼마다 본다.
    private readonly DispatcherTimer dayCheck = new() { Interval = TimeSpan.FromMinutes(10) };

    // 최대화한 채 닫아도 다음에 원래 크기로 돌아갈 수 있게, 보통 상태일 때의 자리를 따로 기억한다.
    private (PixelPoint Position, Size Size)? normal;

    // 최소화하기 전의 상태. 다시 앞으로 꺼낼 때 쓴다.
    private WindowState shownState = WindowState.Normal;

    // 배율이 다른 모니터에 놓이며 깎이는 폭은 창 테두리만큼이다. 이보다 크게 다르면 사용자가 바꾼 크기로 본다.
    private const double RoundingSlack = 16;

    // 제목 표시줄과 테두리의 몫. 창의 크기에는 들지 않는다. 윈도우 11 의 제목 표시줄은 31쯤이고 조금 넉넉히 둔다.
    private const double TitleBarHeight = 40;

    // 가장 낮은 제목 표시줄(Mac). 세로를 꽉 채웠던 창을 되살릴 때는 이만큼만 남아도 화면에 들어 있던 것으로 본다.
    private const double LowestTitleBarHeight = 28;

    // 되살릴 크기. 창이 보통 상태로 화면에 놓인 뒤 한 번 더 맞춘다.
    private Size? pendingSize;

    /// <summary>윈도우는 Ctrl, Mac 은 ⌘.</summary>
    private static KeyModifiers CommandKey =>
        Avalonia.Application.Current?.PlatformSettings?.HotkeyConfiguration.CommandModifiers ?? KeyModifiers.Control;

    public MainWindow()
    {
        InitializeComponent();
        FocusKeeper.Attach(this);
        PositionChanged += (_, _) => RememberNormal();
        Resized += (_, _) => RememberNormal();
        Activated += async (_, _) =>
        {
            if (DataContext is MainModel model) await model.RefreshOldScheduleAsync();
        };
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
        if (change.Property != WindowStateProperty) return;
        if (WindowState != WindowState.Minimized) shownState = WindowState;
        // 최대화한 채 켰으면 보통 크기로 돌아오는 첫 순간에 맞춘다.
        if (WindowState == WindowState.Normal) Dispatcher.UIThread.Post(ApplyPendingSize);
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (DataContext is MainModel { Placement: { } saved }) Restore(saved);
        // 저장소를 열지 못했을 때의 안내도 화면 안에 띄운다.
        else if (DataContext is not null) FitTo(StartScreen);
    }

    protected override async void OnLoaded(RoutedEventArgs e)
    {
        base.OnLoaded(e);
        ApplyPendingSize();
        if (DataContext is not MainModel model) return;
        dayCheck.Start();
        await model.OpenAsync();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        // 글자 칸이나 목록에 초점이 있어도 새로고침이 듣게 한다.
        if (e.Handled || DataContext is not MainModel model) return;
        if (e.Key == Key.F5 || (e.Key == Key.R && e.KeyModifiers == CommandKey)) e.Handled = model.RefreshShown();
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

    /// <summary>자리를 정하지 않았을 때 Avalonia 가 창을 가운데에 놓는 화면.</summary>
    private Screen? StartScreen => Screens.ScreenFromPoint(Position) ?? Screens.Primary;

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
            FitTo(Screens.ScreenFromBounds(new PixelRect(saved.X, saved.Y, (int)Width, (int)Height)), LowestTitleBarHeight);
        }
        else
        {
            FitTo(StartScreen, LowestTitleBarHeight);
        }
        pendingSize = new Size(Width, Height);
        if (saved.IsMaximized) WindowState = WindowState.Maximized;
    }

    /// <summary>
    /// 창을 보이기 전에 부른다. 화면보다 크면 Avalonia 가 가운데에 놓으며 제목 표시줄을 화면 위로 밀어, 끌거나 닫을 수 없다.
    /// 배율을 크게 써 가장 작은 크기도 들어가지 않으면 그 화면만큼 더 줄인다.
    /// </summary>
    /// <param name="lowestTitleBar">높이에 이것을 더해도 화면에 들면 줄이지 않는다.</param>
    private void FitTo(Screen? screen, double lowestTitleBar = TitleBarHeight)
    {
        if (screen is null) return;
        var area = screen.WorkingArea.Size.ToSize(screen.Scaling);
        var room = new Size(Math.Floor(area.Width), Math.Floor(area.Height - TitleBarHeight));
        MinWidth = Math.Min(MinWidth, room.Width);
        MinHeight = Math.Min(MinHeight, room.Height);
        Width = Math.Min(Width, room.Width);
        if (Height + lowestTitleBar > area.Height) Height = Math.Min(Height, room.Height);
    }

    /// <summary>
    /// 보이기 전에 넣은 크기는 그때 잡힌 배율로 셈한 것이다. 배율이 다른 모니터가 있으면 창이 제자리에 놓이면서
    /// 환산하다 조금 깎여, 켤 때마다 창이 2픽셀씩 줄었다. 놓인 뒤의 배율로 한 번 더 맞춘다.
    /// </summary>
    private void ApplyPendingSize()
    {
        if (pendingSize is not { } size || WindowState != WindowState.Normal || !IsVisible) return;
        pendingSize = null;
        if (ClientSize == size) return;
        // 최대화한 채 켜서 화면 절반에 붙이는 식으로 곧바로 다른 크기를 줬으면 그대로 둔다.
        if (Math.Abs(ClientSize.Width - size.Width) > RoundingSlack || Math.Abs(ClientSize.Height - size.Height) > RoundingSlack) return;
        Width = size.Width;
        Height = size.Height;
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
