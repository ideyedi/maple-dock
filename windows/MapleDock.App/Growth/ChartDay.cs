using MapleDock.App.Shared;
using MapleDock.Core.Models;

namespace MapleDock.App.Growth;

/// <summary>차트에서 고를 수 있는 하루. 값이 비어 온 날은 없다. 웹도 이 파일을 쓴다.</summary>
/// <param name="Text">그날의 값. 좁으면 값 사이에서만 줄을 바꾼다.</param>
internal sealed record ChartDay(GameDate Date, string Text)
{
    public static List<ChartDay> Power(IReadOnlyList<DailyRecord> records) =>
    [
        .. records.Where(record => record.CombatPower is not null)
            .Select(record => new ChartDay(record.Date, Join(record.CombatPower!.Value.ToKoreanGrouped(), record.Preset is { } preset ? $"프리셋 {preset}" : null))),
    ];

    public static List<ChartDay> Level(IReadOnlyList<DailyRecord> records) =>
        [.. records.Where(record => DailyGrowth.Height(record) is not null).Select(record => new ChartDay(record.Date, Join(GrowthText.Of(record))))];

    public static List<ChartDay> Daily(IReadOnlyList<DailyGrowth> growth) =>
        [.. growth.Select(item => new ChartDay(item.Date, Join(GrowthText.Signed(item.Levels), item.WeeklyAverage is { } average ? $"7일 평균 {GrowthText.Signed(average)}" : null)))];

    /// <summary>가리킨 자리에서 가장 가까운 날. 두 날의 한가운데면 뒤의 날이다.</summary>
    /// <param name="days">하루 이상. 날짜순.</param>
    /// <param name="at">첫날이 0, 마지막 날이 1 인 자리.</param>
    public static ChartDay Nearest(IReadOnlyList<ChartDay> days, double at)
    {
        var first = days[0].Date.Date.DayNumber;
        var aimed = first + at * (days[^1].Date.Date.DayNumber - first);
        return days.Reverse().MinBy(day => Math.Abs(day.Date.Date.DayNumber - aimed))!;
    }

    private static string Join(params string?[] parts) => string.Join("\u00a0· ", parts.OfType<string>().Select(part => part.Replace(' ', '\u00a0')));
}

/// <summary>차트의 세로축. 맨 아래 안내선이 <paramref name="Lowest"/>, 맨 위가 거기에 <paramref name="Span"/> 을 더한 값이다.</summary>
/// <param name="Top">맨 위 안내선에 적는 글. 값이 모두 같아 위에 닿는 것이 없으면 null.</param>
/// <param name="Bottom">맨 아래 안내선에 적는 글.</param>
internal sealed record ChartScale(double Lowest, double Span, string? Top, string Bottom)
{
    /// <param name="records">전투력이 있는 기록. 하나 이상.</param>
    public static ChartScale Power(IReadOnlyList<DailyRecord> records)
    {
        var (lowest, highest) = (records.Min(record => record.CombatPower!.Value), records.Max(record => record.CombatPower!.Value));
        return Between(lowest, highest, lowest.ToKoreanGrouped(), highest.ToKoreanGrouped());
    }

    /// <param name="records">레벨이 있는 기록. 하나 이상.</param>
    public static ChartScale Level(IReadOnlyList<DailyRecord> records)
    {
        var (lowest, highest) = (records.MinBy(DailyGrowth.Height)!, records.MaxBy(DailyGrowth.Height)!);
        return Between(DailyGrowth.Height(lowest)!.Value, DailyGrowth.Height(highest)!.Value, GrowthText.Of(lowest), GrowthText.Of(highest));
    }

    /// <summary>막대라 아래는 늘 0 이다. 조금씩만 오른 기간의 막대가 부풀지 않게 위는 1% 보다 낮추지 않는다. 그때와 기간 앞의 날이 든 평균이 더 높은 때는 최고가 아니라 눈금이다.</summary>
    /// <param name="growth">하루 이상.</param>
    public static ChartScale Daily(IReadOnlyList<DailyGrowth> growth)
    {
        const double least = 0.01;
        var highest = Math.Max(growth.Max(item => Math.Max(item.Levels, item.WeeklyAverage ?? 0)), least);
        var text = GrowthText.Signed(highest);
        return new(0, highest, text == GrowthText.Signed(growth.Max(item => item.Levels)) ? $"최고 {text}" : text, "0%");
    }

    private static ChartScale Between(double lowest, double highest, string low, string high) =>
        lowest == highest ? new(lowest, 1, null, low) : new(lowest, highest - lowest, $"최고 {high}", $"최저 {low}");
}
