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
        // 프리셋을 바꾼 날은 견주지 않는다. 그 뒤로는 2번 프리셋끼리 견준다.
        await SaveDay(store, Day.AddDays(3), 261, 700, Body([boss18, hunt], preset: 2));
        await SaveDay(store, Day.AddDays(4), 261, 760, Body([boss18, hunt], preset: 2));
        // 적용하지 않은 프리셋의 장비만 바뀌었으면 장비 때문으로 보지 않는다.
        await SaveDay(store, Day.AddDays(5), 261, 750, Body([boss17, hunt], preset: 2));
        await SaveDay(store, Day.AddDays(6), 261, 900, Body([boss17, hunt2], preset: 2));

        var logs = await store.DayLogsAsync("a");
        var gains = logs.Select(PowerGain.From).Reverse().ToList();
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
        Assert.Equal((450, 350, 50, 50, 2), (summary.Total, summary.FromGear, summary.FromLevel, summary.FromOther, summary.GearDays));
        Assert.Equal([Day.AddDays(1), Day.AddDays(6)], summary.Largest.Select(gain => gain.Date));
    }
}
