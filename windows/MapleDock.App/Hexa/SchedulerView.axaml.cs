using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using MapleDock.App.Shared;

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
            OnFiltered(sender, e);
        }
    }

    private void OnPickCheap(object? sender, RoutedEventArgs e) => (this.DataContext as SchedulerModel)?.PickCheapCommand.Execute(null);

    private void OnPickNone(object? sender, RoutedEventArgs e) => (this.DataContext as SchedulerModel)?.PickNoneCommand.Execute(null);

    /// <summary>걸러도 칸은 그대로 남으므로, 받지 못한 얼굴은 여기서 다시 받는다.</summary>
    private void OnFiltered(object? sender, RoutedEventArgs e)
    {
        foreach (var portrait in SectionList.GetVisualDescendants().OfType<BossPortrait>().Where(portrait => portrait.IsEffectivelyVisible)) portrait.LoadIfMissing();
    }
}
