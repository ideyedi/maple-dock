using System.Collections.Concurrent;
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
    private const int SummaryVersion = 8;

    private const string DailyTable = """
        CREATE TABLE IF NOT EXISTS daily (
            ocid TEXT NOT NULL, date TEXT NOT NULL,
            level INTEGER, experience_rate REAL, experience INTEGER, combat_power INTEGER, preset INTEGER, gear BLOB,
            symbols TEXT, hexa TEXT, hexa_stat TEXT, stats TEXT,
            PRIMARY KEY (ocid, date)
        )
        """;

    /// <summary>다시 만들 요약. through 는 여기까지 만들었다는 날짜다. 다 만들면 줄을 지운다.</summary>
    private const string PendingTable = """
        CREATE TABLE IF NOT EXISTS summary_pending (
            source TEXT NOT NULL, owner TEXT NOT NULL, through TEXT NOT NULL,
            PRIMARY KEY (source, owner)
        )
        """;

    // 요약의 원본이 든 표.
    private const string Records = "record", Enhancements = "enhancement_page";

    /// <summary>한 번에 다시 만드는 날수.</summary>
    private const int PartDays = 8;

    /// <summary>화면이 마지막으로 읽으려 한 것.</summary>
    private (string Source, string Owner) awaited = ("", "");

    /// <summary>저장된 기록을 날짜순으로 읽는다. 서버를 부르지 않는다.</summary>
    public Task<List<DailyRecord>> HistoryAsync(string ocid, GameDate first) => RunSummarized(Records, ocid, () => History(ocid, first));

    /// <summary>저장된 모든 날의 변화를 최근 날짜부터 읽는다. 서버를 부르지 않는다.</summary>
    public Task<List<DayLog>> DayLogsAsync(string ocid) => RunSummarized(Records, ocid, () => DayLog.From(DayStates(ocid, GameDate.FirstRecorded), SavedDetails(ocid)));

    /// <param name="through">null 이면 끝까지.</param>
    private List<DayState> DayStates(string ocid, GameDate first, GameDate? through = null)
    {
        (byte[] Stored, List<GearItem> Items)? last = null;
        var known = new Dictionary<string, GearItem>();
        // 장비가 커서 여러 번 나눠 읽으면 그때마다 표를 다 훑는다. 한 번에 읽는다.
        return Daily(ocid, first, "gear, symbols, hexa, hexa_stat, stats", (row, record) => new DayState(
            record, row.IsDBNull(6) ? null : Gear(row.Blob(6)), Text(row, 7), Text(row, 8), Text(row, 9), Text(row, 10)), through);

        // 장비가 그대로인 날이 대부분이라, 저장한 값이 같으면 다시 풀지 않고 앞날의 목록을 넘긴다.
        List<GearItem> Gear(byte[] stored)
        {
            if (last is not { } same || !stored.AsSpan().SequenceEqual(same.Stored))
            {
                using var json = JsonDocument.Parse(stored);
                last = same = (stored, [.. json.RootElement.EnumerateArray().Select(Item)]);
            }
            return same.Items;
        }

        // 바뀐 날에도 한두 곳만 다르다. 나머지는 앞서 푼 것을 쓴다.
        GearItem Item(JsonElement json)
        {
            var text = json.GetRawText();
            if (!known.TryGetValue(text, out var item)) known[text] = item = json.Deserialize(GearJson.Default.GearItem)!;
            return item;
        }

        static string? Text(SqliteDataReader row, int column) => row.IsDBNull(column) ? null : row.GetString(column);
    }

    private List<DailyRecord> History(string ocid, GameDate first) => Daily(ocid, first, "NULL", (_, record) => record);

    /// <summary>날짜순으로 읽는다.</summary>
    /// <param name="columns">기록 말고 더 읽을 칸. 일곱째부터 온다.</param>
    /// <param name="last">null 이면 끝까지.</param>
    private List<T> Daily<T>(string ocid, GameDate first, string columns, Func<SqliteDataReader, DailyRecord, T> read, GameDate? last = null) => database.Rows(
        $"""
        SELECT date, level, experience_rate, combat_power, preset, experience, {columns} FROM daily
        WHERE ocid = $ocid AND date >= $first AND ($last IS NULL OR date <= $last) ORDER BY date
        """,
        row => read(row, new DailyRecord(
            GameDate.Parse(row.GetString(0))!.Value,
            row.Optional<int>(1), row.Optional<double>(2), row.Optional<long>(3), row.Optional<int>(4), row.Optional<long>(5))),
        ("$ocid", ocid), ("$first", first.ToString()), ("$last", last?.ToString()));

    /// <summary>
    /// 요약을 뽑는 방식이 바뀌었으면 비우고, 다시 만들 것을 적어 둔다. 만드는 일은 나눠서 하므로(<see cref="RebuildPart"/>) 도중에 꺼도 이어진다.
    /// 옛 버전의 앱을 켜면 그 앱이 제 방식으로 모두 다시 만들고 번호를 되돌려, 이 버전으로 돌아왔을 때 처음부터 다시 한다.
    /// </summary>
    private void ResetOldSummaries()
    {
        if (database.FirstRow("PRAGMA user_version", row => row.GetInt32(0)) == SummaryVersion) return;
        database.InTransaction(() =>
        {
            foreach (var (table, column, type) in AddedTryColumns) AddColumnIfMissing(table, column, type);
            database.Execute(TryIndexes);
            database.Execute("DROP TABLE daily");
            database.Execute(DailyTable);
            database.Execute("DELETE FROM summary_pending");
            database.Execute($"INSERT INTO summary_pending SELECT DISTINCT '{Records}', ocid, '' FROM record");
            database.Execute($"INSERT INTO summary_pending SELECT DISTINCT '{Enhancements}', account, '' FROM enhancement_page");
            database.Execute($"PRAGMA user_version = {SummaryVersion}");
        });
    }

    /// <summary>이 캐릭터의 날짜별 요약을 아직 다시 만들지 않았다. 그동안 <see cref="HistoryAsync"/> 와 <see cref="DayLogsAsync"/> 는 다 만들 때까지 기다린다.</summary>
    public Task<bool> IsRebuildingAsync(string ocid) => Run(() => IsPending(Records, ocid));

    /// <summary>남은 요약을 모두 다시 만든다. 화면이 기다리는 것이 있으면 그것부터 한다.</summary>
    public async Task RebuildSummariesAsync()
    {
        while (await Run(RebuildPart)) { }
    }

    /// <summary>요약이 덜 만들어졌으면 마저 만들고 읽는다.</summary>
    /// <param name="source">원본이 든 표. <see cref="Records"/> 나 <see cref="Enhancements"/>.</param>
    private async Task<T> RunSummarized<T>(string source, string owner, Func<T> read)
    {
        await Run(() => awaited = (source, owner));
        while (await Run(() => IsPending(source, owner) && RebuildPart())) { }
        return await Run(read);
    }

    private bool IsPending(string source, string owner) => database.FirstRow(
        "SELECT 1 FROM summary_pending WHERE source = $source AND owner = $owner", _ => true, ("$source", source), ("$owner", owner));

    /// <summary>며칠치만 다시 만든다. 한 번에 다 하면 그동안 다른 읽기와 쓰기가 모두 기다린다. 남은 것이 없으면 false.</summary>
    /// <remarks>그사이 새로 받은 기록은 받을 때 요약까지 적는다. 여기서는 원본에 있는 종류의 칸만 고쳐, 그것을 지우지 않는다.</remarks>
    private bool RebuildPart()
    {
        var next = database.FirstRow<(string Source, string Owner, string Through)?>(
            "SELECT source, owner, through FROM summary_pending ORDER BY (source = $source AND owner = $owner) DESC, source DESC, owner LIMIT 1",
            row => (row.GetString(0), row.GetString(1), row.GetString(2)),
            ("$source", awaited.Source), ("$owner", awaited.Owner));
        if (next is not { } pending) return false;
        var (source, owner, through) = pending;
        var days = database.Rows(
            $"SELECT DISTINCT date FROM {source} WHERE {(source == Records ? "ocid" : "account")} = $owner AND date > $through ORDER BY date LIMIT {PartDays}",
            row => row.GetString(0), ("$owner", owner), ("$through", through));
        database.InTransaction(() =>
        {
            if (days.Count > 0)
            {
                if (source == Records) SummarizeAgain(owner, days[0], days[^1]);
                else CountAgain(owner, days[0], days[^1]);
            }
            database.Execute(
                days.Count < PartDays
                    ? "DELETE FROM summary_pending WHERE source = $source AND owner = $owner"
                    : "UPDATE summary_pending SET through = $through WHERE source = $source AND owner = $owner",
                [("$source", source), ("$owner", owner), .. days.Count < PartDays ? Array.Empty<(string, object?)>() : [("$through", days[^1])]]);
        });
        return true;
    }

    /// <summary>풀리지 않는 원본은 건너뛴다. 원본을 푸는 데 대부분이 걸려 여럿을 함께 푼다.</summary>
    private void SummarizeAgain(string ocid, string first, string last)
    {
        var rows = database.Rows(
            "SELECT resource, date, body FROM record WHERE ocid = $ocid AND date BETWEEN $first AND $last",
            row => (Resource: row.GetString(0), Date: row.GetString(1), Stored: row.Blob(2)),
            ("$ocid", ocid), ("$first", first), ("$last", last));
        // 장비의 응답만 크다. 줄을 차례대로 똑같이 나누면 장비가 한쪽에 몰린다.
        var summaries = Partitioner.Create(rows, loadBalance: true).AsParallel().Select(row => (row.Date, Values: TryDecompress(row.Stored) is { } body ? Summarize(body, row.Resource) : []));
        foreach (var (date, values) in summaries) UpdateDaily(ocid, date, values);
    }

    /// <summary>응답 하나에서 <c>daily</c> 에 적을 칸과 값. 적을 것이 없는 종류면 비어 있다.</summary>
    private static (string Column, object? Value)[] Summarize(byte[] body, string resource)
    {
        if (resource == CharacterResource.Basic.Name)
        {
            var (level, rate) = JsonReading.ParseOrDefault(body, DaySummary.Level);
            return [("level", level), ("experience_rate", rate), ("experience", JsonReading.ParseOrDefault(body, DaySummary.Experience))];
        }
        if (resource == CharacterResource.Stat.Name)
        {
            return [("combat_power", JsonReading.ParseOrDefault(body, DaySummary.CombatPower)), ("stats", JsonReading.ParseOrDefault(body, StatText.Read))];
        }
        if (resource == CharacterResource.ItemEquipment.Name)
        {
            var (preset, gear) = JsonReading.ParseOrDefault(body, DaySummary.Gear);
            return [("preset", preset), ("gear", gear is null ? null : JsonSerializer.SerializeToUtf8Bytes(gear, GearJson.Default.ListGearItem))];
        }
        if (resource == CharacterResource.SymbolEquipment.Name) return [("symbols", JsonReading.ParseOrDefault(body, LevelText.Symbols))];
        if (resource == CharacterResource.HexaMatrix.Name) return [("hexa", JsonReading.ParseOrDefault(body, LevelText.Cores))];
        if (resource == CharacterResource.HexaMatrixStat.Name) return [("hexa_stat", JsonReading.ParseOrDefault(body, LevelText.Stats))];
        return [];
    }

    private void UpdateDaily(string ocid, string date, (string Column, object? Value)[] values)
    {
        if (values.Length == 0) return;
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
