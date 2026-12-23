using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;

namespace MapleDock.App.Shared;

/// <summary>
/// 24×24 자리에 그린 선 그림(Icons.axaml). 색은 둘레 글자를 따라, 버튼이 눌리거나 꺼진 상태도 함께 바뀐다.
/// Path 로 그리면 그림마다 제 크기에 맞춰 늘어나 크기와 자리가 달라진다.
/// </summary>
public sealed class LineIcon : Control
{
    public static readonly StyledProperty<Geometry?> DataProperty = AvaloniaProperty.Register<LineIcon, Geometry?>(nameof(Data));

    public static readonly StyledProperty<IBrush?> ForegroundProperty = TextElement.ForegroundProperty.AddOwner<LineIcon>();

    private const double Box = 24;
    private const double Stroke = 1.75;

    static LineIcon()
    {
        AffectsRender<LineIcon>(DataProperty, ForegroundProperty);
        WidthProperty.OverrideDefaultValue<LineIcon>(16);
        HeightProperty.OverrideDefaultValue<LineIcon>(16);
    }

    public Geometry? Data
    {
        get => GetValue(DataProperty);
        set => SetValue(DataProperty, value);
    }

    public IBrush? Foreground
    {
        get => GetValue(ForegroundProperty);
        set => SetValue(ForegroundProperty, value);
    }

    public override void Render(DrawingContext context)
    {
        if (Data is not { } data) return;
        using var _ = context.PushTransform(Matrix.CreateScale(Bounds.Width / Box, Bounds.Height / Box));
        context.DrawGeometry(null, new Pen(Foreground, Stroke, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round), data);
    }
}
