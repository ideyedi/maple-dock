using System.ComponentModel;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;

namespace MapleDock.App.Characters;

public sealed partial class CharacterView : UserControl
{
    private CharacterModel? model;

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
        Bar.Classes.Set("tab-icons", fit >= TabBarFit.TabIcons);
        Bar.Classes.Set("tight", fit == TabBarFit.Tight);
    }

    private double TextWidth(string text, double size) =>
        new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface(FontFamily), size, null).Width;

    private void OnSelectPage(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: CharacterPage page }) model?.SelectPageCommand.Execute(page);
    }
}
