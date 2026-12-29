namespace MapleDock.Core.Models;

/// <summary>최근 속도로 다음 레벨까지 며칠 걸리는지. 셈하는 법은 앱이 정한 것이다.</summary>
/// <param name="Level">오를 레벨.</param>
/// <param name="Soonest">28일 평균과 최근 7일 평균 가운데 빠른 쪽으로 셈한 날 수. 마지막 기록에서부터다.</param>
/// <param name="Latest">느린 쪽으로 셈한 날 수. 평균이 하나뿐이거나 같으면 <paramref name="Soonest"/> 와 같다.</param>
public sealed record LevelForecast(int Level, int Soonest, int Latest)
{
    /// <summary>이날 299 레벨에 필요한 경험치가 줄고, 300 레벨은 그만큼 경험치를 더 받으며 최고 레벨에서 풀렸다(넥슨 업데이트 공지 818).</summary>
    private static readonly GameDate Eased299 = GameDate.Parse("2026-12-17")!.Value;

    /// <summary>레벨마다 필요한 경험치가 달라, 지금 레벨에서 하루 동안 오른 비율만 쓴다. 쓸 날이 적거나 너무 먼 때는 null.</summary>
    /// <param name="records">저장된 모든 기록. 날짜순.</param>
    /// <param name="last">조회할 수 있는 가장 최근 날.</param>
    public static LevelForecast? From(IReadOnlyList<DailyRecord> records, GameDate last)
    {
        // 이진 소수로 셈하면 꼭 15일인 것이 올림에서 16일이 된다.
        var known = records.Where(record => record is { Level: not null, ExperienceRate: not null })
            .Select(record => (record.Date, Level: record.Level!.Value, Rate: (decimal)record.ExperienceRate!.Value)).ToList();
        if (known.Count == 0 || known[^1].Date < last.AddDays(-3)) return null;

        var now = known[^1];
        var gains = known.Zip(known.Skip(1))
            .Where(pair => pair.First.Level == now.Level && pair.Second.Level == now.Level
                && pair.First.Date.AddDays(1) == pair.Second.Date && pair.Second.Date > now.Date.AddDays(-28)
                && (now.Level is not (299 or 300) || pair.Second.Date > Eased299))
            .Select(pair => (pair.Second.Date, Rate: pair.Second.Rate - pair.First.Rate)).ToList();
        if (gains.Count < 7) return null;

        var week = gains.Where(gain => gain.Date > now.Date.AddDays(-7)).ToList();
        var paces = (week.Count >= 4 ? new[] { gains, week } : [gains]).Select(pace => (pace.Count, Total: pace.Sum(gain => gain.Rate))).ToList();
        // 오른 것이 아주 작으면 나눈 몫이 int 나 decimal 을 넘어, 너무 먼지를 나누기 전에 곱셈으로 가린다.
        if (paces.Any(pace => pace.Total <= 0 || (100 - now.Rate) * pace.Count > 365 * pace.Total)) return null;

        // 평균을 먼저 내면 나누어떨어지지 않은 몫이 올림에서 하루를 더한다.
        var days = paces.Select(pace => (int)Math.Ceiling((100 - now.Rate) * pace.Count / pace.Total)).ToList();
        return new LevelForecast(now.Level + 1, days.Min(), days.Max());
    }
}
