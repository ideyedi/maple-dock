using System.ComponentModel;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.VisualTree;

namespace MapleDock.App.Characters;

public sealed partial class CharacterView : UserControl
{
    private CharacterModel? model;
    /// <summary>스크롤마다 놓인 탭과 아직 돌아가지 못한 자리. 돌아갔거나 사용자가 굴렸으면 자리는 null 이다.</summary>
    private readonly Dictionary<ScrollViewer, ((CharacterPage Page, string Name) Place, Vector? Target)> scrollers = [];

    public CharacterView() => InitializeComponent();

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        // 글꼴은 화면에 붙은 뒤에야 정해진다.
        FitBar();
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (model is not null) model.PropertyChanged -= OnModelChanged;
        model = DataContext as CharacterModel;
        if (model is not null) model.PropertyChanged += OnModelChanged;
        FitBar();
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        if (e.WidthChanged) FitBar();
    }

    /// <summary>탭마다 보던 자리를 적어 두고, 새로 만든 화면이 놓이면 그 자리로 민다. 내용이 나중에 와서 길어지면 그때 마저 민다.</summary>
    private void OnScrolled(object? sender, ScrollChangedEventArgs e)
    {
        // 글 칸이나 목록 상자가 안에 가진 것은 세지 않는다.
        if (model is null || e.Source is not ScrollViewer { TemplatedParent: null } scroller) return;
        if (scrollers.TryGetValue(scroller, out var known))
        {
            if (e.OffsetDelta.Y != 0) known.Target = null;
        }
        else
        {
            foreach (var gone in scrollers.Keys.Where(item => !item.IsAttachedToVisualTree()).ToList()) scrollers.Remove(gone);
            known.Place = (model.ActivePage, scroller.Name ?? "");
            if (scroller.Offset.Y == 0 && model.Scrolled.TryGetValue(known.Place, out var seen) && seen.Y > 0) known.Target = seen;
        }
        if (known.Target is { } target && scroller.Extent.Height - scroller.Viewport.Height >= target.Y)
        {
            scrollers[scroller] = (known.Place, null);
            scroller.Offset = target;
            return;
        }
        scrollers[scroller] = known;
        if (known.Target is null) model.Scrolled[known.Place] = scroller.Offset;
    }

    private void OnModelChanged(object? sender, PropertyChangedEventArgs change)
    {
        // 만료 배지가 생기거나 없어지면 탭의 폭이 달라진다.
        if (change.PropertyName == nameof(CharacterModel.PageTabs)) FitBar();
    }

    private void FitBar()
    {
        if (model is null || Bounds.Width <= 0) return;
        // 받는 동안 버튼의 글자가 길어져도 줄이 바뀌지 않게 긴 쪽으로 센다.
        double[] actions = model.HasAuction ? [TextWidth("옥션", 13), TextWidth("불러오는 중", 13)] : [TextWidth("불러오는 중", 13)];
        var fit = TabBar.Fit(Bounds.Width, [.. model.PageTabs.Select(tab => TextWidth(tab.Title, 14))], model.PageTabs.Count(tab => tab.HasBadge), actions);
        Bar.Classes.Set("action-icons", fit >= TabBarFit.ActionIcons);
        Bar.Classes.Set("names", fit == TabBarFit.Names);
    }

    private double TextWidth(string text, double size) =>
        new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface(FontFamily), size, null).Width;

    /// <summary>화살표로 그 줄 안에서만 옮겨 다니고 Enter 나 Space 로 연다. 지나가기만 한 화면의 자료를 받지 않는다.</summary>
    private void OnTabKeyDown(object? sender, KeyEventArgs e)
    {
        if (sender is not ItemsControl row || e.KeyModifiers != KeyModifiers.None) return;
        var buttons = row.GetVisualDescendants().OfType<Button>().ToList();
        var at = buttons.FindIndex(button => button.IsFocused);
        var next = e.Key switch
        {
            Key.Left => at - 1 + buttons.Count,
            Key.Right => at + 1,
            Key.Home => 0,
            Key.End => buttons.Count - 1,
            _ => -1,
        };
        if (at < 0 || next < 0) return;
        buttons[next % buttons.Count].Focus(NavigationMethod.Directional);
        e.Handled = true;
    }

    private void OnSelectTab(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: CharacterPage page }) model?.SelectTabCommand.Execute(page);
    }

    private void OnSelectPage(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: CharacterPage page }) model?.SelectPageCommand.Execute(page);
    }
}
