using System.Text.Json;
using MapleDock.Core.Models;
using MapleDock.Core.OpenApi;
using MapleDock.Core.Storage;

namespace MapleDock.Tests;

public class DayLogTests : StoreTests
{
    private static readonly GameDate Day = Stub.Day("2026-12-20");

    private static string Item(string slot, string name, int star = 0, string? grade = null)
    {
        var potential = grade is null ? "" : $@",""potential_option_grade"":""{grade}"",""potential_option_1"":""STR +9%""";
        return $@"{{""item_equipment_slot"":""{slot}"",""item_name"":""{name}"",""starforce"":""{star}""{potential}}}";
    }

    private static string Body(string[][] presets, int preset = 1) =>
        $@"{{""preset_no"":{preset},{string.Join(",", presets.Select((items, index) => $@"""item_equipment_preset_{index + 1}"":[{string.Join(",", items)}]"))}}}";

    private async Task<List<DayLog>> Logs(params (GameDate Date, string Body)[] days)
    {
        var store = Open();
        // 채우기는 최근 날짜부터 하므로 저장 순서가 결과를 바꾸면 안 된다.
        foreach (var (date, body) in days.Reverse()) await store.SaveRecordAsync(Stub.Utf8(body), CharacterResource.ItemEquipment, "a", date);
        return await store.DayLogsAsync("a");
    }

    [Fact]
    public async Task 같은_변화는_프리셋을_묶고_최근_날짜부터_온다()
    {
        string[] old = [Item("무기", "검", 17), Item("모자", "모자")], current = [Item("무기", "검", 18), Item("모자", "모자")];
        var logs = await Logs((Day, Body([old, old, old])), (Day.AddDays(1), Body([current, current, old])));
        Assert.Equal([Day.AddDays(1), Day], logs.Select(log => log.Record.Date));
        var change = Assert.Single(logs[0].Gear);
        Assert.Equal([1, 2], change.Presets);
        Assert.Equal((17, 18), (change.Before!.Starforce, change.After!.Starforce));
        Assert.Null(logs[1].Previous);
        Assert.Empty(logs[1].Gear);
    }

    [Fact]
    public async Task 프리셋만_바꾼_날은_장비_변화가_없다()
    {
        string[] boss = [Item("무기", "보스 검")], hunt = [Item("무기", "사냥 검")];
        var logs = await Logs((Day, Body([boss, hunt, []], 1)), (Day.AddDays(1), Body([boss, hunt, []], 2)));
        Assert.Empty(logs[0].Gear);
        Assert.Equal(1, logs[0].Previous?.Preset);
        Assert.Equal(2, logs[0].Record.Preset);
    }

    [Fact]
    public async Task 교체_착용_해제_잠재_변화()
    {
        string[] old = [Item("무기", "검"), Item("모자", "모자"), Item("장갑", "장갑", grade: "유니크")];
        string[] current = [Item("무기", "도끼"), Item("신발", "신발"), Item("장갑", "장갑", grade: "레전드리")];
        var logs = await Logs((Day, Body([old])), (Day.AddDays(1), Body([current])));
        var changes = logs[0].Gear.ToDictionary(change => change.Slot);
        Assert.Equal(4, changes.Count);
        Assert.Equal("도끼", changes["무기"].After?.Name);
        Assert.Null(changes["모자"].After);
        Assert.Null(changes["신발"].Before);
        Assert.Equal("유니크", changes["장갑"].Before?.Potential?.Grade);
        Assert.Equal("레전드리", changes["장갑"].After?.Potential?.Grade);
    }

    private async Task<List<(string Slot, string? Before, string? After)>> Changed(string[] old, string[] current) =>
        [.. (await Logs((Day, Body([old])), (Day.AddDays(1), Body([current]))))[0].Gear.Select(change => (change.Slot, Text(change.Before), Text(change.After)))];

    private static string? Text(GearState? state) => state is null ? null : $"{state.Name} {state.Starforce}";

    /// <summary>반지와 펜던트는 벗었다 다시 끼면 다른 자리로 간다.</summary>
    [Fact]
    public async Task 반지와_펜던트는_자리만_옮기면_바뀐_것이_아니다()
    {
        Assert.Empty(await Changed(
            [Item("반지1", "가", 22), Item("반지2", "나"), Item("펜던트", "다"), Item("펜던트2", "라", 17)],
            [Item("반지3", "가", 22), Item("반지1", "나"), Item("펜던트2", "다"), Item("펜던트", "라", 17)]));
        // 같은 이름이 둘이어도 저마다 제 짝이 있다.
        Assert.Empty(await Changed([Item("반지1", "가", 10), Item("반지2", "가", 17)], [Item("반지4", "가", 10), Item("반지1", "가", 17)]));
    }

    [Fact]
    public async Task 자리를_옮기며_바꾼_반지는_바꾼_것만_적는다()
    {
        // 정말 바꿨다.
        Assert.Equal([("반지2", "나 0", "다 0")], await Changed([Item("반지1", "가"), Item("반지2", "나")], [Item("반지1", "가"), Item("반지2", "다")]));
        Assert.Equal([("반지3", "나 0", "다 0")], await Changed([Item("반지1", "나"), Item("반지2", "가")], [Item("반지1", "가"), Item("반지3", "다")]));
        // 옮기며 강화했다. 지금 낀 자리로 적는다.
        Assert.Equal([("반지3", "가 17", "가 18")], await Changed([Item("반지1", "가", 17), Item("반지2", "나")], [Item("반지3", "가", 18), Item("반지1", "나")]));
        // 같은 이름이 둘이면 그대로인 것을 먼저 빼고 남은 것끼리 견준다.
        Assert.Equal([("반지2", "가 10", "가 12")], await Changed([Item("반지1", "가", 10), Item("반지2", "가", 17)], [Item("반지1", "가", 17), Item("반지2", "가", 12)]));
        // 벗은 것과 새로 낀 것.
        Assert.Equal([("반지2", "나 0", null)], await Changed([Item("반지1", "가"), Item("반지2", "나")], [Item("반지3", "가")]));
        Assert.Equal([("반지1", null, "나 0")], await Changed([Item("반지1", "가")], [Item("반지1", "나"), Item("반지3", "가")]));
    }

    [Fact]
    public async Task 다른_부위와_예비_특수_반지는_자리끼리_견준다()
    {
        Assert.Equal(
            [("반지1", "가 0", null), ("예비 특수 반지", null, "가 0")],
            await Changed([Item("반지1", "가"), Item("무기", "검")], [Item("예비 특수 반지", "가"), Item("무기", "검")]));
        Assert.Equal(2, (await Changed([Item("반지1", "가"), Item("펜던트", "나")], [Item("반지1", "나"), Item("펜던트", "가")])).Count);
    }

    [Fact]
    public async Task 반지의_자리만_옮긴_날은_장비를_바꾼_날로_세지_않는다()
    {
        static string Ring(string slot, string more) => $$"""{"item_equipment_slot":"{{slot}}","item_name":"특수 반지"{{more}}}""";
        const string level = ""","special_ring_level":4""";
        var store = Open();
        await SaveDay(store, Day, 260, 1000, Body([[Ring("반지1", level), Item("반지2", "가")]]));
        await SaveDay(store, Day.AddDays(1), 260, 1200, Body([[Ring("반지3", level), Item("반지1", "가")]]));
        // 한쪽 날에 오지 않은 값은 자리를 옮겨도 견주지 않는다.
        await SaveDay(store, Day.AddDays(2), 260, 1300, Body([[Ring("반지2", ""), Item("반지1", "가")]]));
        await SaveDay(store, Day.AddDays(3), 261, 1400, Body([[Ring("반지1", ""), Item("반지2", "가")]]));
        var logs = await store.DayLogsAsync("a");
        Assert.All(logs, log => Assert.Empty(log.Gear));
        Assert.Equal([new PowerShare(PowerCause.Level, 100, 1), new PowerShare(PowerCause.Other, 300, 2)], PowerGainSummary.From(logs).Shares);
    }

    [Fact]
    public async Task 빈_날은_건너뛰고_앞_장비와_견준다()
    {
        var logs = await Logs(
            (Day, Body([[Item("무기", "검", 10)]])),
            (Day.AddDays(1), """{"preset_no":null,"item_equipment_preset_1":null}"""),
            (Day.AddDays(3), Body([[Item("무기", "검", 12)]])));
        Assert.Empty(logs[1].Gear);
        Assert.Equal(10, logs[0].Gear[0].Before?.Starforce);
    }

    [Fact]
    public async Task 바꿨다_되돌린_장비도_날마다의_것으로_견준다()
    {
        string Star(int star) => Body([[Item("무기", "검", star), Item("모자", "모자", 5)], [Item("무기", "검", 17)]]);
        var logs = await Logs((Day, Star(17)), (Day.AddDays(1), Star(18)), (Day.AddDays(2), Star(17)), (Day.AddDays(3), Star(17)));
        Assert.Equal([0, 1, 1, 0], logs.Select(log => log.Gear.Count));
        Assert.Equal([(18, 17), (17, 18)], logs.SelectMany(log => log.Gear).Select(change => (change.Before!.Starforce, change.After!.Starforce)));
        Assert.All(logs.SelectMany(log => log.Gear), change => Assert.Equal([1], change.Presets));
    }

    [Fact]
    public async Task 비어_온_날의_기록은_null()
    {
        var store = Open();
        await store.SaveRecordAsync(Stub.Utf8("""{"character_name":null}"""), CharacterResource.Basic, "a", Day);
        Assert.Null(await store.RecordIfCompleteAsync(CharacterResource.Basic, "a", Day));
        Assert.Null(await store.RecordIfCompleteAsync(CharacterResource.Stat, "a", Day));
    }

    /// <summary>하루치 기록 셋(기본 정보, 스탯, 장비)을 넣는다.</summary>
    private static async Task SaveDay(SnapshotStore store, GameDate date, int level, long power, string equipment)
    {
        await store.SaveRecordAsync(Stub.Utf8($$"""{"character_level":{{level}},"character_exp_rate":"10.000"}"""), CharacterResource.Basic, "a", date);
        await store.SaveRecordAsync(Stub.Utf8($$"""{"final_stat":[{"stat_name":"전투력","stat_value":"{{power}}"}]}"""), CharacterResource.Stat, "a", date);
        await store.SaveRecordAsync(Stub.Utf8(equipment), CharacterResource.ItemEquipment, "a", date);
    }

    [Fact]
    public async Task 전투력_변화를_그날_바뀐_것과_묶는다()
    {
        string[] boss17 = [Item("무기", "검", 17)], boss18 = [Item("무기", "검", 18)], hunt = [Item("무기", "사냥 검")], hunt2 = [Item("무기", "새 사냥 검")];
        var store = Open();
        await SaveDay(store, Day, 260, 1000, Body([boss17, hunt]));
        await SaveDay(store, Day.AddDays(1), 260, 1200, Body([boss18, hunt]));
        await SaveDay(store, Day.AddDays(2), 261, 1250, Body([boss18, hunt]));
        // 2번 프리셋의 첫 기록은 견줄 것이 없다. 그 뒤로는 2번 프리셋끼리 견준다.
        await SaveDay(store, Day.AddDays(3), 261, 700, Body([boss18, hunt], preset: 2));
        await SaveDay(store, Day.AddDays(4), 261, 760, Body([boss18, hunt], preset: 2));
        // 적용하지 않은 프리셋의 장비만 바뀌었으면 장비 때문으로 보지 않는다.
        await SaveDay(store, Day.AddDays(5), 261, 750, Body([boss17, hunt], preset: 2));
        await SaveDay(store, Day.AddDays(6), 261, 900, Body([boss17, hunt2], preset: 2));

        var logs = await store.DayLogsAsync("a");
        var gains = logs.Select(log => log.Gain).Reverse().ToList();
        Assert.Null(gains[0]);
        Assert.Equal((200, PowerCause.Gear, 20.0), (gains[1]!.Change, gains[1]!.Cause, gains[1]!.Percent));
        Assert.Equal("검", Assert.Single(gains[1]!.Gear).After?.Name);
        Assert.Equal((50, PowerCause.Level), (gains[2]!.Change, gains[2]!.Cause));
        Assert.Null(gains[3]);
        Assert.Equal((60, PowerCause.Other), (gains[4]!.Change, gains[4]!.Cause));
        Assert.Equal((-10, PowerCause.Other), (gains[5]!.Change, gains[5]!.Cause));
        Assert.Empty(gains[5]!.Gear);
        Assert.Equal((150, PowerCause.Gear), (gains[6]!.Change, gains[6]!.Cause));

        var summary = PowerGainSummary.From(logs, largest: 2);
        Assert.Equal(450, summary.Total);
        Assert.Equal(
            [new PowerShare(PowerCause.Gear, 350, 2), new PowerShare(PowerCause.Level, 50, 1), new PowerShare(PowerCause.Other, 50, 2)],
            summary.Shares);
        Assert.Equal([Day.AddDays(1), Day.AddDays(6)], summary.Largest.Select(gain => gain.Date));
    }

    [Fact]
    public async Task 돌아온_날은_같은_프리셋의_앞_기록과_견준다()
    {
        string[] boss17 = [Item("무기", "검", 17)], boss18 = [Item("무기", "검", 18)], hunt = [Item("무기", "사냥 검")];
        var store = Open();
        await SaveDay(store, Day, 260, 1000, Body([boss17, hunt]));
        // 2번을 쓰는 동안 1번의 무기를 강화하고 레벨이 오른다.
        await SaveDay(store, Day.AddDays(1), 260, 400, Body([boss18, hunt], preset: 2));
        await SaveDay(store, Day.AddDays(2), 261, 410, Body([boss18, hunt], preset: 2));
        // 번호가 비어 온 날은 어느 프리셋의 앞 기록도 되지 않는다.
        await SaveDay(store, Day.AddDays(3), 261, 5000, """{"preset_no":null}""");
        await SaveDay(store, Day.AddDays(4), 261, 1300, Body([boss18, hunt]));
        await SaveDay(store, Day.AddDays(5), 261, 410, Body([boss18, hunt], preset: 2));

        var logs = await store.DayLogsAsync("a");
        logs.Reverse();
        Assert.Equal([null, null, Day.AddDays(1), null, Day, Day.AddDays(2)], logs.Select(log => log.PowerSince));
        Assert.Equal([false, false, false, false, true, true], logs.Select(log => log.SkipsForPower));
        var back = logs[4].Gain!;
        Assert.Equal((1, 300, 1000), (back.Preset, back.Change, back.Before));
        // 그 사이에 바뀐 것이 모두 까닭이다. 이날 바로 앞 기록에서 바뀐 장비는 없다.
        Assert.Equal([PowerCause.Gear, PowerCause.Level], back.Causes);
        Assert.Equal((17, 18), (back.Gear[0].Before!.Starforce, back.Gear[0].After!.Starforce));
        Assert.Empty(logs[4].Gear);
        // 돌아왔지만 그대로다.
        Assert.Null(logs[5].Gain);

        // 프리셋의 합은 그 프리셋의 처음과 끝의 차이다.
        foreach (var power in PresetPower.From(logs.Select(log => log.Record)))
        {
            Assert.Equal(power.Last - power.First, PowerGainSummary.From(logs.Where(log => log.Record.Preset == power.Preset)).Total);
        }

        // 돌아온 날의 심볼·HEXA 는 받지 않아 호출이 늘지 않는다. 바로 앞과 견준 하루와 그 앞날만 받는다.
        Assert.Equal([Day.AddDays(2), Day.AddDays(1)], (await store.PowerDetailsAsync("a", Day, Day.AddDays(5), Day)).Select(detail => detail.Date));
    }

    [Fact]
    public async Task 프리셋_하나만_보면_적용한_날과_그_장비가_바뀐_날이_남는다()
    {
        string[] boss17 = [Item("무기", "검", 17)], boss18 = [Item("무기", "검", 18)], hunt = [Item("무기", "사냥 검")], hunt2 = [Item("무기", "새 사냥 검")];
        var store = Open();
        await SaveDay(store, Day, 260, 1000, Body([boss17, hunt]));
        await SaveDay(store, Day.AddDays(1), 260, 1200, Body([boss18, hunt2]));
        await SaveDay(store, Day.AddDays(2), 260, 1250, Body([boss18, hunt2]));
        await SaveDay(store, Day.AddDays(3), 260, 500, Body([boss18, hunt2], preset: 2));

        var logs = await store.DayLogsAsync("a");
        Assert.Same(logs, DayLog.ForPreset(logs, null));
        var hunting = DayLog.ForPreset(logs, 2);
        Assert.Equal([Day.AddDays(3), Day.AddDays(1)], hunting.Select(log => log.Record.Date));
        Assert.Equal(500, hunting[0].Record.CombatPower);
        // 적용하지 않은 날의 전투력은 다른 프리셋의 것이다.
        Assert.Equal((null, null), (hunting[1].Record.CombatPower, hunting[1].Gain));
        Assert.Equal("새 사냥 검", Assert.Single(hunting[1].Gear).After?.Name);
        Assert.Equal([1], Assert.Single(DayLog.ForPreset(logs, 1)[1].Gear).Presets);
    }

    private static string Symbols(params (string Name, int Level)[] symbols) =>
        $$"""{"symbol":[{{string.Join(",", symbols.Select(symbol => $$"""{"symbol_name":"{{symbol.Name}}","symbol_level":{{symbol.Level}}}"""))}}]}""";

    private static string Cores(params (string Name, int Level)[] cores) =>
        $$"""{"character_hexa_core_equipment":[{{string.Join(",", cores.Select(core => $$"""{"hexa_core_name":"{{core.Name}}","hexa_core_level":{{core.Level}}}"""))}}]}""";

    [Fact]
    public async Task 여러_가지가_바뀐_날은_장비로_몰지_않고_심볼과_HEXA_를_가른다()
    {
        string[] boss17 = [Item("무기", "검", 17)], boss18 = [Item("무기", "검", 18)];
        var store = Open();
        async Task Levels(int day, string symbols, string cores, string stat = "{}")
        {
            await store.SaveRecordAsync(Stub.Utf8(symbols), CharacterResource.SymbolEquipment, "a", Day.AddDays(day));
            await store.SaveRecordAsync(Stub.Utf8(cores), CharacterResource.HexaMatrix, "a", Day.AddDays(day));
            await store.SaveRecordAsync(Stub.Utf8(stat), CharacterResource.HexaMatrixStat, "a", Day.AddDays(day));
        }
        static string Stat(int level) => $$"""{"character_hexa_stat_core":[{"slot_id":"0","main_stat_name":"보스 데미지","main_stat_level":{{level}}}]}""";
        await SaveDay(store, Day, 270, 1000, Body([boss17]));
        await Levels(0, Symbols(("어센틱심볼 : 세르니움", 5)), Cores(("오리진", 1)), Stat(3));
        // 장비와 레벨이 함께.
        await SaveDay(store, Day.AddDays(1), 271, 1100, Body([boss18]));
        await Levels(1, Symbols(("어센틱심볼 : 세르니움", 5)), Cores(("오리진", 1)), Stat(3));
        await SaveDay(store, Day.AddDays(2), 271, 1130, Body([boss18]));
        await Levels(2, Symbols(("어센틱심볼 : 세르니움", 6)), Cores(("오리진", 1)), Stat(3));
        await SaveDay(store, Day.AddDays(3), 271, 1170, Body([boss18]));
        await Levels(3, Symbols(("어센틱심볼 : 세르니움", 6)), Cores(("오리진", 2), ("마스터리", 1)), Stat(4));
        // 비어 온 날은 모두 없어진 것으로 보지 않는다.
        await SaveDay(store, Day.AddDays(4), 271, 1180, Body([boss18]));
        await Levels(4, """{"symbol":null}""", """{"character_hexa_core_equipment":null}""");

        var logs = await store.DayLogsAsync("a");
        logs.Reverse();
        Assert.Equal([PowerCause.Gear, PowerCause.Level], logs[1].Gain!.Causes);
        Assert.Equal([new LevelChange("어센틱심볼 : 세르니움", 5, 6)], logs[2].Symbols);
        Assert.Equal(
            [new LevelChange("마스터리", null, 1), new LevelChange("오리진", 1, 2), new LevelChange("HEXA 스탯 1 보스 데미지", 3, 4)],
            logs[3].Hexa.OrderBy(change => change.Name.StartsWith("HEXA")).ThenBy(change => change.Name, StringComparer.Ordinal));
        Assert.Empty(logs[4].Symbols);
        Assert.Empty(logs[4].Hexa);
        Assert.Equal(
            [
                new PowerShare(PowerCause.Symbol, 30, 1), new PowerShare(PowerCause.Hexa, 40, 1),
                new PowerShare(PowerCause.Mixed, 100, 1), new PowerShare(PowerCause.Other, 10, 1),
            ],
            PowerGainSummary.From(logs).Shares);
    }

    [Fact]
    public async Task 추가옵션과_특수_반지_레벨만_바뀌어도_장비가_바뀐_날이다()
    {
        static string Ring(string more) => $$"""{"item_equipment_slot":"반지1","item_name":"반지"{{more}}}""";
        static string Added(int str, int all, int level = 3) =>
            Ring($$""","item_add_option":{"str":"{{str}}","dex":"0","all_stat":"{{all}}","equipment_level_decrease":0},"special_ring_level":{{level}}""");
        var store = Open();
        string[] rings = [Added(0, 0), Added(30, 3), Added(30, 3, 4), Ring(""), Ring(""","item_add_option":null,"special_ring_level":null"""), Added(35, 3, 4)];
        foreach (var (index, ring) in rings.Index()) await SaveDay(store, Day.AddDays(index), 260, 1000 + index, Body([[ring]]));

        var logs = await store.DayLogsAsync("a");
        logs.Reverse();
        var (added, raised) = (Assert.Single(logs[1].Gain!.Gear), Assert.Single(logs[2].Gain!.Gear));
        Assert.Equal(PowerCause.Gear, logs[1].Gain!.Cause);
        Assert.Equal(("", "STR +30, 올스탯 +3%"), (added.Before!.Additional, added.After!.Additional));
        Assert.Equal((3, 4), (raised.Before!.SpecialRingLevel, raised.After!.SpecialRingLevel));
        // 받지 않은 날과는 견주지 않는다. 웹에 두었던 옛 기록에는 두 값이 없다.
        Assert.All(logs[3..], log => Assert.Empty(log.Gear));
    }

    [Fact]
    public async Task 전투력을_견준_기록과_달라진_스탯을_정한_차례로_낸다()
    {
        static string Stats(int power, params (string Name, string? Value)[] stats) =>
            $$"""{"final_stat":[{"stat_name":"전투력","stat_value":"{{power}}"}{{string.Concat(stats.Select(stat => $$""",{"stat_name":"{{stat.Name}}","stat_value":{{(stat.Value is null ? "null" : $"\"{stat.Value}\"")}}}"""))}}]}""";
        (int Preset, string Stat)[] days =
        [
            (1, Stats(1000, ("방어율 무시", "90.00"), ("보스 몬스터 데미지", "300.00"), ("STR", "40000"), ("MP", "1"), ("LUK", "500"), ("HP", null), ("INT", "많음"))),
            // 다른 프리셋의 값은 섞이지 않는다.
            (2, Stats(400, ("STR", "9"))),
            (1, Stats(1100, ("STR", "40500"), ("MP", "2"), ("LUK", "500"), ("방어율 무시", "89.5"), ("보스 몬스터 데미지", "300"), ("HP", "7"), ("INT", "4"))),
            // 스탯이 오지 않은 날과는 견주지 않는다.
            (1, Stats(1200)),
            // 함께 온 스탯이 없는 두 날도 그대로인 것이 아니라 모르는 것이다.
            (1, Stats(1300, ("STR", "1"))),
            (1, Stats(1400, ("DEX", "1"))),
            (1, Stats(1500, ("DEX", "1"))),
        ];
        var store = Open();
        foreach (var (index, day) in days.Index())
        {
            await SaveDay(store, Day.AddDays(index), 260, 0, Body([[Item("무기", "검")]], day.Preset));
            await store.SaveRecordAsync(Stub.Utf8(day.Stat), CharacterResource.Stat, "a", Day.AddDays(index));
        }
        var logs = await store.DayLogsAsync("a");
        logs.Reverse();
        Assert.Null(logs[1].Gain);
        Assert.Equal([new StatChange("STR", "", 40000, 40500), new StatChange("방어율 무시", "%", 90, 89.5m)], logs[2].Gain!.Stats);
        Assert.All(logs[3..6], log => Assert.Null(log.Gain!.Stats));
        Assert.Empty(logs[6].Gain!.Stats!);
        // 스탯만 달라진 것은 까닭으로 세지 않는다.
        Assert.Equal(PowerCause.Other, logs[2].Gain!.Cause);
    }

    /// <summary>명세의 이름으로 지어낸 값이다. 실제 응답은 보지 못했다.</summary>
    [Fact]
    public async Task 스펙트럼은_두_날_모두_있을_때만_견주고_모르는_모양이면_뺀다()
    {
        static string Symbol(string spectrum) => $$"""{"symbol":[{"symbol_name":"어센틱심볼 : 가","symbol_level":11{{spectrum}}}]}""";
        static string Spectrum(string list) => Symbol($$""","symbol_authentic_spectrum":{{list}}""");
        string[] days =
        [
            Symbol(""), Spectrum("null"), Spectrum("""[{"stat_name":"공격력","stat_level":2,"stat_value":"10"},{"stat_name":null,"stat_level":1},null]"""),
            Spectrum("""[{"stat_name":"공격력","stat_level":3,"stat_value":"15"},{"stat_name":"보스 데미지","stat_level":null}]"""),
            Spectrum("\"없음\""), Spectrum("""{"stat_name":"공격력"}"""),
        ];
        var store = Open();
        foreach (var (index, body) in days.Index())
        {
            await SaveDay(store, Day.AddDays(index), 270, 1000, Body([[Item("무기", "검")]]));
            await store.SaveRecordAsync(Stub.Utf8(body), CharacterResource.SymbolEquipment, "a", Day.AddDays(index));
        }
        var logs = await store.DayLogsAsync("a");
        logs.Reverse();
        Assert.Equal([new LevelChange("어센틱심볼 : 가 스펙트럼 공격력", 2, 3)], logs.SelectMany(log => log.Symbols));
    }

    /// <summary>웹은 저장소 없이 응답에서 바로 만든다. 같은 응답이면 같은 변화가 나와야 한다.</summary>
    [Fact]
    public async Task 저장소_없이_응답에서_만들어도_같다()
    {
        string[] old = [Item("무기", "검", 17, "유니크"), Item("모자", "모자")], current = [Item("무기", "검", 18, "레전드리"), Item("모자", "모자")];
        (string Level, string Power, string Gear, string? Symbols, string? Cores, string? Stat)[] days =
        [
            ("270", """1000"},{"stat_name":"STR","stat_value":"40000""", Body([old, old]), Symbols(("아케인심볼 : 가", 5)), Cores(("오리진", 1)), """{"character_hexa_stat_core_4":[{"slot_id":"0","main_stat_name":"보스 데미지","main_stat_level":3}]}"""),
            ("271", """1200"},{"stat_name":"STR","stat_value":"40100""", Body([current, old]), Symbols(("아케인심볼 : 가", 6)), Cores(("오리진", 2)), """{"character_hexa_stat_core_4":[{"slot_id":"0","main_stat_name":"보스 데미지","main_stat_level":4}]}"""),
            // 비어 온 날, 심볼·HEXA 를 받지 않은 날, 풀리지 않는 장비가 온 날.
            ("null", "", """{"preset_no":null}""", null, null, null),
            ("271", "900", Body([current, old], preset: 2), null, null, null),
            ("272", "950", """{"preset_no":2,"item_equipment_preset_1":[{"item_name":"검"}]}""", null, null, null),
            // 2번 프리셋의 앞 기록과 견주지만 두 날 모두 심볼·HEXA 를 받지 않았다.
            ("272", "960", Body([current, old], preset: 2), null, null, null),
        ];
        var store = Open();
        var states = new List<DayState>();
        var received = new HashSet<(string, GameDate)>();
        foreach (var (index, day) in days.Index())
        {
            var date = Day.AddDays(index);
            var basic = Stub.Utf8($$"""{"character_level":{{day.Level}},"character_exp_rate":"10.000"}""");
            var stat = Stub.Utf8($$"""{"final_stat":[{"stat_name":"전투력","stat_value":"{{day.Power}}"}]}""");
            await store.SaveRecordAsync(basic, CharacterResource.Basic, "a", date);
            await store.SaveRecordAsync(stat, CharacterResource.Stat, "a", date);
            await store.SaveRecordAsync(Stub.Utf8(day.Gear), CharacterResource.ItemEquipment, "a", date);
            async Task Receive<T>(string? body, CharacterResource<T> resource)
            {
                if (body is null) return;
                await store.SaveRecordAsync(Stub.Utf8(body), resource, "a", date);
                received.Add((resource.Name, date));
            }
            await Receive(day.Symbols, CharacterResource.SymbolEquipment);
            await Receive(day.Cores, CharacterResource.HexaMatrix);
            await Receive(day.Stat, CharacterResource.HexaMatrixStat);

            var (level, rate) = JsonReading.ParseOrDefault(basic, DaySummary.Level);
            var (preset, gear) = JsonReading.ParseOrDefault(Stub.Utf8(day.Gear), DaySummary.Gear);
            states.Add(new DayState(
                new DailyRecord(date, level, rate, JsonReading.ParseOrDefault(stat, DaySummary.CombatPower), preset), gear,
                JsonReading.ParseOrDefault(Stub.Utf8(day.Symbols ?? "{}"), LevelText.Symbols),
                JsonReading.ParseOrDefault(Stub.Utf8(day.Cores ?? "{}"), LevelText.Cores),
                JsonReading.ParseOrDefault(Stub.Utf8(day.Stat ?? "{}"), LevelText.Stats),
                JsonReading.ParseOrDefault(stat, StatText.Read)));
        }

        var logs = await store.DayLogsAsync("a");
        Assert.Equal(JsonSerializer.Serialize(logs), JsonSerializer.Serialize(DayLog.From(states, received)));
        Assert.Equal([true, false, false, false, false, false], logs.Select(log => log.MissesDetail));
        Assert.Equal((1, 1, 2), (logs[4].Gear.Count, logs[4].Symbols.Count, logs[4].Hexa.Count));
        Assert.Equal([new StatChange("STR", "", 40000, 40100)], logs[4].Gain!.Stats);

        // 더 받을 날도 저장소 없이 고를 수 있다. 이미 받은 것과 서버에 없는 날은 뺀다.
        List<DailyRecord> records = [.. states.Select(state => state.Record)];
        var second = Day.AddDays(1);
        List<PowerDetail> Details(HashSet<GameDate> absent, params (string, GameDate)[] saved) =>
            PowerDetail.From(records, second, Day.AddDays(4), absent, saved.ToHashSet());
        Assert.Equal(
            [new PowerDetail(second, true, true, true), new PowerDetail(Day, false, true, true)],
            Details([], (CharacterResource.SymbolEquipment.Name, Day)).TakeLast(2));
        Assert.DoesNotContain(second, Details([second]).Select(detail => detail.Date));
    }
}
