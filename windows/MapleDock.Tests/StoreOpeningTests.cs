using MapleDock.Core.Models;
using MapleDock.Core.Storage;
using Microsoft.Data.Sqlite;

namespace MapleDock.Tests;

/// <summary>앱을 켜서 저장소를 열 때. 사용자가 몇 달을 받아 둔 기록이라 어떤 판의 파일이든 잃지 않아야 한다.</summary>
public class StoreOpeningTests : StoreTests
{
    private static readonly GameDate Day = Stub.Day("2026-12-20");
    private static readonly AccountId Account = AccountId.Parse("mine")!;

    /// <summary>다시 받을 수 없거나 받는 데 오래 걸리는 것. 옛 판에 있던 칸만 견준다.</summary>
    private static readonly string[] Kept =
    [
        "SELECT ocid, resource, date, hex(body) FROM record ORDER BY 1, 2, 3",
        "SELECT ocid, resource, hex(body), fetched_at FROM latest ORDER BY 1, 2",
        "SELECT ocid, name, world, job, level, origin FROM character ORDER BY 1",
        "SELECT ocid FROM hidden_character ORDER BY 1",
        "SELECT ocid, date FROM absent ORDER BY 1, 2",
        "SELECT account, kind, date, page, hex(body) FROM enhancement_page ORDER BY 1, 2, 3, 4",
        "SELECT account, id, date, character, before, after, destroyed, scroll FROM starforce_try ORDER BY 1, 2",
        "SELECT account, kind, id, date, character, source, grade_up FROM potential_try ORDER BY 1, 2, 3",
    ];

    private List<string> Rows(params string[] queries)
    {
        using var database = new SqliteDatabase(File);
        return [.. queries.SelectMany(sql => database.Rows(sql, row => string.Join('|', Enumerable.Range(0, row.FieldCount).Select(row.GetValue))))];
    }

    private void Sql(params string[] statements)
    {
        using var database = new SqliteDatabase(File);
        foreach (var sql in statements) database.Execute(sql);
    }

    private async Task Seed()
    {
        using var store = new SnapshotStore(File);
        for (var day = 0; day < 10; day++)
        {
            await store.SaveRecordAsync(Stub.Utf8($$"""{"character_level":{{250 + day}}}"""), CharacterResource.Basic, "a", Day.AddDays(day - 9));
            await store.SaveRecordAsync(Stub.Fixture("stat"), CharacterResource.Stat, "a", Day.AddDays(day - 9));
        }
        await store.SaveLatestAsync(Stub.Fixture("basic"), CharacterResource.Basic, "a", DateTimeOffset.UnixEpoch);
        await store.SaveCharacterAsync(new SavedCharacter("a", "시험하나", "스카니아", "비숍", 280, CharacterOrigin.Account));
        await store.SetHiddenAsync(true, "a");
        await store.MarkAbsentAsync("a", Day.AddDays(-30), Day);
        var history = new StubTransport(address => (200, address.Resource() switch
        {
            "starforce" => """{"count":1,"next_cursor":null,"starforce_history":[{"id":"1","item_upgrade_result":"성공","before_starforce_count":17,"after_starforce_count":18,"upgrade_item":"","character_name":"시험하나","date_create":"2026-12-20T10:00:00.000+09:00"}]}""",
            "cube" => """{"count":1,"next_cursor":null,"cube_history":[{"id":"2","cube_type":"큐브","target_item":"모자","character_name":"시험하나","date_create":"2026-12-20T10:00:00.000+09:00","before_potential_option":[{"value":"a","grade":"에픽"}],"after_potential_option":[{"value":"b","grade":"유니크"}]}]}""",
            var kind => $$"""{"count":0,"next_cursor":null,"{{kind}}_history":[]}""",
        }));
        await Loader(history, store).LoadEnhancementsAsync(await store.EnhancementPlanAsync(Account, Day, Day), cancellation: Cancellation);
    }

    /// <summary>뒤에 더한 열과 표가 하나도 없던 때로 되돌린다.</summary>
    private void MakeOld() => Sql(
    [
        "ALTER TABLE latest DROP COLUMN failed",
        "ALTER TABLE absent DROP COLUMN checked",
        "DROP INDEX starforce_by_day",
        "DROP INDEX potential_by_day",
        .. new[] { "item", "destroy_cut", "odds" }.Select(column => $"ALTER TABLE starforce_try DROP COLUMN {column}"),
        .. new[] { "time", "item", "additional", "grade", "stack", "grade_before", "odds", "result" }.Select(column => $"ALTER TABLE potential_try DROP COLUMN {column}"),
        "DROP TABLE summary_pending",
        "DROP TABLE daily",
        "CREATE TABLE daily (ocid TEXT NOT NULL, date TEXT NOT NULL, level INTEGER, experience_rate REAL, combat_power INTEGER, preset INTEGER, gear BLOB, PRIMARY KEY (ocid, date))",
        "PRAGMA user_version = 3",
    ]);

    private static async Task AssertComplete(SnapshotStore store)
    {
        Assert.Equal(Enumerable.Range(250, 10), (await store.HistoryAsync("a", Day.AddDays(-9))).Select(record => record.Level!.Value));
        Assert.Equal("시험캐릭터", (await store.LatestAsync(CharacterResource.Basic, "a"))?.Value.Name);
        Assert.True(Assert.Single(await store.CharactersAsync()).IsHidden);
        Assert.Equal(["모자"], (await store.GearEnhancementsAsync(Account, Day, Day)).Select(gear => gear.Item));
        Assert.Equal([new StarforceCount(17, 1, 1, 0)], (await store.EnhancementStatisticsAsync(Account, Day, Day)).Starforce);
    }

    [Fact]
    public async Task 옛_판의_파일은_열을_더하고_기록을_그대로_둔다()
    {
        await Seed();
        var before = Rows(Kept);
        MakeOld();
        Assert.Equal(before, Rows(Kept));
        using (var store = new SnapshotStore(File)) await AssertComplete(store);
        Assert.Equal(before, Rows(Kept));
    }

    [Fact]
    public async Task 이미_새_판이면_파일을_고치지_않는다()
    {
        await Seed();
        var before = await System.IO.File.ReadAllBytesAsync(File, Cancellation);
        for (var round = 0; round < 2; round++) new SnapshotStore(File).Dispose();
        Assert.Equal(before, await System.IO.File.ReadAllBytesAsync(File, Cancellation));
        await AssertComplete(Open());
    }

    [Theory]
    [InlineData(true), InlineData(false)]
    public async Task 한꺼번에_여럿이_열어도_된다(bool isOld)
    {
        if (isOld)
        {
            await Seed();
            MakeOld();
        }
        var stores = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Task.Run(() => new SnapshotStore(File), Cancellation)));
        foreach (var store in stores)
        {
            if (isOld) await AssertComplete(store);
            else Assert.Empty(await store.CharactersAsync());
            store.Dispose();
        }
    }

    /// <summary>표 대신 뷰를 두어 표를 만들던 도중이나 요약을 비우던 도중에 실패하게 한다.</summary>
    [Theory]
    [InlineData("absent"), InlineData("daily")]
    public async Task 도중에_실패하면_옛_판_그대로이고_다음에_이어서_연다(string broken)
    {
        await Seed();
        MakeOld();
        Sql($"ALTER TABLE {broken} RENAME TO aside", $"CREATE VIEW {broken} AS SELECT * FROM aside");
        var before = Rows(Kept);
        Assert.Throws<SqliteException>(() => new SnapshotStore(File));
        Assert.Equal(before, Rows(Kept));
        Assert.Equal(["3"], Rows("PRAGMA user_version"));
        // 표를 만들던 거래에서 실패했으면 앞서 더한 열과 표도 없다. 요약을 비우던 거래에서 실패했으면 그 거래의 열만 없다.
        Assert.Equal(broken == "absent" ? [] : ["failed"], Rows("SELECT name FROM pragma_table_info('latest') WHERE name = 'failed'"));
        Assert.Empty(Rows("SELECT name FROM pragma_table_info('potential_try') WHERE name = 'item'"));

        Sql($"DROP VIEW {broken}", $"ALTER TABLE aside RENAME TO {broken}");
        await AssertComplete(Open());
        Assert.Equal(before, Rows(Kept));
    }
}
