using MapleDock.Core.Models;
using MapleDock.Core.OpenApi;
using MapleDock.Core.Storage;
using Microsoft.Data.Sqlite;

namespace MapleDock.Tests;

public class SnapshotTests : StoreTests
{
    private static readonly GameDate Date = Stub.Day("2026-12-21");
    private static readonly string Stat = Stub.FixtureText("stat");

    [Fact]
    public async Task 날짜별_기록은_두_번_받지_않는다()
    {
        var transport = new StubTransport(200, Stat);
        await Loader(transport, Open()).LoadRecordAsync(CharacterResource.Stat, "a", Date, cancellation: Cancellation);
        var reopened = Open();
        await Loader(transport, reopened).LoadRecordAsync(CharacterResource.Stat, "a", Date, cancellation: Cancellation);
        Assert.Single(transport.Requests);
        Assert.Equal(12_345_678, (await reopened.RecordIfCompleteAsync(CharacterResource.Stat, "a", Date))?.CombatPower);
    }

    [Fact]
    public async Task 동시에_불러도_한_번만_받는다()
    {
        var transport = new StubTransport(200, Stat);
        var loader = Loader(transport, Open());
        await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => loader.LoadRecordAsync(CharacterResource.Stat, "a", Date, cancellation: Cancellation)));
        Assert.Single(transport.Requests);
    }

    [Fact]
    public async Task 캐릭터_날짜_종류가_다르면_따로_받는다()
    {
        var transport = new StubTransport(200, Stat);
        var loader = Loader(transport, Open());
        await loader.LoadRecordAsync(CharacterResource.Stat, "a", Date, cancellation: Cancellation);
        await loader.LoadRecordAsync(CharacterResource.Stat, "b", Date, cancellation: Cancellation);
        await loader.LoadRecordAsync(CharacterResource.Stat, "a", Date.AddDays(-1), cancellation: Cancellation);
        await loader.LoadRecordAsync(CharacterResource.Basic, "a", Date, cancellation: Cancellation);
        Assert.Equal(4, transport.Requests.Count);
    }

    [Fact]
    public async Task 최신_값은_덮어쓰고_기록을_대신하지_않는다()
    {
        var store = Open();
        await Loader(new StubTransport(200, Stub.FixtureText("item-equipment")), store).RefreshAsync(CharacterResource.ItemEquipment, "a", Cancellation);
        Assert.Equal(25, (await store.LatestAsync(CharacterResource.ItemEquipment, "a"))?.Value.Equipped.Count);
        Assert.Null(await store.RecordIfCompleteAsync(CharacterResource.ItemEquipment, "a", Date));

        await Loader(new StubTransport(200, """{"preset_no":2,"item_equipment":[]}"""), store).RefreshAsync(CharacterResource.ItemEquipment, "a", Cancellation);
        Assert.Equal(2, (await store.LatestAsync(CharacterResource.ItemEquipment, "a"))?.Value.ActivePreset);
    }

    [Fact]
    public async Task 오래된_최신_값만_다시_받는다()
    {
        var transport = new StubTransport(address => (200, Stub.FixtureText(address.Resource())));
        var loader = Loader(transport, Open());
        Assert.True(await loader.RefreshStaleAsync("a", cancellation: Cancellation));
        Assert.False(await loader.RefreshStaleAsync("a", DateTimeOffset.UtcNow.AddMinutes(14), Cancellation));
        Assert.Equal(3, transport.Requests.Count);
        Assert.True(await loader.RefreshStaleAsync("a", DateTimeOffset.UtcNow.AddMinutes(16), Cancellation));
        Assert.Equal(6, transport.Requests.Count);
    }

    [Fact]
    public async Task 앞선_시계로_받은_값은_시계를_바로잡으면_다시_받는다()
    {
        var store = Open();
        var now = DateTimeOffset.UtcNow;
        var loader = Loader(new StubTransport(200, "{}"), store);
        await store.SaveLatestAsync(Stub.Utf8("{}"), CharacterResource.SymbolEquipment, "a", now.AddMinutes(14));
        Assert.False(await loader.RefreshStaleSymbolsAsync("a", now, Cancellation));
        await store.SaveLatestAsync(Stub.Utf8("{}"), CharacterResource.SymbolEquipment, "a", now.AddHours(5));
        Assert.True(await loader.RefreshStaleSymbolsAsync("a", now, Cancellation));
    }

    [Fact]
    public async Task 일정은_날짜가_바뀌면_방금_받았어도_다시_받는다()
    {
        var store = Open();
        var before = DateTimeOffset.Parse("2026-12-21T23:55:00+09:00", System.Globalization.CultureInfo.InvariantCulture);
        await store.SaveLatestAsync(Stub.Utf8("{}"), CharacterResource.Scheduler, "a", before);
        await store.SaveLatestAsync(Stub.Utf8("{}"), CharacterResource.SymbolEquipment, "a", before);
        var loader = Loader(new StubTransport(200, "{}"), store);
        Assert.False(await loader.RefreshStaleSchedulerAsync("a", before.AddMinutes(4), Cancellation));
        Assert.False(await loader.RefreshStaleSymbolsAsync("a", before.AddMinutes(7), Cancellation));
        Assert.True(await loader.RefreshStaleSchedulerAsync("a", before.AddMinutes(7), Cancellation));
    }

    [Theory]
    // 그 종류만의 오류면 나머지를 마저 받고, 한도 초과나 없는 캐릭터처럼 계속해도 소용없는 오류면 멈춘다. 한도 초과는 한 번 다시 불러 본 뒤에 멈춘다.
    [InlineData(400, "OPENAPI00009", 2), InlineData(429, "", 2), InlineData(400, "OPENAPI00003", 1)]
    public async Task 여럿을_받다가_하나가_실패하면(int status, string code, int calls)
    {
        var store = Open();
        var server = new StubTransport(address => address.Resource() == "hexamatrix" ? (status, Stub.Error(code)) : (200, "{}"));
        await Assert.ThrowsAsync<OpenApiException>(() => Loader(server, store).RefreshStaleHexaAsync("a", cancellation: Cancellation));
        Assert.Equal(calls, server.Requests.Count);
    }

    [Fact]
    public async Task 스킬은_차수를_나눠_받고_따로_저장한다()
    {
        var transport = new StubTransport(200, """
            {"character_skill":[{"skill_name":"불","skill_level":30,"skill_icon":"https://a/b"}],"character_link_skill":null,"character_owned_link_skill":{"skill_name":null,"skill_level":0,"skill_icon":""}}
            """);
        var store = Open();
        Assert.True(await Loader(transport, store).RefreshStaleSkillsAsync("a", cancellation: Cancellation));
        Assert.Equal(
            [
                "skill?ocid=a&character_skill_grade=6",
                "skill?ocid=a&character_skill_grade=5",
                "skill?ocid=a&character_skill_grade=hyperactive",
                "skill?ocid=a&character_skill_grade=hyperpassive",
                "skill?ocid=a&character_skill_grade=4",
                "skill?ocid=a&character_skill_grade=3",
                "skill?ocid=a&character_skill_grade=2.5",
                "skill?ocid=a&character_skill_grade=2",
                "skill?ocid=a&character_skill_grade=1.5",
                "skill?ocid=a&character_skill_grade=1",
                "skill?ocid=a&character_skill_grade=0",
                "link-skill?ocid=a",
            ],
            transport.Requests.Select(request => request.Address.AbsoluteUri.Split("character/")[1]));
        Assert.Equal([30], (await store.LatestAsync(CharacterResource.Skills(5), "a"))!.Value.Skills.Select(skill => skill.Level));
        Assert.Equal(["불"], (await store.LatestAsync(CharacterResource.Skills("1.5"), "a"))!.Value.Skills.Select(skill => skill.Name));
        Assert.Empty((await store.LatestAsync(CharacterResource.LinkSkills, "a"))!.Value.Received);
        Assert.Null((await store.LatestAsync(CharacterResource.LinkSkills, "a"))!.Value.Own);
    }

    [Fact]
    public async Task 실패한_응답은_남기지_않고_다시_받을_수_있다()
    {
        var store = Open();
        var failing = Loader(new StubTransport(429, ""), store);
        var error = await Assert.ThrowsAsync<OpenApiException>(
            () => failing.LoadRecordAsync(CharacterResource.Stat, "a", Date, cancellation: Cancellation));
        Assert.Equal(OpenApiFailure.CallLimitExceeded, error.Failure);
        var transport = new StubTransport(200, Stat);
        await Loader(transport, store).LoadRecordAsync(CharacterResource.Stat, "a", Date, cancellation: Cancellation);
        Assert.Single(transport.Requests);
    }

    [Fact]
    public async Task 숨긴_표시는_계정_목록을_새로_받아도_남는다()
    {
        var store = Open();
        SavedCharacter[] account = [new("a", "가", "스카니아", "비숍", 280, CharacterOrigin.Account), new("b", "나", "루나", "은월", 290, CharacterOrigin.Account)];
        await store.SaveCharacterAsync(new SavedCharacter("c", "다", "루나", "아란", 200, CharacterOrigin.Manual));
        await store.ReplaceAccountCharactersAsync(account);
        await store.SetHiddenAsync(true, "a");
        await store.ReplaceAccountCharactersAsync(account);
        Assert.Equal([("b", false), ("a", true), ("c", false)], (await store.CharactersAsync()).Select(item => (item.Ocid, item.IsHidden)));
        await store.SetHiddenAsync(false, "a");
        await store.RemoveCharacterAsync("c");
        Assert.Equal([("b", false), ("a", false)], (await store.CharactersAsync()).Select(item => (item.Ocid, item.IsHidden)));
    }

    [Fact]
    public async Task 닉네임으로_더한_캐릭터는_다른_계정의_목록에_있다가_없어져도_남는다()
    {
        var store = Open();
        SavedCharacter mine = new("a", "가", "스카니아", "비숍", 280, CharacterOrigin.Account);
        SavedCharacter added = new("b", "나", "루나", "은월", 270, CharacterOrigin.Manual);
        await store.ReplaceAccountCharactersAsync([mine]);
        await store.SaveCharacterAsync(added);
        // 그 캐릭터가 있는 계정의 키로 바꾸면 일정도 받을 수 있는 계정 캐릭터가 된다. 목록을 거듭 받아도 같다.
        var other = added with { Level = 271, Origin = CharacterOrigin.Account };
        await store.ReplaceAccountCharactersAsync([other]);
        await store.ReplaceAccountCharactersAsync([other]);
        Assert.Equal([other with { IsAlsoAdded = true }], await store.CharactersAsync());
        await store.ReplaceAccountCharactersAsync([mine]);
        Assert.Equal([mine, added with { Level = 271 }], await store.CharactersAsync());

        // 목록에서 빼면 더한 것도 잊는다.
        await store.RemoveCharacterAsync("b");
        await store.ReplaceAccountCharactersAsync([other]);
        await store.ReplaceAccountCharactersAsync([mine]);
        Assert.Equal([mine], await store.CharactersAsync());
    }

    [Fact]
    public void 열_수_없는_파일은_오류()
    {
        Directory.CreateDirectory(File);
        Assert.Throws<SqliteException>(() => new SqliteDatabase(File));
    }
}
