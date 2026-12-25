using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using MapleDock.App.Characters;

namespace MapleDock.App.WeeklyBoss;

public sealed partial class WeeklyBossView : UserControl
{
    /// <summary>이보다 좁으면 이름과 받은 때 사이에 남은 보스를 쓸 자리가 없다.</summary>
    internal const double WideWidth = 700;

    // 켜 둔 채 15분이 지나거나 날이 바뀌면 버튼의 호출 수와 줄이 달라진다.
    private readonly DispatcherTimer recount = new() { Interval = TimeSpan.FromMinutes(1) };

    public WeeklyBossView()
    {
        InitializeComponent();
        recount.Tick += (_, _) => (DataContext as WeeklyBossModel)?.Show();
        FetchButton.LostFocus += OnButtonLostFocus;
        StopButton.LostFocus += OnButtonLostFocus;
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        Classes.Set("narrow", e.NewSize.Width < WideWidth);
    }

    protected override async void OnLoaded(RoutedEventArgs e)
    {
        base.OnLoaded(e);
        recount.Start();
        if (DataContext is not WeeklyBossModel { Opened: { } opened } model) return;
        model.Opened = null;
        // 다 읽으면 줄이 새로 놓인다.
        await model.Loading;
        RowList.UpdateLayout();
        this.GetVisualDescendants().OfType<Button>().FirstOrDefault(button => button.DataContext is WeeklyBossRow row && row.Character.Ocid == opened)?.Focus();
    }

    protected override void OnUnloaded(RoutedEventArgs e)
    {
        base.OnUnloaded(e);
        recount.Stop();
    }

    /// <summary>누른 버튼이 꺼지거나 숨어 초점을 잃었으면, 그 자리에 보이는 버튼으로 옮긴다.</summary>
    private void OnButtonLostFocus(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { IsEffectivelyEnabled: true, IsEffectivelyVisible: true }) return;
        Dispatcher.UIThread.Post(() => (StopButton.IsEffectivelyVisible ? StopButton : FetchButton).Focus());
    }

    private void OnSelectWorld(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string world }) (DataContext as WeeklyBossModel)?.SelectWorldCommand.Execute(world);
    }

    private void OnOpen(object? sender, RoutedEventArgs e)
    {
        if (sender is not Control { DataContext: WeeklyBossRow row } || DataContext is not WeeklyBossModel model) return;
        model.Opened = row.Character.Ocid;
        (this.FindAncestorOfType<Shell>()?.DataContext as MainModel)?.ShowScheduleCommand.Execute(row.Character.Ocid);
    }
}
