using System.Text.Json;
using MapleDock.Core.Models;
using MapleDock.Core.OpenApi;
using MapleDock.Core.Storage;

namespace MapleDock.Tests;

public class EnhancementTests : StoreTests
{
    private static readonly GameDate Day = Stub.Day("2026-12-21");
    private static readonly AccountId Mine = AccountId.Parse("mine")!, Other = AccountId.Parse("other")!;

    private static string Star(string id, int before, int after, string result = "성공", string date = "2026-12-21", string scroll = "", string character = "가") =>
        $$"""{"id":"{{id}}","item_upgrade_result":"{{result}}","before_starforce_count":{{before}},"after_starforce_count":{{after}},"upgrade_item":"{{scroll}}","character_name":"{{character}}","date_create":"{{date}}T17:28:31.000+09:00"}""";

    private static string Cube(string id, string name, string old, string current) =>
        $$"""{"id":"{{id}}","cube_type":"{{name}}","character_name":"나","date_create":"2026-12-21T01:00:00.000+09:00","before_potential_option":[{"value":"a","grade":"{{old}}"}],"after_potential_option":[{"value":"b","grade":"{{current}}"}]}""";

    private static string Page(string kind, string[] items, string? next = null) =>
        $$"""{"count":{{items.Length}},"next_cursor":{{(next is null ? "null" : $"\"{next}\"")}},"{{kind}}_history":[{{string.Join(",", items)}}]}""";

    private static StubTransport Server(Func<string, string?, string> reply) => new(address => (200, reply(address.Resource(), address.Query("cursor"))));

    private static async Task Load(StubTransport server, SnapshotStore store, int days = 1, int perDay = 100, AccountId? account = null) =>
        await Loader(server, store, perDay).LoadEnhancementsAsync(await store.EnhancementPlanAsync(account ?? Mine, Day.AddDays(1 - days), Day), cancellation: Cancellation);

    [Fact]
    public async Task 단계와_종류별로_세고_다시_부르지_않는다()
    {
        var server = Server((kind, _) => kind switch
        {
            "starforce" => Page(kind, [Star("1", 17, 18), Star("2", 17, 17, "실패"), Star("3", 18, 12, "파괴"), Star("4", 0, 17, scroll: "17성 강화권")]),
            "cube" => Page(kind, [Cube("5", "블랙 큐브", "유니크", "레전드리"), Cube("6", "블랙 큐브", "유니크", "유니크")]),
            _ => Page(kind, []),
        });
        var store = Open();
        await Load(server, store);
        var all = await store.EnhancementStatisticsAsync(Mine, Day, Day);
        Assert.Equal([new StarforceCount(18, 1, 0, 1), new StarforceCount(17, 2, 1, 0)], all.Starforce);
        Assert.Equal(1, all.ScrollTries);
        Assert.Equal([new PotentialCount("블랙 큐브", 2, 1)], all.Potential);
        Assert.Equal(["가", "나"], await store.EnhancedCharactersAsync(Mine));
        Assert.Empty((await store.EnhancementStatisticsAsync(Mine, Day, Day, "나")).Starforce);

        // 캐릭터와 날짜로 나눈다. 주문서로 올린 것은 빼고, 캐릭터를 골라도 캐릭터별 표는 계정 전체다.
        var breakdown = await store.EnhancementBreakdownAsync(Mine, Day.AddDays(-6), Day, "나");
        Assert.Equal([new CharacterEnhancement("가", 3, 1, 0), new CharacterEnhancement("나", 0, 0, 2)], breakdown.Characters);
        Assert.Equal([new DailyEnhancement(Day, 0, 2)], breakdown.Days);
        Assert.Equal([new DailyEnhancement(Day, 3, 2)], (await store.EnhancementBreakdownAsync(Mine, Day, Day)).Days);
        Assert.Empty((await store.EnhancementBreakdownAsync(Other, Day, Day)).Characters);
        Assert.Equal(0, (await store.EnhancementPlanAsync(Mine, Day, Day)).CallCount);
        Assert.Equal(3, server.Requests.Count);
    }

    /// <summary>다음 장이 같은 날에서 끝나는 경우와 앞의 날로 이어지는 경우 모두 그날의 것만 센다.</summary>
    [Theory]
    [InlineData(false), InlineData(true)]
    public async Task 다음_장까지_받고_다른_날은_세지_않는다(bool crossesDays)
    {
        var server = Server((kind, cursor) => (kind, cursor) switch
        {
            ("starforce", null) => Page(kind, [Star("1", 10, 11)], next: "c1"),
            ("starforce", _) when crossesDays => Page(kind, [Star("2", 10, 11), Star("3", 10, 11, date: "2026-12-20")], next: "c2"),
            ("starforce", _) => Page(kind, [Star("2", 10, 11)]),
            _ => Page(kind, []),
        });
        var store = Open();
        await Load(server, store);
        Assert.Equal(
            ["?count=1000&date=2026-12-21", "?count=1000&cursor=c1"],
            server.Requests.Where(request => request.Address.Resource() == "starforce").Select(request => request.Address.Query));
        Assert.Equal([2], (await store.EnhancementStatisticsAsync(Mine, Day.AddDays(-1), Day)).Starforce.Select(row => row.Tries));
    }

    [Fact]
    public async Task 큐브와_재설정의_번호가_같아도_따로_센다()
    {
        var store = Open();
        await Load(Server((kind, _) => Page(kind, kind == "starforce" ? [] : [Cube("1", kind, "에픽", "에픽")])), store);
        Assert.Equal(["cube", "potential"], (await store.EnhancementStatisticsAsync(Mine, Day, Day)).Potential.Select(row => row.Source));
    }

    /// <summary>3회 재설정은 앞의 옵션과 시각이 같은 세 줄로 온다. 실제 응답에서 오르지 않은 줄의 결과는 "실패"였다.</summary>
    [Fact]
    public async Task 결과_문구가_말하는_것을_먼저_따른다()
    {
        static string With(string item, string result) => $"{{\"item_upgrade_result\":\"{result}\",{item[1..]}";
        var store = Open();
        await Load(Server((kind, _) => kind switch
        {
            "starforce" => Page(kind, [Star("1", 17, 17, "실패(파괴 방지)"), Star("2", 17, 12, "실패(파괴)")]),
            "cube" => Page(kind, [With(Cube("3", "큐브", "에픽", "유니크"), "성공"), With(Cube("4", "큐브", "에픽", "유니크"), "실패"), With(Cube("5", "큐브", "에픽", "유니크"), "실패"), Cube("6", "", "에픽", "유니크")]),
            _ => Page(kind, []),
        }), store);
        var all = await store.EnhancementStatisticsAsync(Mine, Day, Day);
        Assert.Equal([new StarforceCount(17, 2, 0, 1)], all.Starforce);
        Assert.Equal([new PotentialCount("큐브", 3, 1), new PotentialCount("알 수 없음", 1, 1)], all.Potential);
    }

    [Fact]
    public async Task 세는_규칙이_바뀌면_저장된_원본에서_다시_센다()
    {
        var store = Open();
        await Load(Server((kind, _) => Page(kind, kind switch { "starforce" => [Star("1", 17, 18)], "cube" => [Cube("2", "큐브", "에픽", "에픽")], _ => [] })), store);
        using (var old = new SqliteDatabase(File))
        {
            old.Execute("UPDATE starforce_try SET destroyed = 1");
            old.Execute("UPDATE potential_try SET grade_up = 1, source = '옛 이름'");
            old.Execute("PRAGMA user_version = 0");
        }
        var all = await Open().EnhancementStatisticsAsync(Mine, Day, Day);
        Assert.Equal([new StarforceCount(17, 1, 1, 0)], all.Starforce);
        Assert.Equal([new PotentialCount("큐브", 1, 0)], all.Potential);
    }

    /// <summary>장비별 표의 자료. 응답처럼 나중에 쓴 것부터 적는다. 웹의 enhancement.test.mjs 와 같다.</summary>
    private static string Gear(
        string id, string item, int? stack, string time, string name = "큐브", string grade = "에픽", string character = "나",
        string side = "", string type = "", string date = "2026-12-21") =>
        $$"""{"id":"{{id}}","cube_type":"{{name}}","potential_type":"{{type}}","target_item":"{{item}}","item_upgrade_result":"실패","upgrade_guarantee_count":{{stack?.ToString() ?? "null"}},"character_name":"{{character}}","date_create":"{{date}}T{{time}}+09:00","before_{{side}}potential_option":[{"value":"a","grade":"{{grade}}"}],"after_{{side}}potential_option":[{"value":"b","grade":"노멀"},{"value":"c","grade":"{{grade}}"}]}""";

    private static StubTransport GearServer() => new(address => (200, (address.Resource(), address.Query("date")) switch
    {
        ("cube", "2026-12-21") => Page("cube",
        [
            Gear("1", "반지", 0, "10:00:00.000", "이벤트 큐브", "유니크"),
            // 3회 재설정. 세 줄의 시각이 같고 먼저 적힌 줄이 나중이다.
            Gear("4", "모자", 6, "09:00:00.991", grade: "유니크", side: "additional_"),
            Gear("3", "모자", 5, "09:00:00.991", side: "additional_"),
            Gear("2", "모자", 4, "09:00:00.991", side: "additional_"),
            Gear("5", "모자", 3, "09:00:00.99", side: "additional_"),
            Gear("6", "모자", 0, "08:00:00.000", "이벤트 큐브", "레전드리"),
            Gear("7", "반지", 9, "07:00:00.000"),
            Gear("8", "", 1, "06:00:00.000"),
            Gear("9", "모자", null, "05:00:00.000", character: "가"),
        ]),
        ("potential", "2026-12-21") => Page("potential", [Gear("1", "모자", 7, "11:00:00.000", "", side: "additional_", type: "에디셔널 잠재능력"), Gear("2", "망토", 1, "04:00:00.000", "", "노멀", type: "잠재능력")]),
        ("cube", "2026-12-20") => Page("cube", [Gear("10", "망토", 2, "23:00:00.000", date: "2026-12-20"), Gear("11", "신발", 8, "22:00:00.000", date: "2026-12-20")]),
        var (kind, _) => Page(kind, []),
    }));

    [Fact]
    public async Task 장비마다_마지막_이력의_스택과_횟수를_낸다()
    {
        var store = Open();
        await Load(GearServer(), store, days: 2);
        GearEnhancement[] today =
        [
            new("모자", "나", true, "에픽", 7, 5, Day),
            // 스택이 없는 큐브를 마지막에 썼으면 앞의 스택을 이어 적지 않는다.
            new("반지", "나", false, "유니크", null, 2, Day),
            new("모자", "나", false, "레전드리", null, 1, Day),
            new("모자", "가", false, "에픽", null, 1, Day),
            new("망토", "나", false, "", 1, 1, Day),
        ];
        Assert.Equal(today, await store.GearEnhancementsAsync(Mine, Day, Day));
        Assert.Equal([today[3]], await store.GearEnhancementsAsync(Mine, Day, Day, "가"));
        Assert.Equal(
            [.. today[..4], today[4] with { Tries = 2 }, new("신발", "나", false, "에픽", 8, 1, Day.AddDays(-1))],
            await store.GearEnhancementsAsync(Mine, Day.AddDays(-1), Day));
        Assert.Empty(await store.GearEnhancementsAsync(Other, Day, Day));
    }

    /// <summary>세 줄이 다음 장으로 갈려도, 원본에서 다시 뽑아도 차례가 같다.</summary>
    [Fact]
    public async Task 시각이_같은_세_줄은_응답에_먼저_적힌_것이_마지막이다()
    {
        var store = Open();
        await Load(Server((kind, cursor) => (kind, cursor) switch
        {
            ("cube", null) => Page(kind, [Gear("1", "모자", 0, "09:00:00.000", grade: "유니크"), Gear("6", "반지", 6, "09:00:00.000")], "c1"),
            ("cube", _) => Page(kind, [Gear("3", "모자", 41, "09:00:00.000"), Gear("2", "모자", 40, "09:00:00.000"), Gear("5", "반지", 5, "09:00:00.000"), Gear("4", "반지", 4, "09:00:00.000")]),
            _ => Page(kind, []),
        }), store);
        GearEnhancement[] expected = [new("모자", "나", false, "유니크", null, 3, Day), new("반지", "나", false, "에픽", 6, 3, Day)];
        Assert.Equal(expected, await store.GearEnhancementsAsync(Mine, Day, Day));
        ForgetGear();
        Assert.Equal(expected, await Open().GearEnhancementsAsync(Mine, Day, Day));
    }

    /// <summary>장비를 적지 않던 때의 표로 되돌린다. 1.0.2 의 요약 번호는 4 다.</summary>
    private void ForgetGear()
    {
        using var old = new SqliteDatabase(File);
        old.Execute("PRAGMA user_version = 4");
        foreach (var column in new[] { "time", "item", "additional", "grade", "stack" }) old.Execute($"ALTER TABLE potential_try DROP COLUMN {column}");
    }

    [Fact]
    public async Task 장비를_적지_않던_때의_이력도_원본에서_다시_뽑는다()
    {
        var store = Open();
        await Load(GearServer(), store, days: 2);
        var expected = await store.GearEnhancementsAsync(Mine, Day.AddDays(-1), Day);
        ForgetGear();
        Assert.Equal(expected, await Open().GearEnhancementsAsync(Mine, Day.AddDays(-1), Day));
    }

    [Fact]
    public async Task 옛_버전에서_이력만_받고_와도_그날부터_원본에서_다시_뽑는다()
    {
        // 1.0.2 는 이력만 받을 때 요약의 번호를 되돌리지 않고, 모르는 칸을 비워 적는다.
        void Forget() => Sql($"UPDATE potential_try SET time = NULL, item = NULL, additional = NULL, grade = NULL, stack = NULL WHERE date = '{Day}'");
        var store = Open();
        await Load(GearServer(), store, days: 2);
        var expected = await store.GearEnhancementsAsync(Mine, Day.AddDays(-1), Day);
        Forget();
        Assert.Equal(expected, await Open().GearEnhancementsAsync(Mine, Day.AddDays(-1), Day));

        // 앞의 날은 다시 뽑지 않는다. 원본이 풀리지 않으면 장비를 모르는 채로 두고, 다음에 켤 때는 뽑지 않는다.
        Forget();
        Sql($"UPDATE potential_try SET source = '그대로' WHERE date < '{Day}'", $"UPDATE enhancement_page SET body = x'00' WHERE date = '{Day}'");
        store = Open();
        await store.RebuildSummariesAsync();
        Assert.Equal(["그대로"], (await store.EnhancementStatisticsAsync(Mine, Day.AddDays(-1), Day.AddDays(-1))).Potential.Select(count => count.Source));
        Assert.Equal(["망토", "신발"], (await store.GearEnhancementsAsync(Mine, Day.AddDays(-1), Day)).Select(gear => gear.Item));
        Open();
        using var database = new SqliteDatabase(File);
        Assert.False(database.FirstRow("SELECT 1 FROM summary_pending", _ => true));
    }

    private void Sql(params string[] statements)
    {
        using var database = new SqliteDatabase(File);
        foreach (var sql in statements) database.Execute(sql);
    }

    /// <summary>소울 잠재능력. 명세만 보고 지어냈다. 웹의 enhancement.test.mjs 와 같다.</summary>
    private static string Soul(string id, string? result, string before, string after, int stack, string time, string item = "시험 무기", string character = "나", string date = "2026-12-21") =>
        $$"""{"id":"{{id}}","character_name":"{{character}}","date_create":"{{date}}T{{time}}+09:00","item_upgrade_result":{{(result is null ? "null" : $"\"{result}\"")}},"miracle_time_flag":"미적용","soul_potential_amplified_grade":1,"target_item":"{{item}}","soul_potential_grade":"{{after}}","upgrade_guarantee":false,"upgrade_guarantee_count":{{stack}},"before_soul_potential_option":[{"value":"a","grade":"{{before}}"}],"after_soul_potential_option":[{"value":"b","grade":"{{after}}"}]}""";

    /// <summary>12월 21일 하루만 이력이 있다.</summary>
    private static StubTransport SoulServer() => new(address => (200, address.Resource() switch
    {
        var kind when address.Query("date") != "2026-12-21" => Page(kind.Replace('-', '_'), []),
        "soul-potential" => Page("soul_potential",
        [
            Soul("1", "성공", "에픽", "유니크", 0, "12:00:00.000"),
            Soul("2", "실패", "에픽", "에픽", 4, "11:00:00.000"),
            // 앞의 두 가지 말고는 등급이 올랐어도 세지 않고 온 글을 남긴다.
            Soul("3", "모르는 결과", "레어", "에픽", 3, "10:00:00.000"),
            Soul("4", "모르는 결과", "레어", "레어", 2, "09:00:00.000", character: "가"),
            Soul("5", "성공", "레어", "레어", 1, "08:00:00.000"),
            Soul("6", null, "레어", "레어", 1, "07:00:00.000"),
        ]),
        "cube" => Page("cube", [Gear("1", "시험 무기", 2, "13:00:00.000")]),
        var kind => Page(kind, []),
    }));

    [Fact]
    public async Task 소울_잠재능력은_고른_때만_맨_뒤에_받는다()
    {
        var store = Open();
        var server = SoulServer();
        await Load(server, store, days: 2);
        Assert.Equal(6, server.Requests.Count);
        Assert.Equal(0, (await store.EnhancementPlanAsync(Mine, Day.AddDays(-1), Day)).CallCount);

        // 이미 받은 날에 켜면 소울 잠재능력만, 새 날이 있으면 그날의 나머지를 먼저 받는다.
        var plan = await store.EnhancementPlanAsync(Mine, Day.AddDays(-2), Day, includesSoul: true);
        Assert.Equal(
            [
                (EnhancementKind.Starforce, Day.AddDays(-2)), (EnhancementKind.Cube, Day.AddDays(-2)), (EnhancementKind.Potential, Day.AddDays(-2)),
                (EnhancementKind.SoulPotential, Day), (EnhancementKind.SoulPotential, Day.AddDays(-1)), (EnhancementKind.SoulPotential, Day.AddDays(-2)),
            ],
            plan.Items);
        var before = server.Requests.Count;
        await Loader(server, store).LoadEnhancementsAsync(await store.EnhancementPlanAsync(Mine, Day, Day, includesSoul: true), cancellation: Cancellation);
        Assert.Equal("/maplestory/v1/history/soul-potential?count=1000&date=2026-12-21", Assert.Single(server.Requests.Skip(before)).Address.PathAndQuery);
        Assert.Equal(0, (await store.EnhancementPlanAsync(Mine, Day, Day, includesSoul: true)).CallCount);
    }

    /// <summary>웹의 enhancement.test.mjs 와 같다.</summary>
    [Fact]
    public async Task 받지_않은_날을_받은_날과_가른다()
    {
        var store = Open();
        var (none, some, idle, busy) = (Day.AddDays(-3), Day.AddDays(-2), Day.AddDays(-1), Day);
        await Load(new StubTransport(address => (200, Page(address.Resource().Replace('-', '_'), []))), store, days: 2);
        Sql($"INSERT INTO enhancement_page VALUES ('{Mine.Ouid}', 'starforce', '{some}', 0, x'00')");

        var plan = await store.EnhancementPlanAsync(Mine, none, busy);
        Assert.Equal((2, 2, "4일 중 2일 받음"), (plan.ReceivedDays, plan.UnreceivedDays, plan.PeriodText));
        Assert.Equal([false, false, true, true], new[] { none, some, idle, busy }.Select(plan.IsReceived));
        Assert.Equal(["받지 않음", "일부만 받음", null, null], new[] { none, some, idle, busy }.Select(plan.MissingText));
        Assert.Equal("2일 중", (await store.EnhancementPlanAsync(Mine, idle, busy)).PeriodText);

        // 소울 잠재능력을 나중에 고르면 받아 둔 날이 받지 않은 날로 돌아가지 않고, 그것만 받지 않았다고 적는다.
        plan = await store.EnhancementPlanAsync(Mine, none, busy, includesSoul: true);
        Assert.Equal(["받지 않음", "일부만 받음", "소울 잠재능력은 받지 않음", "소울 잠재능력은 받지 않음"], new[] { none, some, idle, busy }.Select(plan.MissingText));
        Assert.Equal((2, "4일 중 2일 받음 · 소울 잠재능력은 0일 받음"), (plan.ReceivedDays, plan.PeriodText));
        Assert.Equal("2일 중 · 소울 잠재능력은 0일 받음", (await store.EnhancementPlanAsync(Mine, idle, busy, includesSoul: true)).PeriodText);
        Sql($"INSERT INTO enhancement_page VALUES ('{Mine.Ouid}', 'soul-potential', '{busy}', 0, x'00')");
        Assert.Equal("4일 중 2일 받음 · 소울 잠재능력은 1일 받음", (await store.EnhancementPlanAsync(Mine, none, busy, includesSoul: true)).PeriodText);
        Sql($"INSERT INTO enhancement_page VALUES ('{Mine.Ouid}', 'soul-potential', '{idle}', 0, x'00')");
        Assert.Equal("4일 중 2일 받음", (await store.EnhancementPlanAsync(Mine, none, busy, includesSoul: true)).PeriodText);
        Assert.Equal("2일 중", (await store.EnhancementPlanAsync(Mine, idle, busy, includesSoul: true)).PeriodText);
    }

    [Fact]
    public async Task 소울_잠재능력에서_모르는_결과는_세지_않고_온_글을_적는다()
    {
        var store = Open();
        await Loader(SoulServer(), store).LoadEnhancementsAsync(await store.EnhancementPlanAsync(Mine, Day, Day, includesSoul: true), cancellation: Cancellation);
        await Check(store);
        // 저장된 원본에서 다시 뽑아도 같다.
        Sql("PRAGMA user_version = 0", "DELETE FROM potential_try");
        await Check(Open());

        static async Task Check(SnapshotStore store)
        {
            var all = await store.EnhancementStatisticsAsync(Mine, Day, Day);
            Assert.Equal([new PotentialCount("소울 잠재능력 재설정", 6, 1), new PotentialCount("큐브", 1, 0)], all.Potential);
            Assert.Equal([new ResultCount("모르는 결과", 2), new ResultCount("빈 글", 1), new ResultCount("성공", 1)], all.UnknownResults);
            Assert.EndsWith(" 받은 글: 모르는 결과 2회, 빈 글 1회, 성공 1회", all.UnknownText);
            Assert.Equal([new ResultCount("모르는 결과", 1)], (await store.EnhancementStatisticsAsync(Mine, Day, Day, "가")).UnknownResults);
            Assert.Null((await store.EnhancementStatisticsAsync(Mine, Day.AddDays(-1), Day.AddDays(-1))).UnknownText);

            // 같은 무기의 잠재능력과 따로 묶는다.
            var gear = await store.GearEnhancementsAsync(Mine, Day, Day);
            Assert.Equal(
                [new("시험 무기", "나", false, "에픽", 2, 1, Day), new("시험 무기", "나", false, "유니크", null, 5, Day, true), new("시험 무기", "가", false, "레어", 2, 1, Day, true)],
                gear);
            Assert.Equal(["나 · 잠재", "나 · 소울", "가 · 소울"], gear.Select(item => item.Owner));
        }
    }

    /// <summary>결과를 적지 않던 때의 표. 받아 둔 이력은 다시 받지도, 다시 뽑지도 않는다.</summary>
    [Fact]
    public async Task 결과를_적지_않던_때의_이력을_그대로_쓴다()
    {
        var store = Open();
        await Load(GearServer(), store, days: 2);
        var expected = await store.GearEnhancementsAsync(Mine, Day.AddDays(-1), Day);
        Sql("ALTER TABLE potential_try DROP COLUMN result", "UPDATE potential_try SET source = '그대로'");
        store = Open();
        Assert.Equal(0, (await store.EnhancementPlanAsync(Mine, Day.AddDays(-1), Day)).CallCount);
        Assert.Equal(expected, await store.GearEnhancementsAsync(Mine, Day.AddDays(-1), Day));
        var all = await store.EnhancementStatisticsAsync(Mine, Day.AddDays(-1), Day);
        Assert.Equal(["그대로"], all.Potential.Select(count => count.Source));
        Assert.Null(all.UnknownText);
    }

    [Fact]
    public async Task 날짜가_맞지_않으면_0건으로_저장하지_않는다()
    {
        var store = Open();
        var server = Server((kind, _) => Page(kind, kind == "starforce" ? [Star("1", 1, 2, date: "2026-12-20")] : []));
        await Assert.ThrowsAnyAsync<JsonException>(() => Load(server, store));
        Assert.Equal(3, (await store.EnhancementPlanAsync(Mine, Day, Day)).CallCount);
    }

    [Fact]
    public async Task 한도에_걸리면_남은_것부터_이어진다()
    {
        var store = Open();
        await Assert.ThrowsAsync<OpenApiException>(() => Load(Server((kind, _) => Page(kind, [])), store, days: 2, perDay: 4));
        Assert.Equal(2, (await store.EnhancementPlanAsync(Mine, Day.AddDays(-1), Day)).CallCount);
    }

    [Fact]
    public async Task 계정마다_따로_받고_따로_센다()
    {
        var store = Open();
        // 이력 번호가 계정끼리 겹쳐도 덮어쓰지 않아야 한다.
        await Load(Server((kind, _) => Page(kind, kind == "starforce" ? [Star("1", 10, 11)] : [Cube("1", kind, "에픽", "유니크")])), store);
        Assert.Equal(3, (await store.EnhancementPlanAsync(Other, Day, Day)).CallCount);
        Assert.Empty(await store.EnhancedCharactersAsync(Other));

        await Load(Server((kind, _) => Page(kind, kind == "starforce" ? [Star("1", 20, 21, character: "다")] : [])), store, account: Other);
        var mine = await store.EnhancementStatisticsAsync(Mine, Day, Day);
        var other = await store.EnhancementStatisticsAsync(Other, Day, Day);
        Assert.Equal([10], mine.Starforce.Select(row => row.Star));
        Assert.Equal(["cube", "potential"], mine.Potential.Select(row => row.Source));
        Assert.Equal([20], other.Starforce.Select(row => row.Star));
        Assert.Empty(other.Potential);
        Assert.Equal(["가", "나"], await store.EnhancedCharactersAsync(Mine));
        Assert.Equal(["다"], await store.EnhancedCharactersAsync(Other));
    }

    [Fact]
    public async Task 계정을_묻고_빈_값은_받지_않는다()
    {
        var server = new StubTransport(200, """{"ouid":"mine"}""");
        var account = await Loader(server, Open()).LoadAccountAsync(Cancellation);
        Assert.Equal(Mine, account);
        Assert.DoesNotContain("mine", $"{account} {JsonSerializer.Serialize(account)} {new { account }}");
        Assert.Equal("/maplestory/v1/ouid", Assert.Single(server.Requests).Address.PathAndQuery);
        await Assert.ThrowsAnyAsync<JsonException>(() => Loader(new StubTransport(200, """{"ouid":""}"""), Open()).LoadAccountAsync(Cancellation));
    }

    [Theory]
    [InlineData("{}"), InlineData("""{"count":null}"""), InlineData("""{"message":"점검"}""")]
    public async Task 건수가_없는_응답은_0건으로_저장하지_않는다(string body)
    {
        var store = Open();
        await Assert.ThrowsAnyAsync<JsonException>(() => Load(Server((_, _) => body), store));
        Assert.Equal(3, (await store.EnhancementPlanAsync(Mine, Day, Day)).CallCount);
    }

    /// <summary>앞에서 본 cursor 로 돌아가거나 끝없이 이어지면 그날은 저장하지 않고 멈춘다.</summary>
    [Theory]
    [InlineData(1, 2), InlineData(3, 4), InlineData(1000, 50)]
    public async Task cursor_가_끝나지_않으면_멈춘다(int period, int calls)
    {
        var server = Server((kind, cursor) =>
        {
            var step = int.Parse(cursor?[1..] ?? "0");
            return Page(kind, [Star($"{step}", 10, 11)], next: $"c{step % period + 1}");
        });
        var store = Open();
        var error = await Assert.ThrowsAsync<OpenApiException>(() => Load(server, store, perDay: 500));
        Assert.Equal(OpenApiFailure.MalformedResponse, error.Failure);
        Assert.Equal(calls, server.Requests.Count);
        Assert.Equal(3, (await store.EnhancementPlanAsync(Mine, Day, Day)).CallCount);
    }

    [Fact]
    public async Task 장수가_많아도_끝나면_모두_받는다()
    {
        var server = Server((kind, cursor) =>
        {
            var step = int.Parse(cursor?[1..] ?? "0");
            return Page(kind, kind == "starforce" ? [Star($"{step}", 10, 11)] : [], next: kind == "starforce" && step < 48 ? $"c{step + 1}" : null);
        });
        var store = Open();
        await Load(server, store, perDay: 500);
        Assert.Equal([49], (await store.EnhancementStatisticsAsync(Mine, Day, Day)).Starforce.Select(row => row.Tries));
    }
}
