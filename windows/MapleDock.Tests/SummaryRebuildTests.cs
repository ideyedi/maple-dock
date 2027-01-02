using MapleDock.Core.Models;
using MapleDock.Core.Storage;

namespace MapleDock.Tests;

/// <summary>요약을 뽑는 방식이 바뀐 앱을 켰을 때.</summary>
public class SummaryRebuildTests : StoreTests
{
    private static readonly GameDate First = Stub.Day("2026-11-01");
    private const int Days = 30;

    /// <summary>날마다 레벨이 하나씩 오르는 기록.</summary>
    private async Task Seed(params string[] characters)
    {
        using var store = new SnapshotStore(File);
        foreach (var ocid in characters)
        {
            for (var day = 0; day < Days; day++)
            {
                await store.SaveRecordAsync(Stub.Utf8($$"""{"character_level":{{200 + day}}}"""), CharacterResource.Basic, ocid, First.AddDays(day));
                await store.SaveRecordAsync(
                    Stub.Utf8($$"""{"final_stat":[{"stat_name":"전투력","stat_value":"{{1000 + day}}"},{"stat_name":"STR","stat_value":"{{day}}"}]}"""),
                    CharacterResource.Stat, ocid, First.AddDays(day));
                await store.SaveRecordAsync(Stub.Utf8("""{"preset_no":1}"""), CharacterResource.ItemEquipment, ocid, First.AddDays(day));
            }
        }
    }

    private void Sql(params string[] statements)
    {
        using var database = new SqliteDatabase(File);
        foreach (var sql in statements) database.Execute(sql);
    }

    /// <summary>1.0.2 가 켜져 제 방식으로 요약을 다시 만들었다.</summary>
    private void OpenOldApp() => Sql(
        "DROP TABLE daily",
        """
        CREATE TABLE daily (
            ocid TEXT NOT NULL, date TEXT NOT NULL,
            level INTEGER, experience_rate REAL, combat_power INTEGER, preset INTEGER, gear BLOB, symbols TEXT, hexa TEXT, hexa_stat TEXT,
            PRIMARY KEY (ocid, date)
        )
        """,
        "INSERT INTO daily (ocid, date, level) SELECT ocid, date, 1 FROM record WHERE resource = 'basic'",
        "PRAGMA user_version = 4");

    private static async Task AssertComplete(SnapshotStore store, string ocid)
    {
        var logs = await store.DayLogsAsync(ocid);
        Assert.Equal(Enumerable.Range(200, Days).Reverse(), logs.Select(log => log.Record.Level!.Value));
        Assert.Equal(Days - 1, logs.Count(log => log.Gain?.Stats is [{ Name: "STR", After: var after, Before: var before }] && after - before == 1));
        Assert.False(await store.IsRebuildingAsync(ocid));
    }

    [Fact]
    public async Task 옛_버전에_다녀와도_처음부터_다시_만든다()
    {
        await Seed("a", "b");
        for (var round = 0; round < 2; round++)
        {
            OpenOldApp();
            using var store = new SnapshotStore(File);
            Assert.True(await store.IsRebuildingAsync("a"));
            await AssertComplete(store, "a");
            // 보지 않은 캐릭터는 남아 있고, 뒤에서 마저 만든다.
            Assert.True(await store.IsRebuildingAsync("b"));
            // 다시 만들던 도중에 옛 버전을 켜도 같다.
            if (round == 0) continue;
            await store.RebuildSummariesAsync();
            Assert.False(await store.IsRebuildingAsync("b"));
            await AssertComplete(store, "b");
        }
        // 다 만든 뒤에는 다시 만들지 않는다.
        Assert.False(await Open().IsRebuildingAsync("a"));
    }

    [Fact]
    public async Task 도중에_꺼도_만든_다음_날부터_이어진다()
    {
        await Seed("a");
        // 열흘째까지 만들고 꺼졌다. 만든 것은 1 로 적어 다시 만든 것과 가린다.
        Sql($"INSERT INTO summary_pending VALUES ('record', 'a', '{First.AddDays(9)}')", "UPDATE daily SET level = 1", $"DELETE FROM daily WHERE date > '{First.AddDays(9)}'");
        var levels = (await Open().HistoryAsync("a", First)).Select(record => record.Level!.Value);
        Assert.Equal([.. Enumerable.Repeat(1, 10), .. Enumerable.Range(210, Days - 10)], levels);
    }

    [Fact]
    public async Task 다시_만드는_동안_받은_기록이_빠지지_않는다()
    {
        await Seed("a");
        OpenOldApp();
        var store = Open();
        // 새 날, 만들 차례가 오지 않은 날의 심볼, 앞의 빈 날.
        await store.SaveRecordAsync(Stub.Utf8("""{"character_level":290}"""), CharacterResource.Basic, "a", First.AddDays(Days));
        await store.SaveRecordAsync(Stub.Utf8("""{"symbol":[{"symbol_name":"가","symbol_level":1}]}"""), CharacterResource.SymbolEquipment, "a", First.AddDays(20));
        await store.SaveRecordAsync(Stub.Utf8("""{"symbol":[{"symbol_name":"가","symbol_level":2}]}"""), CharacterResource.SymbolEquipment, "a", First.AddDays(21));
        await store.SaveRecordAsync(Stub.Utf8("""{"character_level":199}"""), CharacterResource.Basic, "a", First.AddDays(-1));
        Assert.True(await store.IsRebuildingAsync("a"));

        var logs = await store.DayLogsAsync("a");
        Assert.Equal([290, .. Enumerable.Range(199, Days + 1).Reverse()], logs.Select(log => log.Record.Level!.Value));
        Assert.Equal([First.AddDays(21)], logs.Where(log => log.Symbols.Count > 0).Select(log => log.Record.Date));
    }

    [Fact]
    public async Task 경험치를_뽑지_않던_앱의_기록에서도_경험치가_나온다()
    {
        using (var store = new SnapshotStore(File))
        {
            string[] bodies = ["""{"character_level":280,"character_exp_rate":"12.500","character_exp":1234567890123}""", """{"character_level":280,"character_exp_rate":"13.000","character_exp":"2000"}""", """{"character_level":280,"character_exp":null}""", """{"character_level":280,"character_exp":[1]}"""];
            foreach (var (day, body) in bodies.Index()) await store.SaveRecordAsync(Stub.Utf8(body), CharacterResource.Basic, "a", First.AddDays(day));
        }
        // 앞 판의 요약에는 경험치의 칸이 없다.
        Sql("ALTER TABLE daily DROP COLUMN experience", "PRAGMA user_version = 7");
        var records = await Open().HistoryAsync("a", First);
        Assert.Equal([1_234_567_890_123, 2000, null, null], records.Select(record => record.Experience));
        // 경험치를 읽지 못해도 레벨은 남는다.
        Assert.All(records, record => Assert.Equal(280, record.Level));
    }

    [Fact]
    public async Task 처음_받는_캐릭터는_정리하지_않는다()
    {
        await Seed("a");
        Assert.False(await Open().IsRebuildingAsync("a"));
    }
}
