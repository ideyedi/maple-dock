using Avalonia.Controls;

namespace MapleDock.App.News;

public sealed partial class NewsView : UserControl
{
    /// <summary>이보다 좁으면 카드 둘을 나란히 두었을 때 제목이 거의 잘린다.</summary>
    internal const double SideBySideWidth = 700;

    private bool? isStacked;

    public NewsView() => InitializeComponent();

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        var stacked = e.NewSize.Width < SideBySideWidth;
        if (stacked == isStacked) return;
        isStacked = stacked;
        Posts.ColumnDefinitions = new ColumnDefinitions(stacked ? "*" : "*,*");
        Posts.RowDefinitions = new RowDefinitions(stacked ? "Auto,Auto" : "Auto");
        Grid.SetColumn(NoticesCard, stacked ? 0 : 1);
        Grid.SetRow(NoticesCard, stacked ? 1 : 0);
    }
}
