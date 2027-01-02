using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using MapleDock.App.Growth;
using MapleDock.Core.Models;

namespace MapleDock.App.History;

public sealed partial class HistoryView : UserControl
{
    /// <summary>이보다 좁으면 부위와 전투력·프리셋 칸이 폭을 다 차지해 장비 이름이 남지 않는다.</summary>
    internal const double WideWidth = 680;

    public HistoryView() => InitializeComponent();

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        Classes.Set("narrow", e.NewSize.Width < WideWidth);
    }

    private void OnSelectRange(object? sender, RoutedEventArgs e)
    {
        if (DataContext is HistoryModel model && sender is Button { Tag: HistoryRange range })
        {
            model.SelectRangeCommand.Execute(range);
        }
    }

    /// <summary>그날의 줄을 화면 위로 올리고 초점을 그 줄의 버튼으로 옮긴다. 테두리가 보여야 어느 줄인지 안다.</summary>
    private void OnRevealDay(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not HistoryModel model || sender is not Button { Tag: GameDate date } || model.Reveal(date) is not (>= 0 and var at)) return;
        UpdateLayout();
        if (Days.ContainerFromIndex(at) is not { } row) return;
        row.GetVisualDescendants().OfType<Button>().First(button => Equals(button.Tag, date)).Focus(NavigationMethod.Tab);
        row.BringIntoView(new Rect(0, 0, row.Bounds.Width, Scroller.Viewport.Height));
    }

    private void OnOpenDay(object? sender, RoutedEventArgs e)
    {
        if (DataContext is HistoryModel model && sender is Button { Tag: GameDate date })
        {
            model.OpenDay(date);
        }
    }
}
