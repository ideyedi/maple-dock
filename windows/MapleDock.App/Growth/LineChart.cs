using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using MapleDock.App.Shared;
using MapleDock.Core.Models;

namespace MapleDock.App.Growth;

/// <summary>추가 패키지 없이 Avalonia 기본 도형으로 그리는 성장 차트.</summary>
public sealed class GrowthChartCanvas : Canvas
{
    public static readonly StyledProperty<string> KindProperty =
        AvaloniaProperty.Register<GrowthChartCanvas, string>(nameof(Kind), "power");

    public static readonly StyledProperty<IReadOnlyList<DailyRecord>?> RecordsProperty =
        AvaloniaProperty.Register<GrowthChartCanvas, IReadOnlyList<DailyRecord>?>(nameof(Records));

    public static readonly StyledProperty<IReadOnlyList<DailyGrowth>?> GrowthProperty =
        AvaloniaProperty.Register<GrowthChartCanvas, IReadOnlyList<DailyGrowth>?>(nameof(Growth));

    public string Kind
    {
        get => GetValue(KindProperty);
        set => SetValue(KindProperty, value);
    }

    public IReadOnlyList<DailyRecord>? Records
    {
        get => GetValue(RecordsProperty);
        set => SetValue(RecordsProperty, value);
    }

    public IReadOnlyList<DailyGrowth>? Growth
    {
        get => GetValue(GrowthProperty);
        set => SetValue(GrowthProperty, value);
    }

    static GrowthChartCanvas()
    {
        AffectsArrange<GrowthChartCanvas>(KindProperty, RecordsProperty, GrowthProperty);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == KindProperty || change.Property == RecordsProperty || change.Property == GrowthProperty)
        {
            Redraw();
        }
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        Redraw();
    }

    private void Redraw()
    {
        Children.Clear();
        var width = Bounds.Width;
        var height = Bounds.Height;
        if (width < 80 || height < 60) return;

        const double padLeft = 12;
        const double padRight = 12;
        const double padTop = 14;
        const double padBottom = 26;
        var plotW = width - padLeft - padRight;
        var plotH = height - padTop - padBottom;

        // 가로 안내선 3개
        for (var i = 0; i <= 2; i++)
        {
            var y = padTop + plotH * i / 2.0;
            Children.Add(new Line
            {
                StartPoint = new Point(padLeft, y),
                EndPoint = new Point(padLeft + plotW, y),
                Stroke = ThemeBrushes.Line,
                StrokeThickness = 1,
            });
        }

        if (Kind == "daily")
        {
            DrawDailyGrowth(padLeft, padTop, plotW, plotH);
        }
        else if (Kind == "level")
        {
            DrawLevel(padLeft, padTop, plotW, plotH);
        }
        else
        {
            DrawPower(padLeft, padTop, plotW, plotH);
        }
    }

    private void DrawPower(double left, double top, double w, double h)
    {
        if (Records is not { Count: > 0 } records) return;
        var points = records.Where(r => r.CombatPower is not null).ToList();
        if (points.Count == 0) return;

        var first = points[0].Date.Date.DayNumber;
        var last = points[^1].Date.Date.DayNumber;
        var spanX = Math.Max(last - first, 1);

        var minVal = points.Min(r => r.CombatPower!.Value);
        var maxVal = points.Max(r => r.CombatPower!.Value);
        var spanY = Math.Max(maxVal - minVal, 1);

        double X(GameDate d) => points.Count == 1 ? left + w / 2 : left + (d.Date.DayNumber - first) / (double)spanX * w;
        double Y(long v) => top + h - (v - minVal) / (double)spanY * h;

        // 선은 프리셋마다 따로 긋는다. 하나로 이으면 프리셋을 바꾼 날이 성장처럼 보인다.
        var presets = PresetPower.From(points);
        foreach (var power in presets)
        {
            var line = new Polyline
            {
                Stroke = ThemeBrushes.Preset(power.Preset),
                StrokeThickness = 1.8,
            };
            foreach (var p in power.Records) line.Points.Add(new Point(X(p.Date), Y(p.CombatPower!.Value)));
            Children.Add(line);
        }

        // 점은 다 찍으면 붙어 버려 솎되, 선마다 처음과 끝은 남긴다. 프리셋을 모르는 날은 선이 없으므로 솎지 않는다.
        var step = Math.Max(points.Count / 60, 1);
        foreach (var power in presets)
        {
            foreach (var (i, p) in power.Records.Index())
            {
                if (i % step == 0 || i == power.Records.Count - 1) AddDot(p);
            }
        }
        foreach (var p in PresetPower.Unknown(points)) AddDot(p);

        void AddDot(DailyRecord p)
        {
            var dot = new Ellipse
            {
                Width = 6,
                Height = 6,
                Fill = ThemeBrushes.Preset(p.Preset),
            };
            SetLeft(dot, X(p.Date) - 3);
            SetTop(dot, Y(p.CombatPower!.Value) - 3);
            Children.Add(dot);
        }

        AddDateAxisLabels(left, top + h + 6, w, points[0].Date, points[^1].Date);
    }

    private void DrawLevel(double left, double top, double w, double h)
    {
        if (Records is not { Count: > 0 } records) return;
        var points = records
            .Select(r => (r.Date, Value: DailyGrowth.Height(r)))
            .Where(p => p.Value is not null)
            .Select(p => (p.Date, Value: p.Value!.Value))
            .ToList();
        if (points.Count == 0) return;

        var first = points[0].Date.Date.DayNumber;
        var last = points[^1].Date.Date.DayNumber;
        var spanX = Math.Max(last - first, 1);

        var minVal = points.Min(p => p.Value);
        var maxVal = points.Max(p => p.Value);
        var spanY = Math.Max(maxVal - minVal, 0.01);

        double X(GameDate d) => points.Count == 1 ? left + w / 2 : left + (d.Date.DayNumber - first) / (double)spanX * w;
        double Y(double v) => top + h - (v - minVal) / spanY * h;

        var line = new Polyline
        {
            Stroke = ThemeBrushes.Maple,
            StrokeThickness = 2,
        };
        foreach (var p in points) line.Points.Add(new Point(X(p.Date), Y(p.Value)));
        Children.Add(line);

        AddDateAxisLabels(left, top + h + 6, w, points[0].Date, points[^1].Date);
    }

    private void DrawDailyGrowth(double left, double top, double w, double h)
    {
        if (Growth is not { Count: > 0 } growth) return;

        var first = growth[0].Date.Date.DayNumber;
        var last = growth[^1].Date.Date.DayNumber;
        var spanX = Math.Max(last - first, 1);
        var maxVal = Math.Max(growth.Max(g => Math.Max(g.Levels, g.WeeklyAverage ?? 0)), 0.01);

        // 빠진 날이 많아도 막대가 겹치지 않게 막대의 수가 아니라 날의 수로 나눈다.
        var barW = Math.Clamp(w / (last - first + 1) * 0.65, 2, 16);
        double X(GameDate d) => growth.Count == 1 ? left + w / 2 : left + (d.Date.DayNumber - first) / (double)spanX * w;
        double Y(double v) => top + h - Math.Max(v, 0) / maxVal * h;

        Children.Add(new ChartBars(
        [
            .. growth.Select(item =>
            {
                var barTop = Y(item.Levels);
                return new Rect(X(item.Date) - barW / 2, barTop, barW, Math.Max(top + h - barTop, 1));
            }),
        ]));

        var avgPoints = growth.Where(g => g.WeeklyAverage is not null).ToList();
        if (avgPoints.Count >= 2)
        {
            var avgLine = new Polyline
            {
                Stroke = ThemeBrushes.Primary,
                StrokeThickness = 1.8,
            };
            foreach (var g in avgPoints) avgLine.Points.Add(new Point(X(g.Date), Y(g.WeeklyAverage!.Value)));
            Children.Add(avgLine);
        }

        AddDateAxisLabels(left, top + h + 6, w, growth[0].Date, growth[^1].Date);
    }

    private void AddDateAxisLabels(double left, double y, double w, GameDate start, GameDate end)
    {
        var startLabel = new TextBlock { Text = start.ShortText(), FontSize = 11, Foreground = ThemeBrushes.Secondary };
        SetLeft(startLabel, left);
        SetTop(startLabel, y);
        Children.Add(startLabel);

        var endLabel = new TextBlock { Text = end.ShortText(), FontSize = 11, Foreground = ThemeBrushes.Secondary };
        SetTop(endLabel, y);
        Children.Add(endLabel);
        // 화면의 글꼴은 놓은 뒤에야 물려받으므로 그다음에 잰다.
        endLabel.Measure(Size.Infinity);
        SetLeft(endLabel, left + w - endLabel.DesiredSize.Width);
    }
}

/// <summary>막대를 한꺼번에 그린다. 막대마다 도형을 두면 3년치가 천 개를 넘어 창의 폭을 바꿀 때마다 버벅인다.</summary>
internal sealed class ChartBars(IReadOnlyList<Rect> bars) : Control
{
    private static readonly IBrush Fill = new ImmutableSolidColorBrush(Color.FromArgb(140, 246, 134, 0));

    public override void Render(DrawingContext context)
    {
        // 도형을 놓을 때처럼 화면의 점에 맞춘다. 맞추지 않으면 가장자리가 번진다.
        var scale = LayoutHelper.GetLayoutScale(this);
        foreach (var bar in bars)
        {
            var place = new Rect(LayoutHelper.RoundLayoutPoint(bar.Position, scale), LayoutHelper.RoundLayoutSizeUp(bar.Size, scale));
            context.DrawGeometry(Fill, null, new RectangleGeometry(place, 2, 2));
        }
    }
}
