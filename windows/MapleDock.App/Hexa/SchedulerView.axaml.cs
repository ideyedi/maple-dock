using Avalonia.Controls;
using Avalonia.Interactivity;

namespace MapleDock.App.Hexa;

public sealed partial class SchedulerView : UserControl
{
    public SchedulerView() => InitializeComponent();

    private void OnSelectBossFilter(object? sender, RoutedEventArgs e)
    {
        if (this.DataContext is SchedulerModel model && sender is Button { Tag: BossFilter filter })
        {
            model.SelectBossFilterCommand.Execute(filter);
        }
    }
}
