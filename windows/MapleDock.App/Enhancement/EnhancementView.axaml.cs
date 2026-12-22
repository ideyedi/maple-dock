using Avalonia.Controls;
using Avalonia.Interactivity;

namespace MapleDock.App.Enhancement;

public sealed partial class EnhancementView : UserControl
{
    public EnhancementView() => InitializeComponent();

    private void OnSelectPeriod(object? sender, RoutedEventArgs e)
    {
        if (DataContext is EnhancementModel model && sender is Button { Tag: EnhancementPeriod period })
        {
            model.SelectPeriodCommand.Execute(period);
        }
    }
}
