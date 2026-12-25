namespace MapleDock.Core.Models;

/// <summary>하루 동안 오른 레벨. 경험치 비율까지 넣어 250 레벨 50% 를 250.5 로 센다.</summary>
/// <param name="WeeklyAverage">이날까지 7일의 하루 평균. 그중 값이 있는 날이 나흘이 안 되면 null.</param>
public sealed record DailyGrowth(GameDate Date, double Levels, double? WeeklyAverage)
{
    /// <summary>날짜순 기록에서 하루 성장량을 구한다. 전날 기록이 없는 날은 며칠치인지 나눌 수 없어 뺀다.</summary>
    public static List<DailyGrowth> From(IReadOnlyList<DailyRecord> records)
    {
        var gains = records.Zip(records.Skip(1))
            .Where(pair => pair.First.Date.AddDays(1) == pair.Second.Date && Height(pair.First) is not null && Height(pair.Second) is not null)
            .Select(pair => (pair.Second.Date, Levels: Height(pair.Second)!.Value - Height(pair.First)!.Value))
            .ToList();
        return [.. gains.Select((gain, index) =>
        {
            var week = gains.Take(index + 1).TakeLast(7).Where(other => other.Date > gain.Date.AddDays(-7)).ToList();
            return new DailyGrowth(gain.Date, gain.Levels, week.Count >= 4 ? week.Sum(day => day.Levels) / week.Count : null);
        })];
    }

    /// <summary>
    /// 기간에 모두 오른 레벨. 빠진 날의 몫도 들어가도록 하루 성장량을 더하지 않고 처음과 끝을 견준다.
    /// 첫날에도 성장량이 있으면(전날 기록이 기간 밖에 있으면) 그 전날부터 센다.
    /// </summary>
    /// <param name="records">기간의 기록. 날짜순.</param>
    /// <param name="growth">같은 기간의 하루 성장량. 하루 이상.</param>
    public static double Total(IReadOnlyList<DailyRecord> records, IReadOnlyList<DailyGrowth> growth)
    {
        var known = records.Where(record => Height(record) is not null).ToList();
        var before = growth[0].Date == known[0].Date ? growth[0].Levels : 0;
        return Height(known[^1])!.Value - Height(known[0])!.Value + before;
    }

    /// <summary>레벨과 경험치 비율을 이은 값. 250 레벨 50% 는 250.5.</summary>
    public static double? Height(DailyRecord record) => record.Level + (record.ExperienceRate ?? 0) / 100;
}
