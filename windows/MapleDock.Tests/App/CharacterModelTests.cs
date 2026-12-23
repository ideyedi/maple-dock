using Avalonia.Headless.XUnit;
using MapleDock.App.Characters;
using MapleDock.App.Growth;
using MapleDock.App.Hexa;
using MapleDock.App.Overview;
using MapleDock.App.Shared;
using MapleDock.App.Skills;
using MapleDock.Core.Models;
using MapleDock.Core.Storage;

namespace MapleDock.Tests.App;

public class CharacterModelTests : StoreTests
{
    private static readonly string[] CoreSlots = ["무기", "보조무기", "엠블렘", "모자", "상의", "하의", "신발", "장갑", "망토", "어깨장식"];

    /// <summary>점검에 걸릴 것이 없는 장비 한 벌.</summary>
    private static readonly string FullGear = Gear("");

    private static string Gear(string hat) => $$"""{"item_equipment":[{{string.Join(",", CoreSlots.Select(slot =>
        $$"""{"item_equipment_slot":"{{slot}}","item_equipment_part":"{{slot}}","item_name":"{{slot}}","potential_option_grade":"레어"{{(slot == "모자" ? hat : "")}}}"""))}}]}""";

    /// <summary>정해 준 것만 다르게 답하고, 나머지는 시험 자료나 빈 값으로 답하는 서버.</summary>
    private static StubTransport Replying(Func<string, (int, string)?>? reply = null) => new(address =>
    {
        var name = address.Resource() == "skill" ? $"skill-{address.Query("character_skill_grade")}" : address.Resource();
        return reply?.Invoke(name) ?? (200, name switch
        {
            "basic" or "stat" => Stub.FixtureText(name),
            "item-equipment" => FullGear,
            "symbol-equipment" => """{"symbol":[{"symbol_name":"아케인심볼 : 가","symbol_force":10}]}""",
            _ when name.StartsWith("skill-", StringComparison.Ordinal) => $$"""{"character_skill":[{"skill_name":"{{name}}","skill_level":1}]}""",
            _ => "{}",
        });
    });

    private static IEnumerable<string> Calls(StubTransport server) => server.Requests.Select(request => request.Address.Resource());

    private static async Task<CharacterModel> Model(StubTransport server, SnapshotStore store)
    {
        var app = new TestApp(store, new MemoryKeyStore("dummy"), server);
        await app.Access.LoadAsync();
        return new CharacterModel("a", app.Access, store);
    }

    /// <summary>한 종류의 답을 붙잡아 두고, 그것을 받는 동안을 본다.</summary>
    private sealed class Held(string resource) : IDisposable
    {
        private readonly ManualResetEventSlim answer = new();
        private readonly ManualResetEventSlim asked = new();

        public bool IsAsked => asked.IsSet;
        public void Release() => answer.Set();

        public (int, string)? Reply(string name)
        {
            if (name != resource) return null;
            asked.Set();
            Assert.True(answer.Wait(TimeSpan.FromSeconds(5), Cancellation));
            return null;
        }

        public void Dispose()
        {
            answer.Dispose();
            asked.Dispose();
        }
    }

    [AvaloniaFact]
    public async Task 받는_중에_연_탭은_기다렸다가_이어서_받는다()
    {
        using var held = new Held("basic");
        var server = Replying(held.Reply);
        var model = await Model(server, Open());
        var opening = model.OpenAsync();
        await Until(() => held.IsAsked);
        var selecting = model.SelectPageCommand.ExecuteAsync(CharacterPage.Symbols);
        await Task.Delay(50, Cancellation);
        Assert.Equal("심볼을 불러오는 중", Assert.IsType<Guide>(model.PageContent).Title);
        Assert.Equal(["basic"], Calls(server));

        held.Release();
        await Task.WhenAll(opening, selecting);
        Assert.Equal(["basic", "stat", "item-equipment", "symbol-equipment"], Calls(server));
        Assert.IsType<SymbolsModel>(model.PageContent);
        Assert.False(model.IsRefreshing);
        Assert.Null(model.Notice);
    }

    [AvaloniaFact]
    public async Task 기다리는_사이_떠난_탭은_받지_않고_돌아온_탭은_한_번만_받는다()
    {
        using var held = new Held("basic");
        // 실패한 것은 비어 있는 채로 남아, 두 번 기다리면 두 번 부르게 된다.
        var server = Replying(name => name == "hexamatrix" ? (400, Stub.Error("OPENAPI00009")) : held.Reply(name));
        var model = await Model(server, Open());
        var opening = model.OpenAsync();
        await Until(() => held.IsAsked);
        CharacterPage[] visited = [CharacterPage.Symbols, CharacterPage.Hexa, CharacterPage.Scheduler, CharacterPage.Hexa];
        var selecting = visited.Select(page => model.SelectPageCommand.ExecuteAsync(page)).ToList();
        await Task.Delay(50, Cancellation);
        held.Release();
        await Task.WhenAll([opening, .. selecting]);
        Assert.Equal(["basic", "stat", "item-equipment", "hexamatrix", "hexamatrix-stat"], Calls(server));
    }

    [AvaloniaFact]
    public async Task 기다리는_사이_화면이_닫히면_받지_않는다()
    {
        using var held = new Held("basic");
        var server = Replying(held.Reply);
        var model = await Model(server, Open());
        var opening = model.OpenAsync();
        await Until(() => held.IsAsked);
        var selecting = model.SelectPageCommand.ExecuteAsync(CharacterPage.Symbols);
        await Task.Delay(50, Cancellation);
        model.Dispose();
        held.Release();
        await Task.WhenAll(opening, selecting);
        Assert.Equal(["basic"], Calls(server));
        Assert.Null(model.Notice);
    }

    [AvaloniaFact]
    public async Task 앞의_받기가_이미_채운_탭은_다시_부르지_않는다()
    {
        using var held = new Held("item-equipment");
        var server = Replying(held.Reply);
        var model = await Model(server, Open());
        var opening = model.OpenAsync();
        await Until(() => held.IsAsked);
        var selecting = model.SelectPageCommand.ExecuteAsync(CharacterPage.Equipment);
        await Task.Delay(50, Cancellation);
        held.Release();
        await Task.WhenAll(opening, selecting);
        Assert.Equal(["basic", "stat", "item-equipment"], Calls(server));
        Assert.Null(model.Notice);
    }

    [AvaloniaFact]
    public async Task 여는_사이_다른_탭으로_옮겨_가도_기본_정보를_받는다()
    {
        using var held = new Held("symbol-equipment");
        var server = Replying(held.Reply);
        var model = await Model(server, Open());
        var selecting = model.SelectPageCommand.ExecuteAsync(CharacterPage.Symbols);
        await Until(() => held.IsAsked);
        var opening = model.OpenAsync();
        await Task.Delay(50, Cancellation);
        held.Release();
        await Task.WhenAll(opening, selecting);
        Assert.NotNull(model.Basic);
        Assert.Equal(["symbol-equipment", "basic", "stat", "item-equipment"], Calls(server));
    }

    [AvaloniaFact]
    public async Task 기본_정보를_받는_중에_연_성장_탭도_이어서_열린다()
    {
        using var held = new Held("basic");
        var model = await Model(Replying(held.Reply), Open());
        var opening = model.OpenAsync();
        await Until(() => held.IsAsked);
        await model.SelectPageCommand.ExecuteAsync(CharacterPage.Growth);
        Assert.Equal("정보를 불러오는 중", Assert.IsType<Guide>(model.PageContent).Title);
        held.Release();
        await opening;
        await Until(() => model.PageContent is GrowthModel { IsLoading: false });
    }

    [AvaloniaFact]
    public async Task 장비만_없는_캐릭터를_다시_열면_장비만_받는다()
    {
        var store = Open();
        await store.SaveLatestAsync(Stub.Fixture("basic"), CharacterResource.Basic, "a", DateTimeOffset.UtcNow);
        await store.SaveLatestAsync(Stub.Fixture("stat"), CharacterResource.Stat, "a", DateTimeOffset.UtcNow);
        var server = Replying();
        var model = await Model(server, store);
        await model.OpenAsync();
        Assert.Equal(["item-equipment"], Calls(server));
        Assert.NotNull(model.Equipment);
    }

    [AvaloniaFact]
    public async Task 일부만_받았으면_없다고_말하지_않는다()
    {
        using var held = new Held("pet-equipment");
        var server = Replying(name => (held.Reply(name), name) switch
        {
            (_, "pet-equipment" or "hexamatrix-stat") => (400, Stub.Error("OPENAPI00009")),
            var (reply, _) => reply,
        });
        var model = await Model(server, Open());
        await model.OpenAsync();
        var selecting = model.SelectPageCommand.ExecuteAsync(CharacterPage.Expiration);
        await Until(() => held.IsAsked);
        Assert.Equal("만료일 정보를 불러오는 중", Assert.IsType<Guide>(model.PageContent).Title);
        held.Release();
        await selecting;
        Assert.Equal("아직 불러온 만료일 정보가 없습니다", Assert.IsType<Guide>(model.PageContent).Title);
        await model.SelectPageCommand.ExecuteAsync(CharacterPage.Hexa);
        Assert.Equal("아직 불러온 HEXA 정보가 없습니다", Assert.IsType<Guide>(model.PageContent).Title);
    }

    [AvaloniaTheory]
    // 그 차수만의 오류면 나머지를 마저 받고, 한도 초과면 멈추지만 받은 것은 보인다.
    [InlineData(400, "OPENAPI00009", 11, 12), InlineData(429, "", 2, 3)]
    public async Task 스킬_일부를_받지_못해도_받은_차수는_보인다(int status, string code, int groups, int calls)
    {
        var server = Replying(name => name switch
        {
            "skill-hyperactive" => (status, Stub.Error(code)),
            "link-skill" => (200, """{"character_link_skill":[{"skill_name":"링크","skill_level":1}]}"""),
            _ => null,
        });
        var model = await Model(server, Open());
        await model.SelectPageCommand.ExecuteAsync(CharacterPage.Skills);
        Assert.Equal(groups, model.Skills?.Count);
        Assert.IsType<SkillsModel>(model.PageContent);
        Assert.NotNull(model.Notice);
        Assert.Equal(calls, server.Requests.Count);
    }

    [AvaloniaFact]
    public async Task 풀리지_않는_차수가_있어도_나머지_스킬은_보인다()
    {
        var model = await Model(Replying(name => name == "skill-6" ? (200, """{"character_skill":"-"}""") : null), Open());
        await model.SelectPageCommand.ExecuteAsync(CharacterPage.Skills);
        Assert.Equal(10, model.Skills?.Count);
        Assert.NotNull(model.Notice);
    }

    [AvaloniaFact]
    public async Task 장비를_받으면_만료_배지와_점검을_다시_만든다()
    {
        var store = Open();
        var gear = Gear(",\"date_expire\":\"expired\"");
        var model = await Model(Replying(name => name == "item-equipment" ? (200, gear) : null), store);
        await model.OpenAsync();
        Assert.Equal("1", Badge());
        Assert.Contains("만료된 아이템 1개", Diagnostics(model));

        // 개요에서 새로고침해 바뀐 장비가 와도 따라간다.
        var old = DateTimeOffset.UtcNow.AddMinutes(-16);
        await store.SaveLatestAsync(Stub.Utf8(FullGear), CharacterResource.ItemEquipment, "a", old);
        await model.ReloadAsync();
        Assert.Equal("", Badge());
        await model.RefreshCommand.ExecuteAsync(null);
        Assert.Equal("1", Badge());

        string Badge() => model.PageTabs.Single(tab => tab.Page == CharacterPage.Expiration).Badge;
    }

    private static IEnumerable<string> Diagnostics(CharacterModel model) =>
        Assert.IsType<OverviewModel>(model.Overview).Diagnostics.Select(row => row.Title);

    private static async Task Until(Func<bool> condition)
    {
        for (var i = 0; i < 300 && !condition(); i++) await Task.Delay(10, Cancellation);
        Assert.True(condition());
    }
}
