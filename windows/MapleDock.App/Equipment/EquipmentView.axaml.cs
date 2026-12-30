using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using MapleDock.App.Shared;

namespace MapleDock.App.Equipment;

public sealed partial class EquipmentView : UserControl
{
    /// <summary>이보다 좁으면 슬롯 옆에 상세를 둘 자리가 없다. 슬롯 칸 324 에 상세가 읽힐 만한 폭을 더한 값이다.</summary>
    internal const double SideBySideWidth = 700;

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
        SideBySide.Arrange(Layout, DetailPane, "324,*", stacked);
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

    /// <summary>장비 칸에서 화살표를 누르면 옆 칸을 고르고 초점도 옮긴다.</summary>
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        var step = e.Key switch
        {
            Key.Left => -1,
            Key.Right => 1,
            Key.Up => -EquipmentSlots.Columns,
            Key.Down => EquipmentSlots.Columns,
            _ => 0,
        };
        if (step == 0 || DataContext is not EquipmentModel model || e.Source is not Button { DataContext: SlotCellModel cell }) return;
        e.Handled = true;
        var next = model.Slots[Neighbor([.. model.Slots.Select(slot => slot.IsVisible)], model.Slots.IndexOf(cell), step)].Slot;
        model.SelectSlotCommand.Execute(next);
        // 고른 표시가 바뀐 칸은 버튼이 새로 놓인다.
        UpdateLayout();
        this.GetVisualDescendants().OfType<Button>().First(button => button.DataContext is SlotCellModel { Slot: { } slot } && slot == next)
            .Focus(NavigationMethod.Directional);
    }

    /// <summary>step 만큼씩 가다 처음 만나는 칸. 빈 자리(false)는 건너뛰고, 좌우로는 줄을 넘지 않으며, 더 없으면 제자리다.</summary>
    internal static int Neighbor(IReadOnlyList<bool> cells, int from, int step)
    {
        for (var at = from + step; at >= 0 && at < cells.Count; at += step)
        {
            if (Math.Abs(step) != EquipmentSlots.Columns && at / EquipmentSlots.Columns != from / EquipmentSlots.Columns) break;
            if (cells[at]) return at;
        }
        return from;
    }
}
