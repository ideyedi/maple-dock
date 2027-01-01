using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace MapleDock.App.Dummy;

public sealed partial class DummyView : UserControl
{
    /// <summary>이보다 좁으면 물약 두 칸이 카드 안에 나란히 들어가지 않아 위아래로 쌓는다.</summary>
    internal const double SideBySideWidth = 700;

    private bool? isStacked;

    public DummyView() => InitializeComponent();

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        var stacked = e.NewSize.Width < SideBySideWidth;
        if (stacked == isStacked) return;
        isStacked = stacked;
        Cards.ColumnDefinitions = new ColumnDefinitions(stacked ? "*" : "*,*");
        Cards.RowDefinitions = new RowDefinitions(stacked ? "Auto,Auto" : "Auto");
        Grid.SetColumn(ResultCard, stacked ? 0 : 1);
        Grid.SetRow(ResultCard, stacked ? 1 : 0);
    }

    /// <summary>물약 칸이 위로 밀려 올라가는 동안 그 머리를 화면 맨 위에 붙여 둔다. 칸이 끝나면 함께 올라간다.</summary>
    private void OnScrolled(object? sender, ScrollChangedEventArgs e)
    {
        if (PotionPart.TranslatePoint(default, (Visual)Scroller.Content!) is not { } place) return;
        // Scroller 의 내용은 여백만큼 안쪽에 놓인다.
        var top = place.Y + Cards.Margin.Top;
        var moved = Math.Clamp(Scroller.Offset.Y - top, 0, Math.Max(0, PotionPart.Bounds.Height - PotionHead.Bounds.Height));
        PotionHead.RenderTransform = moved > 0 ? new TranslateTransform(0, moved) : null;
    }
}
