using Avalonia.Controls;
using Avalonia.Interactivity;

namespace MapleDock.App.Equipment;

public sealed partial class EquipmentView : UserControl
{
    public EquipmentView() => InitializeComponent();

    private void OnSelectPreset(object? sender, RoutedEventArgs e)
    {
        if (DataContext is EquipmentModel model && sender is Button { Tag: int number })
        {
            model.SelectPresetCommand.Execute(number);
        }
    }

    private void OnSelectSlot(object? sender, RoutedEventArgs e)
    {
        if (DataContext is EquipmentModel model && sender is Button { Tag: string slot })
        {
            model.SelectSlotCommand.Execute(slot);
        }
    }
}
