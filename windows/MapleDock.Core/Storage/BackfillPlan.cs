using MapleDock.Core.Models;

namespace MapleDock.Core.Storage;

/// <summary>비어 있는 과거 기록. 최근 날짜부터 채운다.</summary>
/// <param name="CallCount">다 채우는 데 드는 호출 횟수.</param>
public sealed record BackfillPlan(IReadOnlyList<GameDate> Days, int CallCount);

public sealed partial class SnapshotStore
{
    private const string AbsentTable = """
        CREATE TABLE IF NOT EXISTS absent (
            ocid TEXT NOT NULL, date TEXT NOT NULL, PRIMARY KEY (ocid, date)
        )
        """;

    private static readonly string[] Backfilled =
        [CharacterResource.Basic.Name, CharacterResource.Stat.Name, CharacterResource.ItemEquipment.Name];

    /// <summary>서버에 기록이 없는 날로 적어 두어 다시 부르지 않게 한다.</summary>
    internal Task MarkAbsentAsync(string ocid, GameDate date) => Run(() => database.Execute(
        "INSERT OR IGNORE INTO absent (ocid, date) VALUES ($ocid, $date)", ("$ocid", ocid), ("$date", date.ToString())));

    public Task<BackfillPlan> BackfillPlanAsync(string ocid, GameDate first, GameDate last) => Run(() =>
    {
        var saved = database.Rows(
            $"SELECT date, COUNT(*) FROM record WHERE ocid = $ocid AND resource IN ({string.Join(", ", Backfilled.Select((_, i) => $"$r{i}"))}) GROUP BY date",
            row => (Date: row.GetString(0), Count: row.GetInt32(1)),
            [("$ocid", ocid), .. Backfilled.Select((name, i) => ($"$r{i}", (object?)name))]).ToDictionary(row => row.Date, row => row.Count);
        var absent = database.Rows("SELECT date FROM absent WHERE ocid = $ocid", row => row.GetString(0), ("$ocid", ocid)).ToHashSet();
        var days = new List<GameDate>();
        var callCount = 0;
        for (var day = last; day >= first; day = day.AddDays(-1))
        {
            var missing = Backfilled.Length - saved.GetValueOrDefault(day.ToString());
            if (missing <= 0 || absent.Contains(day.ToString())) continue;
            days.Add(day);
            callCount += missing;
        }
        return new BackfillPlan(days, callCount);
    });
}
