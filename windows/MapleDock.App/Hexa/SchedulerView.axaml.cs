using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using MapleDock.App.Shared;

namespace MapleDock.App.Hexa;

public sealed partial class SchedulerView : UserControl
{
    /// <summary>보스로 내렸을 때의 자리. 내린 적이 없으면 null.</summary>
    private Vector? landed;

    public SchedulerView() => InitializeComponent();

    protected override void OnLoaded(RoutedEventArgs e)
    {
        base.OnLoaded(e);
        if (DataContext is not SchedulerModel { IsToBosses: true } model) return;
        model.IsToBosses = false;
        ShowBosses();
    }

    private void OnShowBoss(object? sender, RoutedEventArgs e) => ShowBosses();

    /// <summary>보스는 맨 아래의 묶음이다. 그 머리가 화면 위에 오게 내리고 초점도 옮긴다. 보스가 없으면 그대로 둔다.</summary>
    private void ShowBosses()
    {
        if (BossTitle is not { } title) return;
        // 초점을 받으면 화면이 굴러가므로 자리는 그 뒤에 정한다.
        title.Focus();
        if (SectionList.ContainerFromIndex(SectionList.ItemCount - 1)?.TranslatePoint(default, (Visual)Scroller.Content!) is not { } place) return;
        Scroller.Offset = new Vector(0, place.Y - 8);
        landed = Scroller.Offset;
    }

    private TextBlock? BossTitle => SectionList.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault(text => text is { Focusable: true, DataContext: SchedulerSectionModel });

    /// <summary>
    /// 일정을 새로 받으면 묶음을 새로 놓아 제목의 초점이 사라진다. 새 제목에 돌려준다.
    /// 스탯이 오기 전에는 보스가 짧아 끝까지 내려가지 못하므로, 그사이 굴리지 않았으면 다시 내린다. 굴렸으면 보던 자리에 둔다.
    /// </summary>
    private void OnTitleLostFocus(object? sender, RoutedEventArgs e)
    {
        if (sender is not Control title || title.IsAttachedToVisualTree()) return;
        var (seen, hasMoved) = (Scroller.Offset, Scroller.Offset != landed);
        Dispatcher.UIThread.Post(() =>
        {
            if (TopLevel.GetTopLevel(this)?.FocusManager is not { } focus || focus.GetFocusedElement() is not null) return;
            ShowBosses();
            if (hasMoved) Scroller.Offset = seen;
        }, DispatcherPriority.Loaded);
    }

    private void OnSelectBossFilter(object? sender, RoutedEventArgs e)
    {
        if (this.DataContext is SchedulerModel model && sender is Button { Tag: BossFilter filter })
        {
            model.SelectBossFilterCommand.Execute(filter);
            OnFiltered(sender, e);
        }
    }

    /// <summary>폭을 고르게 나눠 물약을 놓는다. 창이 가장 작을 때 옥션을 옆에 열어도 두 칸은 들어간다.</summary>
    private void OnPotionsSized(object? sender, SizeChangedEventArgs e)
    {
        const double minWidth = 176;
        if (sender is not ItemsControl { ItemsPanelRoot: WrapPanel panel }) return;
        var columns = Math.Max(2, (int)((e.NewSize.Width + panel.ItemSpacing) / (minWidth + panel.ItemSpacing)));
        panel.ItemWidth = Math.Floor((e.NewSize.Width + panel.ItemSpacing) / columns - panel.ItemSpacing);
    }

    private void OnPickCheap(object? sender, RoutedEventArgs e) => (this.DataContext as SchedulerModel)?.PickCheapCommand.Execute(null);

    private void OnPickNone(object? sender, RoutedEventArgs e) => (this.DataContext as SchedulerModel)?.PickNoneCommand.Execute(null);

    /// <summary>걸러도 칸은 그대로 남으므로, 받지 못한 얼굴은 여기서 다시 받는다.</summary>
    private void OnFiltered(object? sender, RoutedEventArgs e)
    {
        foreach (var portrait in SectionList.GetVisualDescendants().OfType<BossPortrait>().Where(portrait => portrait.IsEffectivelyVisible)) portrait.LoadIfMissing();
    }
}
