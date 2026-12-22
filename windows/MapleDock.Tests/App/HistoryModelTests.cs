using MapleDock.App.Growth;
using MapleDock.App.History;
using MapleDock.Core.Models;
using MapleDock.Core.OpenApi;
using MapleDock.Core.Storage;

namespace MapleDock.Tests.App;

public class HistoryModelTests : StoreTests
{
    private static readonly GameDate First = GameDate.Parse("2026-10-01")!.Value;

    [Fact]
    public async Task 기록을_끊어_보이고_전투력_변화를_요약한다()
    {
        var store = Open();
        // 70일. 이틀에 한 번 전투력만 10 오른다.
        for (var day = 0; day < 70; day++)
        {
            var date = First.AddDays(day);
            await store.SaveRecordAsync(Stub.Utf8("""{"character_level":260,"character_exp_rate":"10.000"}"""), CharacterResource.Basic, "a", date);
            await store.SaveRecordAsync(
                Stub.Utf8($$"""{"final_stat":[{"stat_name":"전투력","stat_value":"{{1000 + day / 2 * 10}}"}]}"""), CharacterResource.Stat, "a", date);
            await store.SaveRecordAsync(
                Stub.Utf8("""{"preset_no":1,"item_equipment_preset_1":[{"item_equipment_slot":"무기","item_name":"검","starforce":"17"}]}"""),
                CharacterResource.ItemEquipment, "a", date);
        }
        var app = new TestApp(store, new MemoryKeyStore("dummy"), Server.Fixtures());
        using var model = new HistoryModel("a", store, new BackfillRunner(app.Access, store), _ => { });
        await model.LoadAsync();

        Assert.Equal(HistoryModel.PageSize, model.Rows?.Count);
        Assert.True(model.HasMore);
        Assert.Equal("이전 기록 더 보기 (10일 남음)", model.MoreText);
        Assert.Equal("기록 70일 중 달라진 날 34일", model.CountText);
        // 가장 최근 날은 오르지 않았고, 그 앞날은 올랐다.
        Assert.Null(model.Rows![0].PowerChange);
        Assert.StartsWith("+10 (+0.", model.Rows[1].PowerChange);
        Assert.Equal("장비 외 변화", model.Rows[1].CauseText);

        Assert.True(model.HasSummary);
        Assert.Equal(("+340", "0", "0", "+340"), (model.TotalText, model.GearText, model.LevelText, model.OtherText));
        Assert.Equal(3, model.Largest.Count);

        model.ShowMoreCommand.Execute(null);
        Assert.Equal(70, model.Rows.Count);
        Assert.False(model.HasMore);

        model.ChangedOnly = true;
        Assert.Equal(34, model.Rows.Count);
        Assert.All(model.Rows, row => Assert.True(row.HasChange));
        Assert.False(model.IsFilteredEmpty);
    }
}
