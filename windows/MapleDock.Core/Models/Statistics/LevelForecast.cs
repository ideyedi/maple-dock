namespace MapleDock.Core.Models;

/// <summary>최근 속도로 다음 레벨까지 며칠 걸리는지. 셈하는 법은 앱이 정한 것이다.</summary>
/// <param name="Level">오를 레벨.</param>
/// <param name="Soonest">28일 평균과 최근 7일 평균 가운데 빠른 쪽으로 셈한 날 수. 마지막 기록에서부터다.</param>
/// <param name="Latest">느린 쪽으로 셈한 날 수. 평균이 하나뿐이거나 같으면 <paramref name="Soonest"/> 와 같다.</param>
public sealed record LevelForecast(int Level, int Soonest, int Latest)
{
    /// <summary>이날 299 레벨에 필요한 경험치가 줄고, 300 레벨은 그만큼 경험치를 더 받으며 최고 레벨에서 풀렸다(넥슨 업데이트 공지 818).</summary>
    private static readonly GameDate Eased299 = GameDate.Parse("2026-12-17")!.Value;

    /// <summary>
    /// 비율은 소수 셋째 자리까지 와서, 이보다 낮은 날로는 레벨에 필요한 경험치를 어림하지 않는다.
    /// 여기서 어긋나는 것이 0.2% 까지라 365일짜리 예상도 하루 안에서만 흔들린다.
    /// </summary>
    private const decimal LowestRate = 0.5m;

    /// <summary>
    /// 하루에 오른 것을 모두 지금 레벨의 비율로 센다. 지금 레벨에서 오른 날은 비율의 차이고, 앞 레벨의 날과 레벨이 오른 날은 경험치를 지금 레벨에 필요한 경험치로 나눈 것이다.
    /// 쓸 날이 적거나 너무 먼 때는 null.
    /// </summary>
    /// <param name="records">저장된 모든 기록. 날짜순.</param>
    /// <param name="last">조회할 수 있는 가장 최근 날.</param>
    public static LevelForecast? From(IReadOnlyList<DailyRecord> records, GameDate last)
    {
        // 이진 소수로 셈하면 꼭 15일인 것이 올림에서 16일이 된다.
        var known = records.Where(record => record is { Level: not null, ExperienceRate: not null })
            .Select(record => (record.Date, Level: record.Level!.Value, Rate: (decimal)record.ExperienceRate!.Value, record.Experience)).ToList();
        if (known.Count == 0 || known[^1].Date < last.AddDays(-3)) return null;

        var now = known[^1];
        // 레벨마다 필요한 경험치. 비율이 가장 높은 날의 것이 가장 덜 어긋난다. 299 와 300 은 달라지기 전의 날을 쓰지 않는다.
        var needed = known.Where(day => day.Rate >= LowestRate && day.Experience > 0 && (day.Level is not (299 or 300) || day.Date >= Eased299))
            .GroupBy(day => day.Level).ToDictionary(days => days.Key, days => days.OrderByDescending(day => day.Rate).Select(day => day.Experience!.Value / day.Rate * 100).First());
        var gains = known.Zip(known.Skip(1))
            .Where(pair => pair.First.Date.AddDays(1) == pair.Second.Date && pair.Second.Date > now.Date.AddDays(-28)
                && (pair.First.Level is not (299 or 300) && pair.Second.Level is not (299 or 300) || pair.Second.Date > Eased299))
            .Select(pair => (pair.Second.Date, Rate: Gain(pair.First, pair.Second)))
            .Where(gain => gain.Rate is not null).Select(gain => (gain.Date, Rate: gain.Rate!.Value)).ToList();
        if (gains.Count < 7) return null;

        var week = gains.Where(gain => gain.Date > now.Date.AddDays(-7)).ToList();
        var paces = (week.Count >= 4 ? new[] { gains, week } : [gains]).Select(pace => (pace.Count, Total: pace.Sum(gain => gain.Rate))).ToList();
        // 오른 것이 아주 작으면 나눈 몫이 int 나 decimal 을 넘어, 너무 먼지를 나누기 전에 곱셈으로 가린다.
        if (paces.Any(pace => pace.Total <= 0 || (100 - now.Rate) * pace.Count > 365 * pace.Total)) return null;

        // 평균을 먼저 내면 나누어떨어지지 않은 몫이 올림에서 하루를 더한다.
        var days = paces.Select(pace => (int)Math.Ceiling((100 - now.Rate) * pace.Count / pace.Total)).ToList();
        return new LevelForecast(now.Level + 1, days.Min(), days.Max());

        // 모르는 것이 있으면 null. 두 레벨 넘게 오른 날은 가운데 레벨에 필요한 경험치를 알 수 없다.
        decimal? Gain((GameDate Date, int Level, decimal Rate, long? Experience) first, (GameDate Date, int Level, decimal Rate, long? Experience) second)
        {
            if (first.Level == now.Level && second.Level == now.Level) return second.Rate - first.Rate;
            if (!needed.TryGetValue(now.Level, out var whole) || first.Experience is not { } before || second.Experience is not { } after) return null;
            if (first.Level == second.Level) return ((decimal)after - before) / whole * 100;
            return second.Level == first.Level + 1 && needed.TryGetValue(first.Level, out var left) ? (left - before + after) / whole * 100 : null;
        }
    }
}
