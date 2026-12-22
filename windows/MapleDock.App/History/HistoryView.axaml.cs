using Avalonia.Controls;
using Avalonia.Interactivity;
using MapleDock.Core.Models;

namespace MapleDock.App.History;

public sealed partial class HistoryView : UserControl
{
    public HistoryView() => InitializeComponent();

    private void OnOpenDay(object? sender, RoutedEventArgs e)
    {
        if (DataContext is HistoryModel model && sender is Button { Tag: GameDate date })
        {
            model.OpenDay(date);
        }
    }
}
