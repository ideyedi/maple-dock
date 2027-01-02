using MapleDock.Core.Models;
using MapleDock.Core.Storage;

namespace MapleDock.Tests;

public class SavedSymbolDailyTests : StoreTests
{
    private static readonly SymbolDaily Daily = new("20", "10");

    private static Task<SymbolDaily> Read(SnapshotStore store, string ocid) => store.ReadLatestAsync(ocid, saved => saved.SymbolDaily());

    [Fact]
    public async Task 캐릭터마다_두고_키를_지울_때_모두_지운다()
    {
        var store = Open();
        Assert.Equal(SymbolDaily.Empty, await Read(store, "a"));
        await store.SaveSymbolDailyAsync("a", Daily);
        await store.SaveSymbolDailyAsync("b", Daily with { Arcane = "" });
        await store.SaveSymbolDailyAsync("a", Daily with { Arcane = "30" });
        Assert.Equal([new("30", "10"), new("", "10")], [await Read(store, "a"), await Read(store, "b")]);
        await store.RenameCharacterAsync("a", "c");
        Assert.Equal([SymbolDaily.Empty, new("30", "10")], [await Read(store, "a"), await Read(store, "c")]);
        await store.ClearSymbolDailyAsync();
        Assert.Equal([SymbolDaily.Empty, SymbolDaily.Empty], [await Read(store, "b"), await Read(store, "c")]);
    }

    [Fact]
    public async Task 이_표가_없던_파일을_열면_앞의_것을_두고_표만_더한다()
    {
        var store = Open();
        var dummy = new SavedDummy(new("12조", "2분"), Stub.Day("2026-12-28"), null);
        await store.SaveDummyAsync("a", dummy);
        store.Dispose();
        using (var old = new SqliteDatabase(File)) old.Execute("DROP TABLE symbol_daily");
        store = Open();
        await store.SaveSymbolDailyAsync("a", Daily);
        Assert.Equal((Daily, dummy), (await Read(store, "a"), await store.DummyAsync("a")));
    }
}
