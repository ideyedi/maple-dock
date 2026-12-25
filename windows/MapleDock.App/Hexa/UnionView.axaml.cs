using Avalonia.Controls;

namespace MapleDock.App.Hexa;

public sealed partial class UnionView : UserControl
{
    /// <summary>누른 버튼이 받는 동안 꺼져 초점을 잃었다.</summary>
    private bool hasLostFocus;

    public UnionView()
    {
        InitializeComponent();
        FetchButton.LostFocus += (_, _) => hasLostFocus = !FetchButton.IsEffectivelyEnabled;
        // 다 받아 다시 켜지면 되돌린다. 그사이 다른 곳으로 옮겨 갔으면 두지 않는다.
        FetchButton.PropertyChanged += (_, e) =>
        {
            if (e.Property != IsEffectivelyEnabledProperty || !FetchButton.IsEffectivelyEnabled || !hasLostFocus) return;
            hasLostFocus = false;
            if (TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() is null) FetchButton.Focus();
        };
    }
}
