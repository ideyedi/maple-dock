using System.Text.Json;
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
        var transport = new StubTransport(200, "{}");
        var loader = Loader(transport, Open());
        Assert.True(await loader.RefreshStaleAsync("a", cancellation: Cancellation));
        Assert.False(await loader.RefreshStaleAsync("a", DateTimeOffset.UtcNow.AddMinutes(14), Cancellation));
        Assert.Equal(3, transport.Requests.Count);
        Assert.True(await loader.RefreshStaleAsync("a", DateTimeOffset.UtcNow.AddMinutes(16), Cancellation));
        Assert.Equal(6, transport.Requests.Count);
    }

    [Fact]
    public async Task 스킬은_차수를_나눠_받고_따로_저장한다()
    {
        var transport = new StubTransport(200, """
            {"character_skill":[{"skill_name":"불","skill_level":30,"skill_icon":"https://a/b"}],"character_link_skill":null,"character_owned_link_skill":null}
            """);
        var store = Open();
        Assert.True(await Loader(transport, store).RefreshStaleSkillsAsync("a", cancellation: Cancellation));
        Assert.Equal(
            [
                "skill?ocid=a&character_skill_grade=6", "skill?ocid=a&character_skill_grade=5",
                "skill?ocid=a&character_skill_grade=4", "link-skill?ocid=a",
            ],
            transport.Requests.Select(request => request.Address.AbsoluteUri.Split("character/")[1]));
        Assert.Equal([30], (await store.LatestAsync(CharacterResource.Skills(5), "a"))!.Value.Skills.Select(skill => skill.Level));
        Assert.Empty((await store.LatestAsync(CharacterResource.LinkSkills, "a"))!.Value.Received);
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
    public void 열_수_없는_파일은_오류()
    {
        Directory.CreateDirectory(File);
        Assert.Throws<SqliteException>(() => new SqliteDatabase(File));
    }

    [Theory]
    [InlineData("<html>"), InlineData("[]"), InlineData("null"), InlineData("")]
    public async Task 정상_응답이_아니면_저장된_값을_덮지_않는다(string body)
    {
        var store = Open();
        await Loader(new StubTransport(200, Stat), store).RefreshAsync(CharacterResource.Stat, "a", Cancellation);
        var broken = Loader(new StubTransport(200, body), store);
        await Assert.ThrowsAnyAsync<JsonException>(() => broken.RefreshAsync(CharacterResource.Stat, "a", Cancellation));
        await Assert.ThrowsAnyAsync<JsonException>(() => broken.LoadRecordAsync(CharacterResource.Stat, "a", Date, cancellation: Cancellation));
        Assert.NotNull(await store.LatestAsync(CharacterResource.Stat, "a"));
        Assert.False(await store.HasRecordAsync(CharacterResource.Stat, "a", Date));
    }
}
