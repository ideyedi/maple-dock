using System.Globalization;
using MapleDock.Core.Models;
using MapleDock.Core.OpenApi;
using MapleDock.Core.Storage;
using MapleDock.Core.Sync;

namespace MapleDock.Tests;

public class DailyRefreshTests : StoreTests
{
    // 새로 받은 값은 지금 시각으로 저장되므로 실제 오늘을 쓴다.
    private static readonly GameDate Today = GameDate.Containing(DateTimeOffset.UtcNow);

    /// <summary>어느 종류로 풀어도 되는 응답.</summary>
    private static string Body(int level) => $$"""
        {"character_name":"가","world_name":"나","character_class":"다","character_level":{{level}},"character_exp":1,"character_exp_rate":"1.0","final_stat":[],"item_equipment":[],"character_skill":[]}
        """;

    // 자정 바로 앞뒤에서도 날짜만으로 갈리는지 보도록 그날의 끝에 가까운 시각을 쓴다. 캐릭터는 목록에 올려 두고, 열어 본 것이면 오늘 받은 스탯을 둔다.
    private static async Task Save<T>(SnapshotStore store, CharacterResource<T> resource, string ocid, int daysAgo, bool isOpened = true)
    {
        await store.SaveCharacterAsync(new SavedCharacter(ocid, ocid, "-", "-", 1, CharacterOrigin.Account));
        if (isOpened && await store.LatestAsync(CharacterResource.Stat, ocid) is null) await store.SaveLatestAsync(Stub.Utf8(Body(200)), CharacterResource.Stat, ocid, Today.Start);
        await store.SaveLatestAsync(
            Stub.Utf8(Body(200)), resource, ocid, daysAgo == 0 ? Today.Start : Today.AddDays(1 - daysAgo).Start.AddSeconds(-1));
    }

    private static StubTransport Server(Func<string, (int, string)>? reply = null) =>
        new(address => reply?.Invoke(address.Query("ocid")!) ?? (200, Body(300)));

    private static IEnumerable<string> Calls(StubTransport server) => server.Requests.Select(request =>
        $"{request.Address.Query("ocid")} {request.Address.Resource()} {request.Address.Query("character_skill_grade")}".TrimEnd());

    private static async Task<IReadOnlyList<string>> Run(StubTransport server, SnapshotStore store, int perDay = 1000)
    {
        var refreshed = new Recorder<string>();
        await Loader(server, store, perDay).RefreshOutdatedAsync(refreshed, Today, Cancellation);
        return [.. refreshed.Values];
    }

    [Fact]
    public async Task 저장된_종류만_오래된_것부터_하루_한_번_받는다()
    {
        var store = Open();
        await Save(store, CharacterResource.Basic, "a", 1);
        await Save(store, CharacterResource.Stat, "a", 3);
        await Save(store, CharacterResource.ItemEquipment, "a", 0);
        await Save(store, CharacterResource.Skills(6), "b", 2);
        await Save(store, CharacterResource.LinkSkills, "b", 40);
        await Save(store, CharacterResource.ItemEquipment, "c", 41);
        await Save(store, CharacterResource.Skills(5), "c", 42);
        await Save(store, CharacterResource.Skills(4), "c", 43);

        var server = Server();
        Assert.Equal(["c", "c", "c", "b", "a", "b", "a"], await Run(server, store));
        Assert.Equal(["c skill 4", "c skill 5", "c item-equipment", "b link-skill", "a stat", "b skill 6", "a basic"], Calls(server));
        Assert.Equal(300, (await store.LatestAsync(CharacterResource.Basic, "a"))?.Value.Level);
        Assert.Empty(await Run(server, store));
        Assert.Equal(7, server.Requests.Count);
    }

    [Fact]
    public async Task 목록에_보이지_않는_캐릭터는_한_달이_다_돼_갈_때만_받는다()
    {
        var store = Open();
        await Save(store, CharacterResource.Basic, "shown", 1);
        await Save(store, CharacterResource.Basic, "hidden", 1);
        await Save(store, CharacterResource.Stat, "hidden", SnapshotStore.UnlistedRefreshDays - 1);
        await Save(store, CharacterResource.ItemEquipment, "hidden", SnapshotStore.UnlistedRefreshDays);
        await Save(store, CharacterResource.Basic, "removed", 2);
        await Save(store, CharacterResource.Stat, "removed", 40);
        await store.SetHiddenAsync(true, "hidden");
        await store.RemoveCharacterAsync("removed");

        var server = Server();
        await Run(server, store);
        Assert.Equal(["removed stat", "hidden item-equipment", "shown basic"], Calls(server));

        // 다시 보이게 하면 다음 갱신부터 매일 받는다.
        await store.SetHiddenAsync(false, "hidden");
        await Run(server, store);
        Assert.Equal(["hidden stat", "hidden basic"], Calls(server).Skip(3));
    }

    [Theory]
    [InlineData(400, "OPENAPI00003"), InlineData(400, "OPENAPI00004"), InlineData(400, "OPENAPI00009")]
    [InlineData(200, "[]"), InlineData(200, """{"character_name":null}""")]
    public async Task 한_종류의_오류에_나머지까지_멈추지_않는다(int status, string body)
    {
        var store = Open();
        await Save(store, CharacterResource.Basic, "gone", 3);
        await Save(store, CharacterResource.Basic, "a", 2);
        var server = Server(ocid => ocid == "gone" ? (status, status == 200 ? body : Stub.Error(body)) : (200, Body(300)));
        Assert.Equal(["a"], await Run(server, store));
        Assert.Equal(2, server.Requests.Count);
        // 보이던 값은 그대로 두고, 같은 날에는 다시 부르지 않다가 다음 날 다시 부른다.
        Assert.Equal(200, (await store.LatestAsync(CharacterResource.Basic, "gone"))?.Value.Level);
        Assert.Empty(await Run(server, store));
        Assert.Equal(2, server.Requests.Count);
        Assert.Equal(["gone", "a"], (await store.OutdatedLatestAsync(Today.AddDays(1))).Where(item => item.Resource == "basic").Select(item => item.Ocid));
    }

    [Fact]
    public async Task 늘_실패하는_종류가_있어도_같은_캐릭터의_나머지는_날마다_받는다()
    {
        var store = Open();
        await Save(store, CharacterResource.Basic, "a", 2);
        await Save(store, CharacterResource.HexaMatrix, "a", 3);
        await Save(store, CharacterResource.Stat, "a", 1);
        var server = new StubTransport(address => address.Resource() == "hexamatrix" ? (400, Stub.Error("OPENAPI00009")) : (200, Body(300)));
        Assert.Equal(["a", "a"], await Run(server, store));
        Assert.Equal(["a hexamatrix", "a basic", "a stat"], Calls(server));
        Assert.Empty(await Run(server, store));
        Assert.Equal(3, server.Requests.Count);
        // 다음 날에는 실패한 것이 가장 오래돼 먼저 불리지만, 거기서 끝나지 않는다.
        await Loader(server, store, 1000).RefreshOutdatedAsync(today: Today.AddDays(1), cancellation: Cancellation);
        Assert.Equal(["a hexamatrix", "a basic", "a stat"], Calls(server).Skip(3));
    }

    [Fact]
    public async Task 없는_캐릭터는_하루에_한_번만_부르고_다른_캐릭터는_그대로_받는다()
    {
        var store = Open();
        await Save(store, CharacterResource.Basic, "gone", 5);
        await Save(store, CharacterResource.Stat, "gone", 4);
        await Save(store, CharacterResource.HexaMatrix, "gone", 2);
        await Save(store, CharacterResource.Basic, "a", 3);
        await Save(store, CharacterResource.Stat, "a", 1);
        var server = Server(ocid => ocid == "gone" ? (400, Stub.Error("OPENAPI00003")) : (200, Body(300)));
        Assert.Equal(["a", "a"], await Run(server, store));
        Assert.Equal(["gone basic", "a basic", "a stat"], Calls(server));
        // 같은 날 다시 켜면 나머지 종류도 부르지 않고, 보이던 값은 남는다.
        Assert.Empty(await Run(server, store));
        Assert.Equal(3, server.Requests.Count);
        Assert.Equal(200, (await store.LatestAsync(CharacterResource.Basic, "gone"))?.Value.Level);

        await Loader(server, store, 1000).RefreshOutdatedAsync(today: Today.AddDays(1), cancellation: Cancellation);
        Assert.Equal(["gone basic", "a basic", "a stat"], Calls(server).Skip(3));
    }

    [Fact]
    public async Task 하나가_실패한_뒤_멈췄으면_같은_날_다시_켤_때_나머지를_잇는다()
    {
        var store = Open();
        await Save(store, CharacterResource.HexaMatrix, "a", 3);
        await Save(store, CharacterResource.Basic, "a", 2);
        var first = new StubTransport(address => (400, Stub.Error(address.Resource() == "hexamatrix" ? "OPENAPI00009" : "OPENAPI00010")));
        await Assert.ThrowsAsync<OpenApiException>(() => Run(first, store));
        var second = Server();
        Assert.Equal(["a"], await Run(second, store));
        Assert.Equal(["a basic"], Calls(second));
    }

    [Fact]
    public async Task 없는_캐릭터를_미뤄도_다른_캐릭터는_같은_날_다시_켤_때_잇는다()
    {
        var store = Open();
        await Save(store, CharacterResource.Basic, "gone", 3);
        await Save(store, CharacterResource.Stat, "gone", 1);
        await Save(store, CharacterResource.Basic, "a", 2);
        await Assert.ThrowsAsync<OpenApiException>(() => Run(Server(ocid => (400, Stub.Error(ocid == "gone" ? "OPENAPI00003" : "OPENAPI00010"))), store));
        var second = Server();
        Assert.Equal(["a"], await Run(second, store));
        Assert.Equal(["a basic"], Calls(second));
    }

    /// <summary>모든 종류에 내용이 하나씩 들어 있는 응답.</summary>
    private const string Filled = """
        {"final_stat":[{"stat_name":"전투력","stat_value":"1"}],
         "item_equipment":[{"item_equipment_slot":"모자","item_equipment_part":"모자","item_name":"-"}],
         "character_skill":[{"skill_name":"가"}],"character_link_skill":[{"skill_name":"가"}],
         "symbol":[{"symbol_name":"가"}],"character_hexa_core_equipment":[{"hexa_core_name":"가"}],"character_hexa_stat_core":[{"slot_id":"0"}],
         "pet_1_name":"가","cash_item_equipment_base":[{"cash_item_name":"가"}],"daily_contents":[{"content_name":"가"}],
         "hyper_stat_preset_1":[{"stat_type":"가","stat_level":1}],"hyper_stat_preset_2":[],"hyper_stat_preset_3":[],
         "ability_info":[{"ability_value":"가"}],"ability_preset_1":null,"ability_preset_2":null,"ability_preset_3":null,
         "set_effect":[{"set_name":"가","set_effect_info":[],"set_option_full":[]}]}
        """;

    [Theory]
    [InlineData("{}"), InlineData("""{"symbol":null,"character_hexa_core_equipment":null,"character_skill":null,"pet_1_name":null,"daily_contents":[]}""")]
    // 목록이 없으면 오류인 종류도 빈 목록으로는 올 수 있다.
    [InlineData("""
        {"final_stat":[],"item_equipment":[],"hyper_stat_preset_1":[],"hyper_stat_preset_2":[],"hyper_stat_preset_3":[],
         "ability_info":[],"ability_preset_1":null,"ability_preset_2":null,"ability_preset_3":null,"set_effect":[]}
        """)]
    public async Task 비어_온_값은_저장된_값을_지우지_않고_그_종류만_미룬다(string empty)
    {
        var store = Open();
        await Check(CharacterResource.Stat);
        await Check(CharacterResource.ItemEquipment);
        await Check(CharacterResource.Skills(6));
        await Check(CharacterResource.LinkSkills);
        await Check(CharacterResource.SymbolEquipment);
        await Check(CharacterResource.HexaMatrix);
        await Check(CharacterResource.HexaMatrixStat);
        await Check(CharacterResource.HyperStat);
        await Check(CharacterResource.Ability);
        await Check(CharacterResource.SetEffect);
        await Check(CharacterResource.PetEquipment);
        await Check(CharacterResource.CashItemEquipment);
        await Check(CharacterResource.Scheduler);

        async Task Check<T>(CharacterResource<T> resource)
        {
            var ocid = resource.Name;
            await Save(store, resource, ocid, 1);
            await store.SaveLatestAsync(Stub.Utf8(Filled), resource, ocid, Today.Start.AddHours(-1));
            var server = Server(_ => (200, empty));
            Assert.Empty(await Run(server, store));
            Assert.False(resource.IsEmpty((await store.LatestAsync(resource, ocid))!.Value), ocid);
            Assert.Empty(await Run(server, store));
            Assert.Single(server.Requests);
            Assert.Contains(new OutdatedLatest(ocid, resource.Name), await store.OutdatedLatestAsync(Today.AddDays(1)));
        }
    }

    /// <summary>고르기의 카드에 그림을 채우느라 기본 정보만 받은 캐릭터.</summary>
    [Fact]
    public async Task 그림만_받은_캐릭터는_한_달이_다_돼_갈_때만_받는다()
    {
        var store = Open();
        await Save(store, CharacterResource.Basic, "a", SnapshotStore.UnlistedRefreshDays - 1, isOpened: false);
        await Save(store, CharacterResource.Basic, "b", SnapshotStore.UnlistedRefreshDays, isOpened: false);
        await Save(store, CharacterResource.Basic, "c", 1);
        var server = Server();
        await Run(server, store);
        Assert.Equal(["b basic", "c basic"], Calls(server));
    }

    [Fact]
    public async Task 주간_보스에서_일정만_받은_캐릭터는_날마다_부르지_않는다()
    {
        var store = Open();
        await Save(store, CharacterResource.Scheduler, "a", 1, isOpened: false);
        await Save(store, CharacterResource.Scheduler, "b", 1);
        // 오래된 값은 다른 것처럼 한 번 새로 받는다.
        await Save(store, CharacterResource.Scheduler, "c", 40, isOpened: false);
        Assert.Equal([new OutdatedLatest("c", "scheduler"), new OutdatedLatest("b", "scheduler")], await store.OutdatedLatestAsync(Today));
    }

    /// <summary>일정은 지금 키의 계정에 있는 캐릭터만 온다. 25일이 넘었거나 앞날에 받은 것도 마찬가지다.</summary>
    [Theory]
    [InlineData(1, true), InlineData(SnapshotStore.UnlistedRefreshDays, true), InlineData(-1, true), InlineData(SnapshotStore.UnlistedRefreshDays, false)]
    public async Task 키를_바꿔_계정에_없는_캐릭터의_일정은_부르지_않고_나머지는_받는다(int daysAgo, bool isAdded)
    {
        var store = Open();
        if (isAdded) await store.SaveCharacterAsync(new SavedCharacter("a", "a", "-", "-", 1, CharacterOrigin.Manual));
        await Save(store, CharacterResource.Basic, "a", SnapshotStore.UnlistedRefreshDays);
        await Save(store, CharacterResource.Stat, "a", SnapshotStore.UnlistedRefreshDays);
        await Save(store, CharacterResource.Scheduler, "a", daysAgo);
        await store.ReplaceAccountCharactersAsync([]);
        var server = new StubTransport(address => address.Resource() == "character-state" ? (400, Stub.Error("OPENAPI00003")) : (200, Body(300)));
        Assert.Equal(["a", "a"], await Run(server, store));
        Assert.Equal(["a basic", "a stat"], Calls(server).Order());
        Assert.NotNull(await store.LatestAsync(CharacterResource.Scheduler, "a"));
    }

    [Fact]
    public async Task 계정에_없는_캐릭터의_일정은_갱신하지_않는_대신_30일이_지나면_지운다()
    {
        var store = Open();
        await Save(store, CharacterResource.Scheduler, "mine", 31);
        await Save(store, CharacterResource.Scheduler, "other", 31);
        await store.RemoveCharacterAsync("other");
        Assert.NotNull(await store.LatestAsync(CharacterResource.Scheduler, "other"));
        await Run(Server(_ => (400, Stub.Error("OPENAPI00009"))), store);
        Assert.NotNull(await store.LatestAsync(CharacterResource.Scheduler, "mine"));
        Assert.Null(await store.LatestAsync(CharacterResource.Scheduler, "other"));
    }

    [Theory]
    // 원래 비어 있던 값과 풀리지 않는 값은 지킬 것이 없다. 새 값으로 바꿔야 날마다 다시 부르지 않는다.
    [InlineData("{}", false), InlineData("", true)]
    public async Task 저장된_값이_비었거나_깨졌으면_비어_온_값으로_바꾼다(string saved, bool isBroken)
    {
        var store = Open();
        await Save(store, CharacterResource.SymbolEquipment, "a", 1);
        await store.SaveLatestAsync(Stub.Utf8(saved), CharacterResource.SymbolEquipment, "a", Today.Start.AddHours(-1));
        if (isBroken)
        {
            using var other = new SqliteDatabase(File);
            other.Execute("UPDATE latest SET body = x'FFFF'");
        }
        Assert.Equal(["a"], await Run(Server(_ => (200, "{}")), store));
        Assert.Empty((await store.LatestAsync(CharacterResource.SymbolEquipment, "a"))!.Value.Symbols);
    }

    [Theory]
    [InlineData("""{"symbol":"-"}"""), InlineData("""{"symbol":[{"symbol_name":"가","symbol_force":"1000000001"}]}""")]
    public async Task 사용자가_누른_새로고침에_풀리지_않는_응답이_오면_저장된_값이_남는다(string body)
    {
        var store = Open();
        await store.SaveLatestAsync(Stub.Utf8(Filled), CharacterResource.SymbolEquipment, "a", Today.Start.AddHours(-1));
        await Assert.ThrowsAnyAsync<System.Text.Json.JsonException>(() => Loader(Server(_ => (200, body)), store).RefreshStaleSymbolsAsync("a", cancellation: Cancellation));
        var saved = await store.LatestAsync(CharacterResource.SymbolEquipment, "a");
        Assert.Equal("가", Assert.Single(saved!.Value.Symbols).Name);
        Assert.Equal(Today.Start.AddHours(-1), saved.FetchedAt);
    }

    [Fact]
    public async Task 사용자가_누른_새로고침은_비어_온_값도_따른다()
    {
        var store = Open();
        await store.SaveLatestAsync(Stub.Utf8(Filled), CharacterResource.SymbolEquipment, "a", Today.Start.AddHours(-1));
        Assert.True(await Loader(Server(_ => (200, "{}")), store).RefreshStaleSymbolsAsync("a", cancellation: Cancellation));
        Assert.Empty((await store.LatestAsync(CharacterResource.SymbolEquipment, "a"))!.Value.Symbols);
    }

    [Theory]
    [InlineData(400, "OPENAPI00005", OpenApiFailure.InvalidKey, 1), InlineData(400, "OPENAPI00010", OpenApiFailure.UnderMaintenance, 1)]
    [InlineData(403, "", OpenApiFailure.Unexpected, 1)]
    // 곧 풀릴 수 있는 오류는 두 번 더 불러 보고 멈춘다.
    [InlineData(429, "", OpenApiFailure.CallLimitExceeded, 3), InlineData(500, "", OpenApiFailure.Unexpected, 3), InlineData(0, "", OpenApiFailure.Network, 3)]
    public async Task 계속해도_소용없는_오류면_멈춘다(int status, string code, OpenApiFailure expected, int calls)
    {
        var store = Open();
        foreach (var ocid in new[] { "a", "b", "c" }) await Save(store, CharacterResource.Basic, ocid, 1);
        var server = Server(_ => status == 0 ? throw new HttpRequestException() : (status, Stub.Error(code)));
        Assert.Equal(expected, (await Assert.ThrowsAsync<OpenApiException>(() => Run(server, store))).Failure);
        Assert.Equal(calls, server.Requests.Count);
        // 시도한 것으로 치지 않아 다음에 켜면 처음부터 이어진다.
        Assert.Equal(3, (await store.OutdatedLatestAsync(Today)).Count);
    }

    [Fact]
    public async Task 키를_버리면_멈추고_받던_것은_저장하지_않는다()
    {
        var store = Open();
        await Save(store, CharacterResource.Basic, "a", 2);
        await Save(store, CharacterResource.Basic, "b", 1);
        OpenApiClient? client = null;
        var server = Server(_ =>
        {
            client!.Revoke();
            return (200, Body(300));
        });
        client = Stub.Client(server);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new SnapshotLoader(client, store).RefreshOutdatedAsync(today: Today, cancellation: Cancellation));
        Assert.Single(server.Requests);
        Assert.Equal(["a", "b"], (await store.OutdatedLatestAsync(Today)).Select(item => item.Ocid));
    }

    [Fact]
    public async Task 새로고침_몫을_남기고_멈췄다가_이어진다()
    {
        var store = Open();
        for (var index = 0; index < 12; index++) await Save(store, CharacterResource.Basic, $"{index}", 20 - index);
        var first = Server();
        var error = await Assert.ThrowsAsync<OpenApiException>(() => Run(first, store, perDay: 10));
        Assert.Equal(OpenApiFailure.DailyLimitReached, error.Failure);
        Assert.Equal(Enumerable.Range(0, 9).Select(index => $"{index} basic"), Calls(first));
        Assert.Equal(["9", "10", "11"], await Run(Server(), store));
    }

    [Fact]
    public async Task 차례를_기다리는_사이_받은_것은_부르지_않는다()
    {
        var store = Open();
        await Save(store, CharacterResource.Basic, "a", 2);
        await Save(store, CharacterResource.Basic, "b", 1);
        var server = Server(ocid =>
        {
            if (ocid == "a") Save(store, CharacterResource.Basic, "b", 0).GetAwaiter().GetResult();
            return (200, Body(300));
        });
        Assert.Equal(["a"], await Run(server, store));
        Assert.Single(server.Requests);
    }

    [Fact]
    public async Task 받은_날은_한국_날짜로_가른다()
    {
        var store = Open();
        var day = Stub.Day("2026-12-21");
        foreach (var time in new[] { "2026-12-20T23:59:59+09:00", "2026-12-21T00:00:00+09:00", "2026-12-21T23:59:59+09:00", "2026-12-22T00:00:00+09:00" })
        {
            await store.SaveCharacterAsync(new SavedCharacter(time, time, "-", "-", 1, CharacterOrigin.Manual));
            await store.SaveLatestAsync(Stub.Utf8(Body(200)), CharacterResource.Stat, time, DateTimeOffset.Parse(time, CultureInfo.InvariantCulture));
        }
        // 시계를 되돌려 앞날로 적힌 것도 다시 받는다.
        Assert.Equal(["2026-12-20T23:59:59+09:00", "2026-12-22T00:00:00+09:00"], (await store.OutdatedLatestAsync(day)).Select(item => item.Ocid));
    }

    [Fact]
    public async Task 지난_날짜의_기록은_건드리지_않는다()
    {
        var store = Open();
        var day = Stub.Day("2026-12-01");
        await store.SaveRecordAsync(Stub.Utf8(Body(100)), CharacterResource.Basic, "a", day);
        var server = Server();
        Assert.Empty(await Run(server, store));
        Assert.Empty(server.Requests);
        Assert.Equal(100, (await store.RecordIfCompleteAsync(CharacterResource.Basic, "a", day))?.Level);
    }

    [Fact]
    public async Task 실패한_날을_적지_않던_저장소를_옮긴다()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(File)!);
        using (var old = new SqliteDatabase(File))
        {
            old.Execute("CREATE TABLE latest (ocid TEXT NOT NULL, resource TEXT NOT NULL, body BLOB NOT NULL, fetched_at REAL NOT NULL, PRIMARY KEY (ocid, resource))");
            old.Execute("INSERT INTO latest VALUES ('a', 'basic', x'00', 0)");
        }
        var store = Open();
        await store.SaveCharacterAsync(new SavedCharacter("a", "a", "-", "-", 1, CharacterOrigin.Manual));
        Assert.Equal([new OutdatedLatest("a", "basic")], await store.OutdatedLatestAsync(Today));
        await store.MarkRefreshFailedAsync(new OutdatedLatest("a", "basic"), Today);
        Assert.Empty(await store.OutdatedLatestAsync(Today));
        // 다시 받으면 적어 둔 날이 지워진다.
        await Save(store, CharacterResource.Basic, "a", 1);
        Assert.Single(await store.OutdatedLatestAsync(Today));
    }

    [Fact]
    public async Task 모르는_종류는_부르지_않고_지나간다()
    {
        await Save(Open(), CharacterResource.Basic, "a", 1);
        using (var other = new SqliteDatabase(File)) other.Execute("INSERT INTO latest (ocid, resource, body, fetched_at) VALUES ('a', 'later', x'00', 0)");
        var server = Server();
        Assert.Equal(["a"], await Run(server, Open()));
        Assert.Equal(["a basic"], Calls(server));
    }
}
