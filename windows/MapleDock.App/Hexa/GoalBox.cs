using Avalonia.Controls;
using Avalonia.Input;

namespace MapleDock.App.Hexa;

/// <summary>목표를 고르는 칸. ComboBox 는 초점이 있으면 휠로도 값이 바뀌어, 고른 뒤 화면을 굴리다가 목표가 달라진다.</summary>
public sealed class GoalBox : ComboBox
{
    protected override Type StyleKeyOverride => typeof(ComboBox);

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        if (IsDropDownOpen) base.OnPointerWheelChanged(e);
    }
}
