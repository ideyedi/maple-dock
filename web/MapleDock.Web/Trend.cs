using System.Globalization;
using MapleDock.App.Shared;
using MapleDock.Core.Models;

namespace MapleDock.Web;

/// <summary>차트에 그릴 선 하나. 점은 길이가 0 인 선이다.</summary>
/// <param name="Kind">CSS 의 클래스.</param>
/// <param name="Width">화면의 폭에 따라 달라지는 굵기. 정해진 굵기면 null.</param>
public sealed record TrendLine(string Kind, string Path, string? Width = null);

/// <summary>차트 하나. 데스크톱의 Growth/LineChart.cs 와 같은 셈을 가로 1000, 세로 100 인 좌표로 한다.</summary>
/// <param name="Start">왼쪽 아래의 날짜.</param>
/// <param name="End">오른쪽 아래의 날짜.</param>
public sealed record Trend(string Start, string End, IReadOnlyList<TrendLine> Lines)
{
    private const double Width = 1000, Height = 100;

    /// <summary>값이 0 인 막대도 1px 로 보인다. 그리는 자리의 높이가 140px 이다.</summary>
    private const double MinBar = Height / 140;

    /// <summary>그릴 것이 없으면 null.</summary>
    public static Trend? Power(IReadOnlyList<DailyRecord> records)
    {
        List<DailyRecord> points = [.. records.Where(record => record.CombatPower is not null)];
        if (points.Count == 0) return null;
        var lowest = points.Min(record => record.CombatPower!.Value);
        var span = Math.Max(points.Max(record => record.CombatPower!.Value) - lowest, 1);
        var x = Across([.. points.Select(record => record.Date)]);
        string Point(DailyRecord record) => $"{Number(x(record.Date))} {Number(Height - (record.CombatPower!.Value - lowest) / (double)span * Height)}";
        string Dots(IEnumerable<DailyRecord> days) => string.Concat(days.Select(record => $"M{Point(record)}h0"));

        // 선은 프리셋마다 따로 긋는다. 하나로 이으면 프리셋을 바꾼 날이 성장처럼 보인다.
        var presets = PresetPower.From(points);
        var lines = presets.Where(power => power.Records.Count > 1).Select(power => new TrendLine($"power-line {Color(power.Preset)}", Join(power.Records.Select(Point))));
        // 점은 다 찍으면 붙어 버려 솎되, 선마다 처음과 끝은 남긴다. 프리셋을 모르는 날은 선이 없으므로 솎지 않는다.
        var step = Math.Max(points.Count / 60, 1);
        var dots = presets.Select(power => new TrendLine($"dots {Color(power.Preset)}", Dots(power.Records.Where((_, index) => index % step == 0 || index == power.Records.Count - 1))));
        var unknown = PresetPower.Unknown(points) is { Count: > 0 } days ? new[] { new TrendLine("dots", Dots(days)) } : [];
        return new Trend(points[0].Date.ShortText(), points[^1].Date.ShortText(), [.. lines, .. dots, .. unknown]);
    }

    /// <inheritdoc cref="Power"/>
    public static Trend? Level(IReadOnlyList<DailyRecord> records)
    {
        List<(GameDate Date, double Value)> points = [.. records.Where(record => DailyGrowth.Height(record) is not null).Select(record => (record.Date, DailyGrowth.Height(record)!.Value))];
        if (points.Count == 0) return null;
        var lowest = points.Min(point => point.Value);
        var span = Math.Max(points.Max(point => point.Value) - lowest, 0.01);
        var x = Across([.. points.Select(point => point.Date)]);
        return new Trend(points[0].Date.ShortText(), points[^1].Date.ShortText(),
            [new TrendLine("level-line", Join(points.Select(point => $"{Number(x(point.Date))} {Number(Height - (point.Value - lowest) / span * Height)}")))]);
    }

    /// <param name="growth">하루 이상.</param>
    public static Trend Daily(IReadOnlyList<DailyGrowth> growth)
    {
        var highest = Math.Max(growth.Max(item => Math.Max(item.Levels, item.WeeklyAverage ?? 0)), 0.01);
        var x = Across([.. growth.Select(item => item.Date)]);
        double Y(double value) => Height - Math.Max(value, 0) / highest * Height;
        List<TrendLine> lines =
        [
            // cqw 는 차트 안쪽 폭의 1% 다. 빠진 날이 많아도 막대가 겹치지 않게 막대의 수가 아니라 날의 수로 나눈다.
            new("bars", string.Concat(growth.Select(item => $"M{Number(x(item.Date))} {Number(Math.Min(Y(item.Levels), Height - MinBar))}V{Number(Height)}")),
                $"clamp(2px, {Number(65.0 / (growth[^1].Date.Date.DayNumber - growth[0].Date.Date.DayNumber + 1))}cqw, 16px)"),
        ];
        List<DailyGrowth> averages = [.. growth.Where(item => item.WeeklyAverage is not null)];
        if (averages.Count >= 2) lines.Add(new("average-line", Join(averages.Select(item => $"{Number(x(item.Date))} {Number(Y(item.WeeklyAverage!.Value))}"))));
        return new Trend(growth[0].Date.ShortText(), growth[^1].Date.ShortText(), lines);
    }

    /// <summary>가로 자리는 날짜로 잡아 빈 날만큼 벌어진다. 하루뿐이면 가운데다.</summary>
    private static Func<GameDate, double> Across(IReadOnlyList<GameDate> dates)
    {
        var first = dates[0].Date.DayNumber;
        var span = dates[^1].Date.DayNumber - first;
        return date => span == 0 ? Width / 2 : (date.Date.DayNumber - first) / (double)span * Width;
    }

    private static string Join(IEnumerable<string> points) => $"M{string.Join('L', points)}";

    /// <summary>프리셋은 셋뿐이다. 다른 번호는 데스크톱처럼 번호를 모르는 날의 색이다.</summary>
    public static string? Color(int? preset) => preset is >= 1 and <= 3 ? $"preset{preset}" : null;

    private static string Number(double value) => value.ToString("0.##", CultureInfo.InvariantCulture);
}
