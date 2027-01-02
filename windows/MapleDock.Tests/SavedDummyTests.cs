using MapleDock.Core.Bosses;
using MapleDock.Core.Models;
using MapleDock.Core.Storage;

namespace MapleDock.Tests;

public sealed class SavedDummyTests : StoreTests
{
    private static readonly GameDate Day = Stub.Day("2026-12-28");
    private static readonly DummyState State = new(100_000_000, 90.5, new DamageStats(5_000, 400, 100, new GearAttackPercent(95, true)));
    private static readonly SavedDummy Dummy = new(new DummyEntry("1조 2345억", "5:40"), Day, State);

    [Fact]
    public async Task 캐릭터마다_하나를_저장하고_덮어쓰고_지운다()
    {
        var store = Open();
        Assert.Null(await store.DummyAsync("a"));
        await store.SaveDummyAsync("a", Dummy);
        await store.SaveDummyAsync("b", Dummy with { Date = Day.AddDays(1) });
        Assert.Equal(Dummy, await store.DummyAsync("a"));
        Assert.Equal(Dummy, await store.ReadLatestAsync("a", latest => latest.Dummy()));

        var next = new SavedDummy(new DummyEntry(" 2조 ", "340초"), Day.AddDays(2), null);
        await store.SaveDummyAsync("a", next);
        store.Dispose();
        store = Open();
        Assert.Equal(next, await store.DummyAsync("a"));
        Assert.Equal("2조", (await store.DummyAsync("a"))!.Entry.Damage);

        await store.RemoveDummyAsync("a");
        Assert.Null(await store.DummyAsync("a"));
        Assert.Equal(Day.AddDays(1), (await store.DummyAsync("b"))!.Date);
    }

    [Fact]
    public async Task 바로_앞의_것도_함께_저장하고_함께_지운다()
    {
        var store = Open();
        var both = new SavedDummy(new DummyEntry("2조", "2분"), Day.AddDays(3), null) { Previous = Dummy };
        await store.SaveDummyAsync("a", both);
        await store.SaveDummyAsync("b", both);
        store.Dispose();
        store = Open();
        Assert.Equal(both, await store.DummyAsync("a"));
        await store.SaveDummyAsync("b", both with { Previous = null });
        Assert.Equal(both with { Previous = null }, await store.DummyAsync("b"));
        await store.RemoveDummyAsync("a");
        await store.SaveDummyAsync("a", Dummy);
        Assert.Equal(Dummy, await store.DummyAsync("a"));
    }

    [Fact]
    public async Task 옛_버전이_기록만_바꾸거나_지워도_앞의_것이_섞이지_않는다()
    {
        var store = Open();
        var both = new SavedDummy(new DummyEntry("2조", "2분"), Day.AddDays(3), null) { Previous = Dummy };
        await store.SaveDummyAsync("a", both);
        using (var old = new SqliteDatabase(File))
        {
            old.Execute("INSERT OR REPLACE INTO dummy_damage (ocid, damage, time, date, state) VALUES ('a', '3조', '2분', '2027-01-05', NULL)");
            Assert.Equal(Dummy, (await store.DummyAsync("a"))!.Previous);
            old.Execute("DELETE FROM dummy_damage");
        }
        Assert.Null(await store.DummyAsync("a"));
    }

    [Fact]
    public async Task 키로_다시_찾아_ocid_가_바뀌면_남는_기록의_앞의_것만_따라간다()
    {
        var store = Open();
        var both = new SavedDummy(new DummyEntry("2조", "2분"), Day.AddDays(3), null) { Previous = Dummy };
        await store.SaveDummyAsync("a", both);
        await store.RenameCharacterAsync("a", "b");
        Assert.Equal((null, both), (await store.DummyAsync("a"), await store.DummyAsync("b")));
        await store.SaveDummyAsync("c", Dummy);
        await store.RenameCharacterAsync("b", "c");
        Assert.Equal(Dummy, await store.DummyAsync("c"));
    }

    /// <summary>받지 않은 것은 받으면 되지만, 받았는데 읽지 못한 것은 다시 받아도 같다.</summary>
    [Fact]
    public async Task 스탯을_받지_않은_것과_읽지_못한_것을_가려_읽는다()
    {
        var store = Open();
        foreach (var state in new[] { null, new DummyState(null, null, null), State, State with { Damage = State.Damage! with { AttackPercent = null } } })
        {
            await store.SaveDummyAsync("a", Dummy with { State = state });
            Assert.Equal(state, (await store.DummyAsync("a"))!.State);
        }
    }

    [Theory]
    [InlineData("{"), InlineData(""), InlineData("[]"), InlineData("""{"Power":"많이"}"""), InlineData("""{"Power":0}""")]
    [InlineData("""{"Damage":{"Attack":0,"Damage":400,"CriticalDamage":100}}""")]
    [InlineData("""{"Damage":{"Attack":5000,"Damage":400,"CriticalDamage":100,"AttackPercent":{"Value":1001,"IsMagic":false}}}""")]
    public async Task 스탯이_깨졌으면_적은_글자와_날짜만_남는다(string state)
    {
        var store = Open();
        await store.SaveDummyAsync("a", Dummy);
        using (var database = new SqliteDatabase(File)) database.Execute("UPDATE dummy_damage SET state = $state", ("$state", state));
        Assert.Equal(Dummy with { State = null }, await store.DummyAsync("a"));
    }

    [Fact]
    public async Task 날짜를_읽지_못하면_기록이_없는_것으로_본다()
    {
        var store = Open();
        await store.SaveDummyAsync("a", Dummy);
        using (var database = new SqliteDatabase(File)) database.Execute("UPDATE dummy_damage SET date = '어제'");
        Assert.Null(await store.DummyAsync("a"));
    }

    [Fact]
    public async Task 이_표가_없던_파일을_열어도_날짜별_요약을_다시_만들지_않는다()
    {
        var store = Open();
        await store.SaveRecordAsync(Stub.Fixture("basic"), CharacterResource.Basic, "a", Day);
        await store.SaveDummyAsync("b", Dummy);
        store.Dispose();
        // 허수딜 기록만 있던 때의 파일이면 기록이 그대로 남는다.
        using (var old = new SqliteDatabase(File)) old.Execute("DROP TABLE previous_dummy");
        store = Open();
        Assert.Equal(Dummy, await store.DummyAsync("b"));
        await store.SaveDummyAsync("b", Dummy with { Previous = Dummy });
        Assert.Equal(Dummy, (await store.DummyAsync("b"))!.Previous);
        store.Dispose();
        using (var old = new SqliteDatabase(File))
        {
            old.Execute("DROP TABLE dummy_damage");
            old.Execute("DROP TABLE previous_dummy");
        }
        var before = Summaries();
        store = Open();
        await store.SaveDummyAsync("a", Dummy);
        Assert.Equal(Dummy, await store.DummyAsync("a"));
        Assert.False(await store.IsRebuildingAsync("a"));
        Assert.Equal(before, Summaries());

        (int Version, string? Date) Summaries()
        {
            using var database = new SqliteDatabase(File);
            return (database.FirstRow("PRAGMA user_version", row => row.GetInt32(0)), database.FirstRow("SELECT date FROM daily", row => row.GetString(0)));
        }
    }

    [Fact]
    public async Task 캐릭터를_목록에서_빼거나_계정을_새로_받아도_남는다()
    {
        var store = Open();
        await store.SaveCharacterAsync(new SavedCharacter("a", "시험하나", "스카니아", "비숍", 280, CharacterOrigin.Manual));
        await store.SaveDummyAsync("a", Dummy);
        await store.RemoveCharacterAsync("a");
        await store.ReplaceAccountCharactersAsync([]);
        Assert.Equal(Dummy, await store.DummyAsync("a"));
    }
}
