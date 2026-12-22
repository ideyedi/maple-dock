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
}
