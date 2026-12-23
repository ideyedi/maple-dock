using System.Globalization;
using System.Text.Json;
using MapleDock.Core.Models;
using Microsoft.Data.Sqlite;

namespace MapleDock.Core.Storage;

/// <summary>하루의 기록과, 바로 앞 기록에서 달라진 것.</summary>
/// <param name="Previous">견준 앞 기록. 첫 기록이면 null. 빈 날이 있으면 전날이 아닐 수 있다.</param>
/// <param name="Symbols">레벨이 달라진 심볼. 두 날 모두 받아 둔 때만 안다.</param>
/// <param name="Hexa">레벨이 달라진 HEXA 코어와 HEXA 스탯. 두 날 모두 받아 둔 때만 안다.</param>
public sealed record DayLog(
    DailyRecord Record, DailyRecord? Previous, IReadOnlyList<GearChange> Gear,
    IReadOnlyList<LevelChange> Symbols, IReadOnlyList<LevelChange> Hexa);

/// <remarks>
/// 추이는 며칠치를 한꺼번에 읽는다. 그때마다 원본을 풀면 오래 걸려, 쓰는 값만 기록할 때 뽑아 둔다.
/// 원본에서 언제든 다시 만들 수 있으므로 뽑는 값이 바뀌면 <see cref="SummaryVersion"/> 을 올린다.
/// </remarks>
public sealed partial class SnapshotStore
{
    private const int SummaryVersion = 4;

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
        var logs = new List<DayLog>();
        DailyRecord? previous = null;
        (byte[] Stored, List<GearItem> Items)? last = null;
        foreach (var record in records)
        {
            List<GearChange> changes = [];
            // 장비가 그대로인 날이 대부분이라, 저장한 값이 같으면 풀지 않는다.
            if (gear.GetValueOrDefault(record.Date.ToString()) is { } stored && !(last is { } same && stored.AsSpan().SequenceEqual(same.Stored)))
            {
                var items = JsonSerializer.Deserialize(stored, GearJson.Default.ListGearItem)!;
                if (last is { } worn) changes = GearChange.Between(worn.Items, items);
                last = (stored, items);
            }
            var after = levels[record.Date.ToString()];
            var before = previous is null ? default : levels[previous.Date.ToString()];
            logs.Add(new DayLog(
                record, previous, changes,
                [.. LevelText.Between(before.Symbols, after.Symbols)],
                [.. LevelText.Between(before.Hexa, after.Hexa), .. LevelText.Between(before.Stat, after.Stat)]));
            previous = record;
        }
        logs.Reverse();
        return logs;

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
        if (database.FirstRow("PRAGMA user_version", row => row.GetInt32(0)) != SummaryVersion)
        {
            var keys = database.Rows(
                "SELECT ocid, resource, date FROM record", row => (row.GetString(0), row.GetString(1), row.GetString(2)));
            database.InTransaction(() =>
            {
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
                database.Execute($"PRAGMA user_version = {SummaryVersion}");
            });
        }
        summariesReady = true;
    }

    /// <summary>접속하지 않은 날 등은 값이 비어 올 수 있다. 원본은 따로 남으므로, 풀지 못했거나 게임에 나올 수 없는 값은 비워 둔다.</summary>
    private void SaveSummary(byte[] body, string resource, string ocid, string date)
    {
        if (resource == CharacterResource.Basic.Name)
        {
            var (level, rate) = ReadOrDefault(body, json => (json.OptionalInteger("character_level"), json.OptionalText("character_exp_rate")));
            UpdateDaily(ocid, date, ("level", level is >= 0 and <= 1_000 ? level : null), ("experience_rate", ParseRate(rate)));
        }
        else if (resource == CharacterResource.Stat.Name)
        {
            var power = ReadOrDefault(body, json => json
                .OptionalItems("final_stat", stat => (Name: stat.OptionalText("stat_name"), Value: stat.OptionalText("stat_value")))
                ?.FirstOrDefault(stat => stat.Name == "전투력").Value);
            UpdateDaily(ocid, date, ("combat_power", long.TryParse(power, out var number) && number is >= 0 and <= 1_000_000_000_000_000 ? number : null));
        }
        else if (resource == CharacterResource.ItemEquipment.Name)
        {
            var (preset, gear) = ReadOrDefault(body, json => (json.OptionalInteger("preset_no"), GearItem.Read(json)));
            UpdateDaily(ocid, date,
                ("preset", preset),
                ("gear", gear is null ? null : JsonSerializer.SerializeToUtf8Bytes(gear, GearJson.Default.ListGearItem)));
        }
        else if (resource == CharacterResource.SymbolEquipment.Name)
        {
            UpdateDaily(ocid, date, ("symbols", ReadOrDefault(body, LevelText.Symbols)));
        }
        else if (resource == CharacterResource.HexaMatrix.Name)
        {
            UpdateDaily(ocid, date, ("hexa", ReadOrDefault(body, LevelText.Cores)));
        }
        else if (resource == CharacterResource.HexaMatrixStat.Name)
        {
            UpdateDaily(ocid, date, ("hexa_stat", ReadOrDefault(body, LevelText.Stats)));
        }
    }

    private static double? ParseRate(string? text) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var rate) && rate is >= 0 and <= 100 ? rate : null;

    private static T? ReadOrDefault<T>(byte[] body, Func<JsonElement, T> read)
    {
        try
        {
            return JsonReading.Parse(body, read);
        }
        catch (JsonException)
        {
            return default;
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
