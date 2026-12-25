using System.Text.Json;
using MapleDock.Core.Models;
using Microsoft.Data.Sqlite;

namespace MapleDock.Core.Storage;

/// <remarks>
/// 추이는 며칠치를 한꺼번에 읽는다. 그때마다 원본을 풀면 오래 걸려, 쓰는 값만 기록할 때 뽑아 둔다.
/// 원본에서 언제든 다시 만들 수 있으므로 뽑는 값이 바뀌면 <see cref="SummaryVersion"/> 을 올린다.
/// </remarks>
public sealed partial class SnapshotStore
{
    private const int SummaryVersion = 5;

    private const string DailyTable = """
        CREATE TABLE IF NOT EXISTS daily (
            ocid TEXT NOT NULL, date TEXT NOT NULL,
            level INTEGER, experience_rate REAL, combat_power INTEGER, preset INTEGER, gear BLOB,
            symbols TEXT, hexa TEXT, hexa_stat TEXT,
            PRIMARY KEY (ocid, date)
        )
        """;

    private bool summariesReady;

    /// <summary>저장된 기록을 날짜순으로 읽는다. 서버를 부르지 않는다.</summary>
    public Task<List<DailyRecord>> HistoryAsync(string ocid, GameDate first) => Run(() => History(ocid, first));

    /// <summary>저장된 모든 날의 변화를 최근 날짜부터 읽는다. 서버를 부르지 않는다.</summary>
    public Task<List<DayLog>> DayLogsAsync(string ocid) => Run(() =>
    {
        var records = History(ocid, GameDate.FirstRecorded);
        var gear = database.Rows(
            "SELECT date, gear FROM daily WHERE ocid = $ocid AND gear IS NOT NULL",
            row => (Date: row.GetString(0), Gear: row.Blob(1)),
            ("$ocid", ocid)).ToDictionary(row => row.Date, row => row.Gear);
        var levels = database.Rows(
            "SELECT date, symbols, hexa, hexa_stat FROM daily WHERE ocid = $ocid",
            row => (Date: row.GetString(0), Symbols: Text(row, 1), Hexa: Text(row, 2), Stat: Text(row, 3)),
            ("$ocid", ocid)).ToDictionary(row => row.Date);
        var days = new List<DayState>();
        (byte[] Stored, List<GearItem> Items)? last = null;
        foreach (var record in records)
        {
            // 장비가 그대로인 날이 대부분이라, 저장한 값이 같으면 다시 풀지 않고 앞날의 목록을 넘긴다.
            var stored = gear.GetValueOrDefault(record.Date.ToString());
            if (stored is not null && !(last is { } same && stored.AsSpan().SequenceEqual(same.Stored)))
            {
                last = (stored, JsonSerializer.Deserialize(stored, GearJson.Default.ListGearItem)!);
            }
            var level = levels[record.Date.ToString()];
            days.Add(new DayState(record, stored is null ? null : last?.Items, level.Symbols, level.Hexa, level.Stat));
        }
        return DayLog.From(days, SavedDetails(ocid));

        static string? Text(SqliteDataReader row, int column) => row.IsDBNull(column) ? null : row.GetString(column);
    });

    private List<DailyRecord> History(string ocid, GameDate first)
    {
        PrepareSummaries();
        return database.Rows(
            """
            SELECT date, level, experience_rate, combat_power, preset FROM daily
            WHERE ocid = $ocid AND date >= $first ORDER BY date
            """,
            row => new DailyRecord(
                GameDate.Parse(row.GetString(0))!.Value,
                row.Optional<int>(1), row.Optional<double>(2), row.Optional<long>(3), row.Optional<int>(4)),
            ("$ocid", ocid), ("$first", first.ToString()));
    }

    /// <summary>요약을 뽑는 방식이 바뀌었으면 원본에서 다시 만든다. 풀리지 않는 원본은 그대로 두고 건너뛴다.</summary>
    private void PrepareSummaries()
    {
        if (summariesReady) return;
        var isOld = database.FirstRow("PRAGMA user_version", row => row.GetInt32(0)) != SummaryVersion;
        // 장비별 표의 값만 없으면 강화 이력만 다시 뽑는다. 번호를 올리면 몇 년치 장비까지 다시 풀어 훨씬 오래 걸린다.
        var lacksGear = !HasColumn("potential_try", "item");
        if (isOld || lacksGear)
        {
            database.InTransaction(() =>
            {
                if (lacksGear)
                {
                    foreach (var column in new[] { "time TEXT", "item TEXT", "additional INTEGER", "grade TEXT", "stack INTEGER" })
                    {
                        database.Execute($"ALTER TABLE potential_try ADD COLUMN {column}");
                    }
                }
                if (isOld) RebuildDaily();
                RecountEnhancements();
                database.Execute($"PRAGMA user_version = {SummaryVersion}");
            });
        }
        summariesReady = true;
    }

    private void RebuildDaily()
    {
        var keys = database.Rows(
            "SELECT ocid, resource, date FROM record", row => (row.GetString(0), row.GetString(1), row.GetString(2)));
        database.Execute("DROP TABLE daily");
        database.Execute(DailyTable);
        foreach (var (ocid, resource, date) in keys)
        {
            var stored = database.FirstRow(
                "SELECT body FROM record WHERE ocid = $ocid AND resource = $resource AND date = $date",
                row => row.Blob(0),
                ("$ocid", ocid), ("$resource", resource), ("$date", date))!;
            if (TryDecompress(stored) is { } body) SaveSummary(body, resource, ocid, date);
        }
    }

    private void SaveSummary(byte[] body, string resource, string ocid, string date)
    {
        if (resource == CharacterResource.Basic.Name)
        {
            var (level, rate) = JsonReading.ParseOrDefault(body, DaySummary.Level);
            UpdateDaily(ocid, date, ("level", level), ("experience_rate", rate));
        }
        else if (resource == CharacterResource.Stat.Name)
        {
            UpdateDaily(ocid, date, ("combat_power", JsonReading.ParseOrDefault(body, DaySummary.CombatPower)));
        }
        else if (resource == CharacterResource.ItemEquipment.Name)
        {
            var (preset, gear) = JsonReading.ParseOrDefault(body, DaySummary.Gear);
            UpdateDaily(ocid, date,
                ("preset", preset),
                ("gear", gear is null ? null : JsonSerializer.SerializeToUtf8Bytes(gear, GearJson.Default.ListGearItem)));
        }
        else if (resource == CharacterResource.SymbolEquipment.Name)
        {
            UpdateDaily(ocid, date, ("symbols", JsonReading.ParseOrDefault(body, LevelText.Symbols)));
        }
        else if (resource == CharacterResource.HexaMatrix.Name)
        {
            UpdateDaily(ocid, date, ("hexa", JsonReading.ParseOrDefault(body, LevelText.Cores)));
        }
        else if (resource == CharacterResource.HexaMatrixStat.Name)
        {
            UpdateDaily(ocid, date, ("hexa_stat", JsonReading.ParseOrDefault(body, LevelText.Stats)));
        }
    }

    private void UpdateDaily(string ocid, string date, params (string Column, object? Value)[] values)
    {
        var columns = values.Select(value => value.Column).ToArray();
        database.Execute(
            $"""
            INSERT INTO daily (ocid, date, {string.Join(", ", columns)})
            VALUES ($ocid, $date, {string.Join(", ", columns.Select(column => $"${column}"))})
            ON CONFLICT (ocid, date) DO UPDATE SET {string.Join(", ", columns.Select(column => $"{column} = excluded.{column}"))}
            """,
            [("$ocid", ocid), ("$date", date), .. values.Select(value => ($"${value.Column}", value.Value))]);
    }
}
