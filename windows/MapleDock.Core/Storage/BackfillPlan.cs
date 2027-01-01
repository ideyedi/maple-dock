using MapleDock.Core.Models;

namespace MapleDock.Core.Storage;

/// <summary>비어 있는 과거 기록. 최근 날짜부터 채운다.</summary>
/// <param name="DetailDays">기록은 있으나 전투력이 달라진 까닭을 가를 심볼·HEXA 가 없는 날 수. 빈 날을 채우면 늘 수 있다.</param>
/// <param name="CallCount">지금 아는 것을 다 채우는 데 드는 호출 횟수.</param>
public sealed record BackfillPlan(GameDate First, GameDate Last, IReadOnlyList<GameDate> Days, int DetailDays, int CallCount)
{
    public bool IsEmpty => Days.Count == 0 && DetailDays == 0;

    /// <summary>호출 가운데 빈 날을 다 채운 뒤에 심볼·HEXA 를 받는 몫.</summary>
    public int DetailCalls { get; init; }

    /// <summary>하루만 채우는 계획이면 그날.</summary>
    public GameDate? OnlyDay => First == Last ? First : null;
}

public sealed partial class SnapshotStore
{
    private const string AbsentTable = """
        CREATE TABLE IF NOT EXISTS absent (
            ocid TEXT NOT NULL, date TEXT NOT NULL, PRIMARY KEY (ocid, date)
        )
        """;

    private static readonly string[] Backfilled =
        [CharacterResource.Basic.Name, CharacterResource.Stat.Name, CharacterResource.ItemEquipment.Name];

    /// <summary>확인한 날을 적지 않던 표에는 옮기는 날을 적는다. 모두 한꺼번에 다시 부르지 않게 하려는 것이다.</summary>
    private void AddAbsentCheckDate() =>
        AddColumnIfMissing("absent", "checked", $"TEXT NOT NULL DEFAULT '{GameDate.Containing(DateTimeOffset.UtcNow)}'");

    /// <summary>없는 날로 적어 둔 것을 믿는 날수.</summary>
    private const int AbsentPeriod = 30;

    /// <summary>서버에 기록이 없는 날로 적어 둔다. 서버가 잠시 잘못 답했을 수 있어 <see cref="AbsentPeriod"/> 일이 지나면 다시 부른다.</summary>
    internal Task MarkAbsentAsync(string ocid, GameDate date, GameDate today) => Run(() =>
    {
        database.Execute(
            "INSERT OR REPLACE INTO absent (ocid, date, checked) VALUES ($ocid, $date, $checked)",
            ("$ocid", ocid), ("$date", date.ToString()), ("$checked", today.ToString()));
        RaiseRecordRevision(ocid);
    });

    public Task<BackfillPlan> BackfillPlanAsync(string ocid, GameDate first, GameDate last, GameDate? today = null) => RunSummarized(Records, ocid, () =>
    {
        var saved = database.Rows(
            $"SELECT date, COUNT(*) FROM record WHERE ocid = $ocid AND resource IN ({string.Join(", ", Backfilled.Select((_, i) => $"$r{i}"))}) GROUP BY date",
            row => (Date: row.GetString(0), Count: row.GetInt32(1)),
            [("$ocid", ocid), .. Backfilled.Select((name, i) => ($"$r{i}", (object?)name))]).ToDictionary(row => row.Date, row => row.Count);
        var absent = AbsentDays(ocid, today);
        var days = new List<GameDate>();
        var callCount = 0;
        for (var day = last; day >= first; day = day.AddDays(-1))
        {
            var missing = Backfilled.Length - saved.GetValueOrDefault(day.ToString());
            if (missing <= 0 || absent.Contains(day)) continue;
            days.Add(day);
            callCount += missing;
        }
        var details = PowerDetails(ocid, first, last, today);
        var detailCalls = details.Sum(detail => detail.CallCount);
        return new BackfillPlan(first, last, days, details.Count, callCount + detailCalls) { DetailCalls = detailCalls };
    });

    private HashSet<GameDate> AbsentDays(string ocid, GameDate? today) => database.Rows(
        "SELECT date FROM absent WHERE ocid = $ocid AND checked > $since",
        row => GameDate.Parse(row.GetString(0))!.Value,
        ("$ocid", ocid), ("$since", (today ?? GameDate.Containing(DateTimeOffset.UtcNow)).AddDays(-AbsentPeriod).ToString())).ToHashSet();
}
