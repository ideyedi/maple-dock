using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using MapleDock.Core.Models;

namespace MapleDock.App.Growth;

public sealed partial class GrowthView : UserControl
{
    public GrowthView() => InitializeComponent();

    private void OnSelectRange(object? sender, RoutedEventArgs e)
    {
        if (DataContext is GrowthModel model && sender is Button { Tag: HistoryRange range })
        {
            model.SelectRangeCommand.Execute(range);
        }
    }

    /// <summary>이날 보기가 차트보다 앞에 있어 다음 Tab 으로는 닿지 않는다. 고른 날은 Enter 로도 연다.</summary>
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e is not { Key: Key.Enter, KeyModifiers: KeyModifiers.None, Source: GrowthChartCanvas { Pick.Picked: { } day } } || DataContext is not GrowthModel model) return;
        model.OpenDay(day);
        e.Handled = true;
    }

    private void OnOpenDay(object? sender, RoutedEventArgs e)
    {
        if (DataContext is GrowthModel model && sender is Button { Tag: GameDate date }) model.OpenDay(date);
    }
}
