using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using MapleDock.App.Shared;

namespace MapleDock.App.Hexa;

public sealed partial class SchedulerView : UserControl
{
    /// <summary>보스로 내렸을 때의 자리. 내린 적이 없으면 null.</summary>
    private Vector? landed;
    /// <summary>목표 보스가 일정에 없어 보스의 제목으로 갔다. 새로 받은 일정에 있으면 그 칸으로 간다.</summary>
    private bool isMissing;

    public SchedulerView() => InitializeComponent();

    protected override void OnLoaded(RoutedEventArgs e)
    {
        base.OnLoaded(e);
        if (DataContext is not SchedulerModel { IsToBosses: true } model) return;
        model.IsToBosses = false;
        ShowSought();
    }

    private void OnShowBoss(object? sender, RoutedEventArgs e)
    {
        isMissing = false;
        ShowBosses();
    }

    /// <summary>목표 보스의 칸이 화면 가운데에 오게 내리고 초점도 옮긴다. 일정에 그 보스가 없으면 보스의 머리로 간다.</summary>
    private void ShowSought()
    {
        isMissing = SoughtTip is null;
        if (SoughtTip is not { } tip)
        {
            ShowBosses();
            return;
        }
        tip.Focus();
        tip.LostFocus -= OnTitleLostFocus;
        tip.LostFocus += OnTitleLostFocus;
        if (tip.TranslatePoint(default, (Visual)Scroller.Content!) is not { } place) return;
        Scroller.Offset = new Vector(0, Math.Max(0, place.Y - (Scroller.Viewport.Height - tip.Bounds.Height) / 2));
        landed = Scroller.Offset;
    }

    private TipButton? SoughtTip => SectionList.GetVisualDescendants().OfType<TipButton>()
        .FirstOrDefault(tip => tip.IsEffectivelyVisible && tip.FindAncestorOfType<ContentPresenter>() is { Content: SchedulerCell { IsSought: true } });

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
    /// 일정을 새로 받으면 묶음을 새로 놓아 제목이나 목표 보스의 초점이 사라진다. 새것에 돌려준다.
    /// 스탯이 오기 전에는 보스가 짧아 끝까지 내려가지 못하므로, 그사이 굴리지 않았으면 다시 내린다. 굴렸으면 보던 자리에 둔다.
    /// </summary>
    private void OnTitleLostFocus(object? sender, RoutedEventArgs e)
    {
        if (sender is not Control title || title.IsAttachedToVisualTree()) return;
        var (seen, hasMoved) = (Scroller.Offset, Scroller.Offset != landed);
        Dispatcher.UIThread.Post(() =>
        {
            if (TopLevel.GetTopLevel(this)?.FocusManager is not { } focus || focus.GetFocusedElement() is not null) return;
            if (title is TipButton || isMissing) ShowSought();
            else ShowBosses();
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

    /// <summary>걸러도 칸은 그대로 남으므로, 받지 못한 얼굴은 여기서 다시 받는다.</summary>
    private void OnFiltered(object? sender, RoutedEventArgs e)
    {
        foreach (var portrait in SectionList.GetVisualDescendants().OfType<BossPortrait>().Where(portrait => portrait.IsEffectivelyVisible)) portrait.LoadIfMissing();
    }
}
