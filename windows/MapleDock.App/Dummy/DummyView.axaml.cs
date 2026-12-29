using Avalonia.Controls;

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
}
