using System.ComponentModel;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using MapleDock.App.Shared;
using MapleDock.Core.Models;

namespace MapleDock.App.Growth;

/// <summary>추가 패키지 없이 Avalonia 기본 도형으로 그리는 성장 차트.</summary>
public sealed class GrowthChartCanvas : Canvas
{
    private const double PadLeft = 12, PadRight = 12, PadTop = 20, PadBottom = 26;

    /// <summary>고르거나 가리킨 날의 세로선.</summary>
    private readonly Line pickLine = new() { Stroke = ThemeBrushes.Secondary, StrokeThickness = 1 };

    public static readonly StyledProperty<string> KindProperty =
        AvaloniaProperty.Register<GrowthChartCanvas, string>(nameof(Kind), "power");

    public static readonly StyledProperty<IReadOnlyList<DailyRecord>?> RecordsProperty =
        AvaloniaProperty.Register<GrowthChartCanvas, IReadOnlyList<DailyRecord>?>(nameof(Records));

    public static readonly StyledProperty<IReadOnlyList<DailyGrowth>?> GrowthProperty =
        AvaloniaProperty.Register<GrowthChartCanvas, IReadOnlyList<DailyGrowth>?>(nameof(Growth));

    internal static readonly StyledProperty<ChartPick?> PickProperty =
        AvaloniaProperty.Register<GrowthChartCanvas, ChartPick?>(nameof(Pick));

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

    internal ChartPick? Pick
    {
        get => GetValue(PickProperty);
        set => SetValue(PickProperty, value);
    }

    /// <summary>선과 막대 사이의 빈 곳도 가리키고 누를 수 있게 바탕을 둔다.</summary>
    public GrowthChartCanvas() => (Background, Focusable) = (Brushes.Transparent, true);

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
        if (change.Property == PickProperty)
        {
            if (change.OldValue is ChartPick old) old.PropertyChanged -= OnPicked;
            if (change.NewValue is ChartPick pick) pick.PropertyChanged += OnPicked;
            ShowPick();
        }
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        // 손가락은 가리키지 않는다. 밀면 화면이 움직인다.
        if (e.Pointer.Type == PointerType.Mouse) Pick?.Point(PlaceOf(e));
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        Pick?.Point(null);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        // 누른 채 벗어났거나 화면을 밀던 것은 고르지 않는다.
        if (e.InitialPressMouseButton != MouseButton.Left || !new Rect(Bounds.Size).Contains(e.GetPosition(this))) return;
        Focus();
        Pick?.Press(PlaceOf(e));
        // 손가락은 떼면 가리키는 것이 없다.
        if (e.Pointer.Type != PointerType.Mouse) Pick?.Point(null);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (Pick is not { Days.Count: > 0 } pick || e.KeyModifiers != KeyModifiers.None) return;
        int? step = e.Key switch { Key.Left => -1, Key.Right => 1, Key.Home => -pick.Days.Count, Key.End => pick.Days.Count, _ => null };
        if (step is null) return;
        pick.Move(step.Value);
        e.Handled = true;
    }

    private double PlaceOf(PointerEventArgs e) => Math.Clamp((e.GetPosition(this).X - PadLeft) / Math.Max(Bounds.Width - PadLeft - PadRight, 1), 0, 1);

    private void OnPicked(object? sender, PropertyChangedEventArgs change)
    {
        ShowPick();
        if (ControlAutomationPeer.FromElement(this) is Peer peer) peer.TellValue();
    }

    private void ShowPick()
    {
        pickLine.IsVisible = Pick?.Aimed is not null;
        if (Pick is not { Aimed: { } day, Days: var days }) return;
        var first = days[0].Date.Date.DayNumber;
        var span = days[^1].Date.Date.DayNumber - first;
        var x = PadLeft + (span == 0 ? 0.5 : (day.Date.Date.DayNumber - first) / (double)span) * (Bounds.Width - PadLeft - PadRight);
        (pickLine.StartPoint, pickLine.EndPoint) = (new Point(x, PadTop), new Point(x, Bounds.Height - PadBottom));
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    /// <summary>화면 읽기에는 이름과 고른 날의 값을 들려준다.</summary>
    private sealed class Peer(GrowthChartCanvas owner) : ControlAutomationPeer(owner), IValueProvider
    {
        private string? told = owner.Pick?.Text;

        public bool IsReadOnly => true;
        public string? Value => owner.Pick?.Text;
        public void SetValue(string? value) => throw new InvalidOperationException();
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Slider;
        protected override bool IsContentElementCore() => true;
        protected override bool IsControlElementCore() => true;

        public void TellValue()
        {
            var before = told;
            told = Value;
            if (told != before) RaisePropertyChangedEvent(ValuePatternIdentifiers.ValueProperty, before, told);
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

        var plotW = width - PadLeft - PadRight;
        var plotH = height - PadTop - PadBottom;

        // 가로 안내선 3개
        for (var i = 0; i <= 2; i++)
        {
            var y = PadTop + plotH * i / 2.0;
            Children.Add(new Line
            {
                StartPoint = new Point(PadLeft, y),
                EndPoint = new Point(PadLeft + plotW, y),
                Stroke = ThemeBrushes.Line,
                StrokeThickness = 1,
            });
        }

        if (Kind == "daily")
        {
            DrawDailyGrowth(PadLeft, PadTop, plotW, plotH);
        }
        else if (Kind == "level")
        {
            DrawLevel(PadLeft, PadTop, plotW, plotH);
        }
        else
        {
            DrawPower(PadLeft, PadTop, plotW, plotH);
        }
        Children.Add(pickLine);
        ShowPick();
    }

    private void DrawPower(double left, double top, double w, double h)
    {
        if (Records is not { Count: > 0 } records) return;
        var points = records.Where(r => r.CombatPower is not null).ToList();
        if (points.Count == 0) return;

        var first = points[0].Date.Date.DayNumber;
        var last = points[^1].Date.Date.DayNumber;
        var spanX = Math.Max(last - first, 1);

        var scale = ChartScale.Power(points);

        double X(GameDate d) => points.Count == 1 ? left + w / 2 : left + (d.Date.DayNumber - first) / (double)spanX * w;
        double Y(long v) => top + h - (v - scale.Lowest) / scale.Span * h;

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

        AddAxisLabels(left, top, w, h, points[0].Date, points[^1].Date, scale);
    }

    private void DrawLevel(double left, double top, double w, double h)
    {
        if (Records is not { Count: > 0 } records) return;
        var points = records.Where(r => DailyGrowth.Height(r) is not null).ToList();
        if (points.Count == 0) return;

        var first = points[0].Date.Date.DayNumber;
        var last = points[^1].Date.Date.DayNumber;
        var spanX = Math.Max(last - first, 1);

        var scale = ChartScale.Level(points);

        double X(GameDate d) => points.Count == 1 ? left + w / 2 : left + (d.Date.DayNumber - first) / (double)spanX * w;
        double Y(double v) => top + h - (v - scale.Lowest) / scale.Span * h;

        var line = new Polyline
        {
            Stroke = ThemeBrushes.Maple,
            StrokeThickness = 2,
        };
        foreach (var p in points) line.Points.Add(new Point(X(p.Date), Y(DailyGrowth.Height(p)!.Value)));
        Children.Add(line);
        // 하루뿐이면 선이 없어 점으로 보인다.
        if (points.Count == 1)
        {
            var dot = new Ellipse { Width = 6, Height = 6, Fill = ThemeBrushes.Maple };
            SetLeft(dot, line.Points[0].X - 3);
            SetTop(dot, line.Points[0].Y - 3);
            Children.Add(dot);
        }

        AddAxisLabels(left, top, w, h, points[0].Date, points[^1].Date, scale);
    }

    private void DrawDailyGrowth(double left, double top, double w, double h)
    {
        if (Growth is not { Count: > 0 } growth) return;

        var first = growth[0].Date.Date.DayNumber;
        var last = growth[^1].Date.Date.DayNumber;
        var spanX = Math.Max(last - first, 1);
        var scale = ChartScale.Daily(growth);

        // 빠진 날이 많아도 막대가 겹치지 않게 막대의 수가 아니라 날의 수로 나눈다.
        var barW = Math.Clamp(w / (last - first + 1) * 0.65, 2, 16);
        double X(GameDate d) => growth.Count == 1 ? left + w / 2 : left + (d.Date.DayNumber - first) / (double)spanX * w;
        double Y(double v) => top + h - Math.Max(v, 0) / scale.Span * h;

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

        AddAxisLabels(left, top, w, h, growth[0].Date, growth[^1].Date, scale);
    }

    /// <summary>최고는 맨 위 안내선의 위에, 최저는 맨 아래 안내선의 밑 두 날짜 사이에 적는다. 안쪽에 적으면 선과 막대를 가린다.</summary>
    private void AddAxisLabels(double left, double top, double w, double h, GameDate start, GameDate end, ChartScale scale)
    {
        var below = top + h + 6;
        if (scale.Top is { } highest) Add(highest, top - 18, 0);
        Add(scale.Bottom, below, 0.5);
        Add(start.ShortText(), below, 0);
        Add(end.ShortText(), below, 1);

        void Add(string text, double y, double at)
        {
            var label = new TextBlock { Text = text, FontSize = 11, Foreground = ThemeBrushes.Secondary };
            SetTop(label, y);
            Children.Add(label);
            // 화면의 글꼴은 놓은 뒤에야 물려받으므로 그다음에 잰다.
            label.Measure(Size.Infinity);
            SetLeft(label, left + (w - label.DesiredSize.Width) * at);
        }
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
