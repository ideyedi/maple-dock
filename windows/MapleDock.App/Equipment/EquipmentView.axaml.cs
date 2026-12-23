using Avalonia.Controls;
using Avalonia.Interactivity;
using MapleDock.App.Shared;

namespace MapleDock.App.Equipment;

public sealed partial class EquipmentView : UserControl
{
    /// <summary>이보다 좁으면 슬롯 옆에 상세를 둘 자리가 없다. 슬롯 칸 412 에 상세가 읽힐 만한 폭을 더한 값이다.</summary>
    internal const double SideBySideWidth = 860;

    private bool? isStacked;

    public EquipmentView() => InitializeComponent();

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        Arrange(e.NewSize.Width);
    }

    /// <summary>좁으면 상세를 아래 절반으로 내린다. 옆에 두면 폭이 0 이 되어 고른 장비가 보이지 않는다.</summary>
    private void Arrange(double width)
    {
        var stacked = width < SideBySideWidth;
        if (stacked == isStacked) return;
        isStacked = stacked;
        SideBySide.Arrange(Layout, SlotsPane, DetailPane, "412,*", stacked);
    }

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
