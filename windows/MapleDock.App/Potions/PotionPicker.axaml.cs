using Avalonia.Controls;

namespace MapleDock.App.Potions;

public sealed partial class PotionPicker : UserControl
{
    public PotionPicker() => InitializeComponent();

    /// <summary>폭을 고르게 나눠 물약을 놓는다. 창이 가장 작을 때 옥션을 옆에 열어도 두 칸은 들어간다.</summary>
    private void OnPotionsSized(object? sender, SizeChangedEventArgs e)
    {
        const double minWidth = 176;
        if (sender is not ItemsControl { ItemsPanelRoot: WrapPanel panel }) return;
        var columns = Math.Max(2, (int)((e.NewSize.Width + panel.ItemSpacing) / (minWidth + panel.ItemSpacing)));
        panel.ItemWidth = Math.Floor((e.NewSize.Width + panel.ItemSpacing) / columns - panel.ItemSpacing);
    }
}
