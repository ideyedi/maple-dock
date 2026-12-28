using Avalonia.Controls;
using Avalonia.Interactivity;

namespace MapleDock.App.Enhancement;

public sealed partial class EnhancementView : UserControl
{
    /// <summary>이보다 좁으면 표 둘을 나란히 두었을 때 이름 칸이 남지 않는다.</summary>
    internal const double SideBySideWidth = 820;

    private bool? isStacked;

    public EnhancementView() => InitializeComponent();

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        var stacked = e.NewSize.Width < SideBySideWidth;
        if (stacked == isStacked) return;
        isStacked = stacked;
        Classes.Set("narrow", stacked);
        // 표는 내용만큼만 높으면 되므로 절반씩 나누지 않고 차례로 쌓는다.
        Tables.ColumnDefinitions = new ColumnDefinitions(stacked ? "*" : "*,*");
        Tables.RowDefinitions = new RowDefinitions(stacked ? "Auto,Auto" : "Auto");
        Grid.SetColumn(PotentialPanel, stacked ? 0 : 1);
        Grid.SetRow(PotentialPanel, stacked ? 1 : 0);
    }

    private void OnSelectPeriod(object? sender, RoutedEventArgs e)
    {
        if (DataContext is EnhancementModel model && sender is Button { Tag: EnhancementPeriod period })
        {
            model.SelectPeriodCommand.Execute(period);
        }
    }
}
