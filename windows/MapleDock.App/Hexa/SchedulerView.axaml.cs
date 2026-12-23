using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;

namespace MapleDock.App.Hexa;

public sealed partial class SchedulerView : UserControl
{
    public SchedulerView() => InitializeComponent();

    /// <summary>보스는 맨 아래의 묶음이다. 그 머리가 화면 위에 오게 내린다.</summary>
    private void OnShowBoss(object? sender, RoutedEventArgs e)
    {
        if (SectionList.ContainerFromIndex(SectionList.ItemCount - 1) is { } boss
            && boss.TranslatePoint(default, (Visual)Scroller.Content!) is { } place)
        {
            Scroller.Offset = new Vector(0, place.Y - 8);
        }
    }

    private void OnSelectBossFilter(object? sender, RoutedEventArgs e)
    {
        if (this.DataContext is SchedulerModel model && sender is Button { Tag: BossFilter filter })
        {
            model.SelectBossFilterCommand.Execute(filter);
        }
    }
}
