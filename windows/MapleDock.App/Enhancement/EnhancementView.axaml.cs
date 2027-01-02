using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using MapleDock.Core.Models;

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

    private void OnPickDay(object? sender, RoutedEventArgs e)
    {
        if (DataContext is EnhancementModel model && sender is Button { Tag: GameDate day }) model.SelectDayCommand.Execute(day);
    }

    /// <summary>막대의 칸을 누른 것은 버튼이 받는다. 여기는 그 사이의 빈 곳이다.</summary>
    private void OnPressBars(object? sender, PointerReleasedEventArgs e)
    {
        const double reach = 12;
        if (e.Handled || e.InitialPressMouseButton != MouseButton.Left) return;
        var at = e.GetPosition(Bars);
        if (!new Rect(Bars.Bounds.Size).Contains(at)) return;
        var near = PickableDays().Select(button => (Button: button, Gap: Math.Abs(button.TranslatePoint(new Point(button.Bounds.Width / 2, 0), Bars)!.Value.X - at.X) - button.Bounds.Width / 2))
            .Where(item => item.Gap <= reach).OrderBy(item => item.Gap).FirstOrDefault().Button;
        if (near is not null) OnPickDay(near, e);
    }

    private void OnBarKey(object? sender, KeyEventArgs e)
    {
        var days = PickableDays();
        var at = days.FindIndex(button => button.IsFocused);
        int? to = e.Key switch { Key.Left => at - 1, Key.Right => at + 1, Key.Home => 0, Key.End => days.Count - 1, _ => null };
        if (at < 0 || to is null || e.KeyModifiers != KeyModifiers.None) return;
        days[Math.Clamp(to.Value, 0, days.Count - 1)].Focus(NavigationMethod.Directional);
        e.Handled = true;
    }

    private List<Button> PickableDays() => [.. Bars.GetVisualDescendants().OfType<Button>().Where(button => button.IsVisible)];

    /// <summary>이 버튼은 곧 사라진다. 키보드로 눌렀으면 보던 날의 막대로 돌아가고, 막대가 새로 놓여도 FocusKeeper 가 같은 날을 찾는다.</summary>
    private void OnWholePeriod(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not EnhancementModel model) return;
        if (sender is Button button && button.Classes.Contains(":focus-visible")) PickableDays().Find(bar => Equals(bar.Tag, model.Day))?.Focus(NavigationMethod.Tab);
        model.SelectDayCommand.Execute(null);
    }
}
