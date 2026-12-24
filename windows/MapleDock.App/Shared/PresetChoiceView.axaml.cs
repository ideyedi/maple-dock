using Avalonia.Controls;
using Avalonia.Interactivity;

namespace MapleDock.App.Shared;

public sealed partial class PresetChoiceView : UserControl
{
    public PresetChoiceView() => InitializeComponent();

    private void OnSelect(object? sender, RoutedEventArgs e)
    {
        if (DataContext is PresetChoice choice && sender is Button button) choice.SelectCommand.Execute(button.Tag as int?);
    }
}
