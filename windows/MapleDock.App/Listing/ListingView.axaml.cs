using Avalonia.Controls;
using Avalonia.Interactivity;
using MapleDock.Core.Models;

namespace MapleDock.App.Listing;

public sealed partial class ListingView : UserControl
{
    public ListingView() => InitializeComponent();

    private void OnSelectMain(object? sender, RoutedEventArgs e)
    {
        if (DataContext is ListingModel model && sender is Button { Tag: ItemOption stat }) model.SelectMainCommand.Execute(stat);
    }

    private void OnSelectKind(object? sender, RoutedEventArgs e)
    {
        if (DataContext is ListingModel model && sender is Button { Tag: bool isWeapon }) model.SelectKindCommand.Execute(isWeapon);
    }
}
