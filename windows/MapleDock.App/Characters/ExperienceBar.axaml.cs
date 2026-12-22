using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;

namespace MapleDock.App.Characters;

public sealed partial class ExperienceBar : UserControl
{
    public ExperienceBar() => InitializeComponent();
}

/// <summary>열 칸으로 나눈 막대.</summary>
public sealed class ExperienceGauge : Control
{
    /// <summary>응답 그대로의 문자열(%).</summary>
    public static readonly StyledProperty<string?> RateProperty = AvaloniaProperty.Register<ExperienceGauge, string?>(nameof(Rate));

    static ExperienceGauge() => AffectsRender<ExperienceGauge>(RateProperty);

    public string? Rate
    {
        get => GetValue(RateProperty);
        set => SetValue(RateProperty, value);
    }

    public override void Render(DrawingContext context)
    {
        var fraction = double.TryParse(Rate, NumberStyles.Float, CultureInfo.InvariantCulture, out var rate) ? Math.Clamp(rate / 100, 0, 1) : 0;
        var bar = new Rect(Bounds.Size);
        using var _ = context.PushClip(new RoundedRect(bar, 2));
        context.FillRectangle(Brush("RaisedBrush"), bar);
        context.FillRectangle(Brush("MapleBrush"), bar.WithWidth(bar.Width * fraction));
        for (var tenth = 1; tenth < 10; tenth++)
        {
            context.FillRectangle(Brush("BackgroundBrush"), new Rect(bar.Width * tenth / 10, 0, 1, bar.Height));
        }
    }

    private IBrush Brush(string name) => (IBrush)this.FindResource(name)!;
}
