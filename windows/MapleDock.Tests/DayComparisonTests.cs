using MapleDock.App.History;
using MapleDock.Core.Models;
using MapleDock.Core.OpenApi;
using MapleDock.Core.Storage;

namespace MapleDock.Tests;

/// <summary>고른 두 날만 견준다. 글까지 함께 본다. 웹도 같은 것을 쓴다.</summary>
public class DayComparisonTests : StoreTests
{
    private static readonly GameDate Day = Stub.Day("2026-12-01");

    private static string Ring(string slot, string name, int star) => $$"""{"item_equipment_slot":"{{slot}}","item_name":"{{name}}","starforce":"{{star}}"}""";

    private static async Task Save(SnapshotStore store, int day, string gear, int preset = 1, long? power = 1000, int strength = 100, int level = 270, int? symbol = null, int? core = null, bool hasStat = true)
    {
        var date = Day.AddDays(day);
        await store.SaveRecordAsync(Stub.Utf8($$"""{"character_level":{{level}},"character_exp_rate":"10.000"}"""), CharacterResource.Basic, "a", date);
        if (hasStat) await store.SaveRecordAsync(Stub.Utf8($$"""{"final_stat":[{"stat_name":"전투력","stat_value":{{(power is null ? "null" : $"\"{power}\"")}}},{"stat_name":"STR","stat_value":"{{strength}}"}]}"""), CharacterResource.Stat, "a", date);
        await store.SaveRecordAsync(Stub.Utf8($$"""{"preset_no":{{preset}},"item_equipment_preset_1":[{{gear}}]}"""), CharacterResource.ItemEquipment, "a", date);
        if (symbol is not null) await store.SaveRecordAsync(Stub.Utf8($$"""{"symbol":[{"symbol_name":"아케인심볼 : 시험 지역","symbol_level":{{symbol}}}]}"""), CharacterResource.SymbolEquipment, "a", date);
        if (core is not null)
        {
            await store.SaveRecordAsync(Stub.Utf8($$"""{"character_hexa_core_equipment":[{"hexa_core_name":"시험 코어","hexa_core_level":{{core}}}]}"""), CharacterResource.HexaMatrix, "a", date);
            // 아직 열지 않은 HEXA 스탯은 비어 온다.
            await store.SaveRecordAsync(Stub.Utf8("""{"character_hexa_stat_core":[]}"""), CharacterResource.HexaMatrixStat, "a", date);
        }
    }

    private static async Task<DayComparisonModel> Compare(SnapshotStore store, int one, int other) =>
        DayComparisonModel.From((await store.CompareDaysAsync("a", Day.AddDays(one), Day.AddDays(other)))!);

    [Fact]
    public async Task 사이에_바꿨다_되돌린_것은_빼고_두_날만_견준다()
    {
        var store = Open();
        string first = $"{Ring("반지1", "가", 10)},{Ring("반지2", "나", 5)},{Ring("무기", "검", 17)}";
        await Save(store, 0, first, symbol: 12, core: 9);
        // 샀다가 되판 모자, 올랐다 내려온 전투력.
        await Save(store, 5, $"{first},{Ring("모자", "되판 모자", 0)}", power: 9000, symbol: 13, core: 10);
        // 반지는 자리만 옮겼고, 나는 옮기며 올렸다.
        await Save(store, 9, $"{Ring("반지3", "가", 10)},{Ring("반지1", "나", 6)},{Ring("무기", "도끼", 0)}", power: 1200, strength: 150, symbol: 14, core: 10);

        foreach (var (one, other) in new[] { (0, 9), (9, 0) })
        {
            var days = await Compare(store, one, other);
            Assert.Equal("26.12.1 → 26.12.10", days.PeriodText);
            Assert.Equal(("+200 (+20.0%)", 200), (days.Changes[0].PowerText, days.Changes[0].PowerDelta));
            Assert.Equal([("전투력", "1000 → 1200"), ("무기", "검 ★17 → 도끼"), ("반지1", "나 ★5 → ★6"), ("심볼", "시험 지역 12 → 14"), ("HEXA", "시험 코어 9 → 10")], days.Changes.Select(change => (change.Label, change.Title)));
            Assert.Equal([new StatLineModel("STR", "100 → 150", "+50", 1)], days.Stats);
            Assert.Empty(days.Notes);
            Assert.Null(days.SameText);
        }
    }

    [Fact]
    public async Task 프리셋이_다르면_전투력과_스탯은_견주지_않는다()
    {
        var store = Open();
        await Save(store, 0, Ring("무기", "검", 17), level: 199);
        await Save(store, 1, Ring("무기", "검", 18), preset: 2, power: 5000, strength: 150, level: 199);
        var days = await Compare(store, 0, 1);
        Assert.Equal((0, "검 ★17 → ★18"), (days.Stats.Count, Assert.Single(days.Changes).Title));
        // 199 레벨에는 심볼과 HEXA 가 없어 그 글이 없다.
        Assert.Equal(["프리셋이 달라(1 → 2) 전투력과 스탯은 견주지 않았습니다."], days.Notes);
    }

    [Fact]
    public async Task 받지_않은_것은_어느_날_것이_없는지_적는다()
    {
        var store = Open();
        await Save(store, 0, Ring("무기", "검", 17));
        await Save(store, 1, Ring("무기", "검", 17), symbol: 12);
        await Save(store, 2, Ring("무기", "검", 17), symbol: 13, core: 3);
        await Save(store, 3, "", hasStat: false, symbol: 13, core: 3);
        Assert.Equal(["심볼 기록이 26.12.1에 없어 견주지 않았습니다.", "HEXA 기록이 두 날 모두 없어 견주지 않았습니다."], (await Compare(store, 0, 1)).Notes);
        Assert.Equal(["심볼·HEXA 기록이 26.12.1에 없어 견주지 않았습니다."], (await Compare(store, 0, 2)).Notes);
        var same = await Compare(store, 0, 2);
        Assert.Equal(("1000 → 1000", "그대로", "견준 것은 모두 그대로입니다."), (Assert.Single(same.Changes).Title, same.Changes[0].PowerText, same.SameText));

        var blank = await Compare(store, 2, 3);
        Assert.Equal(["장비·전투력·스탯 기록이 26.12.4에 없어 견주지 않았습니다."], blank.Notes);
        Assert.Empty(blank.Changes);
        Assert.Equal("견준 것은 모두 그대로입니다.", (await Compare(store, 2, 2)).SameText);
        Assert.Null(blank.SameText);
    }

    [Fact]
    public async Task 없는_날은_견주지_않는다()
    {
        var store = Open();
        await Save(store, 0, Ring("무기", "검", 17));
        Assert.Null(await store.CompareDaysAsync("a", Day, Day.AddDays(1)));
    }

    /// <summary>daysAgo 는 마지막 날에서 며칠 앞인지다.</summary>
    [Theory]
    [InlineData(new[] { 0, 1, 29, 30, 31, 60 }, 30)]
    [InlineData(new[] { 0, 3, 28, 31, 60 }, 28)]
    [InlineData(new[] { 0, 2 }, 2)]
    // 그사이에 하나도 없으면 바로 앞의 기록이다.
    [InlineData(new[] { 0, 45, 90 }, 45)]
    [InlineData(new[] { 0 }, null)]
    [InlineData(new int[0], null)]
    public void 처음에는_30일_전과_가장_최근_날을_고른다(int[] daysAgo, int? start)
    {
        var dates = DayComparison.DefaultDates([.. daysAgo.Select(days => Day.AddDays(-days))]);
        Assert.Equal(start is { } days ? (Day.AddDays(-days), Day) : null, dates);
    }
}
