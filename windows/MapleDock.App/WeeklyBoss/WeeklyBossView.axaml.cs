using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using MapleDock.App.Characters;

namespace MapleDock.App.WeeklyBoss;

public sealed partial class WeeklyBossView : UserControl
{
    /// <summary>이보다 좁으면 이름과 받은 때 사이에 남은 보스를 쓸 자리가 없다.</summary>
    internal const double WideWidth = 700;

    public WeeklyBossView() => InitializeComponent();

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        Classes.Set("narrow", e.NewSize.Width < WideWidth);
    }

    private void OnSelectWorld(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string world }) (DataContext as WeeklyBossModel)?.SelectWorldCommand.Execute(world);
    }

    private void OnOpen(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: WeeklyBossRow row }) (this.FindAncestorOfType<Shell>()?.DataContext as MainModel)?.ShowScheduleCommand.Execute(row.Character.Ocid);
    }
}
