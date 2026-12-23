using Avalonia.Controls;
using Avalonia.Interactivity;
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

    private void OnOpenDay(object? sender, RoutedEventArgs e)
    {
        if (DataContext is HistoryModel model && sender is Button { Tag: GameDate date })
        {
            model.OpenDay(date);
        }
    }
}
