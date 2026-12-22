using Avalonia.Controls;
using Avalonia.Interactivity;
using MapleDock.Core.Models;

namespace MapleDock.App.Hexa;

public sealed partial class ExpirationView : UserControl
{
    public ExpirationView() => InitializeComponent();

    private void OnSelectCategory(object? sender, RoutedEventArgs e)
    {
        if (DataContext is ExpirationModel model && sender is Button button)
        {
            model.SelectCategoryCommand.Execute(button.Tag as ExpirationCategory?);
        }
    }
}
