using Avalonia.Controls;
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

    private void OnOpenDay(object? sender, RoutedEventArgs e)
    {
        if (DataContext is GrowthModel model && sender is Button { Tag: GameDate date }) model.OpenDay(date);
    }
}
