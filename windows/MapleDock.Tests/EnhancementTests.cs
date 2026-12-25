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
