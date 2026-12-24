using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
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
        Assert.Equal("그 밖의 변화", model.Rows[1].CauseText);

        Assert.Equal("+340", model.Summary?.TotalText);
        Assert.Equal([new PowerShareModel("그 밖 34일", "+340")], model.Summary!.Shares);
        // 달라진 날과 그 앞날의 심볼·HEXA 를 받지 않았다.
        Assert.StartsWith("68일은 심볼·HEXA 기록을 받지 않아", model.MissingText);
        Assert.Equal(3, model.Summary.Largest.Count);
        Assert.Null(model.Summary.SkippedText);

        model.ShowMoreCommand.Execute(null);
        Assert.Equal(70, model.Rows.Count);
        Assert.False(model.HasMore);

        model.ChangedOnly = true;
        Assert.Equal(34, model.Rows.Count);
        Assert.All(model.Rows, row => Assert.True(row.HasChange));
        Assert.False(model.IsFilteredEmpty);
    }
    [Fact]
    public async Task 프리셋이_바뀐_날은_견주지_않고_그_까닭을_적는다()
    {
        var store = Open();
        // 둘째 날은 같은 프리셋에서 오르고, 셋째 날은 프리셋을 바꿔 크게 달라진다.
        (int Preset, int Power)[] days = [(1, 1000), (1, 1100), (2, 5000)];
        for (var day = 0; day < days.Length; day++)
        {
            var date = First.AddDays(day);
            await store.SaveRecordAsync(Stub.Utf8("""{"character_level":260,"character_exp_rate":"10.000"}"""), CharacterResource.Basic, "a", date);
            await store.SaveRecordAsync(
                Stub.Utf8($$"""{"final_stat":[{"stat_name":"전투력","stat_value":"{{days[day].Power}}"}]}"""), CharacterResource.Stat, "a", date);
            await store.SaveRecordAsync(
                Stub.Utf8($$"""{"preset_no":{{days[day].Preset}},"item_equipment_preset_1":[{"item_equipment_slot":"무기","item_name":"검","starforce":"17"}]}"""),
                CharacterResource.ItemEquipment, "a", date);
        }
        var app = new TestApp(store, new MemoryKeyStore("dummy"), Server.Fixtures());
        using var model = new HistoryModel("a", store, new BackfillRunner(app.Access, store), _ => { });
        await model.LoadAsync();

        // 가장 최근 날이 프리셋을 바꾼 날이다. 숫자 대신 까닭이 나온다.
        Assert.Null(model.Rows![0].PowerChange);
        Assert.Equal("프리셋이 바뀌어 견주지 않음", model.Rows[0].CauseText);
        Assert.Equal("1 → 2", model.Rows[0].PresetChange);
        Assert.StartsWith("+100 ", model.Rows[1].PowerChange);

        // 합계에는 같은 프리셋끼리 견준 날만 들어가고, 빠진 날 수를 알린다.
        Assert.Equal("+100", model.Summary?.TotalText);
        Assert.Equal("프리셋이 바뀐 1일은 합계에 넣지 않았습니다.", model.Summary!.SkippedText);
    }

    [Fact]
    public async Task 기록이_없으면_성장_화면이_빈_안내를_보인다()
    {
        var store = Open();
        var app = new TestApp(store, new MemoryKeyStore("dummy"), Server.Fixtures());
        using var model = new GrowthModel("a", null, store, new BackfillRunner(app.Access, store), app.Access);
        Assert.False(model.IsEmpty);

        await model.LoadAsync();

        Assert.False(model.HasRecords);
        Assert.True(model.IsEmpty);
    }

    [Fact]
    public async Task 프리셋을_모르는_날은_프리셋이_바뀌었다고_하지_않는다()
    {
        var store = Open();
        for (var day = 0; day < 3; day++)
        {
            var date = First.AddDays(day);
            await store.SaveRecordAsync(Stub.Utf8("""{"character_level":260,"character_exp_rate":"10.000"}"""), CharacterResource.Basic, "a", date);
            await store.SaveRecordAsync(
                Stub.Utf8($$"""{"final_stat":[{"stat_name":"전투력","stat_value":"{{1000 + day * 100}}"}]}"""), CharacterResource.Stat, "a", date);
            // 둘째 날은 장비 응답이 없어 프리셋을 모른다.
            if (day == 1) continue;
            await store.SaveRecordAsync(
                Stub.Utf8("""{"preset_no":1,"item_equipment_preset_1":[{"item_equipment_slot":"무기","item_name":"검","starforce":"17"}]}"""),
                CharacterResource.ItemEquipment, "a", date);
        }
        var app = new TestApp(store, new MemoryKeyStore("dummy"), Server.Fixtures());
        using var model = new HistoryModel("a", store, new BackfillRunner(app.Access, store), _ => { });
        await model.LoadAsync();

        Assert.All(model.Rows!, row => Assert.Null(row.CauseText));
        Assert.Null(model.Summary?.SkippedText);
    }

    [Fact]
    public async Task 기록을_읽지_못하면_없다고_하지_않고_오류만_보인다()
    {
        var store = Open();
        var app = new TestApp(store, new MemoryKeyStore("dummy"), Server.Fixtures());
        using var model = new GrowthModel("a", null, store, new BackfillRunner(app.Access, store), app.Access);
        store.Dispose();

        await model.LoadAsync();

        Assert.NotNull(model.Error);
        Assert.False(model.IsEmpty);
    }

    [AvaloniaTheory]
    [InlineData(1100, 0)]
    [InlineData(388, 1)]
    public async Task 바뀐_장비의_이름은_좁으면_아랫줄에_쓴다(double width, int row)
    {
        var store = Open();
        for (var day = 0; day < 2; day++)
        {
            var date = First.AddDays(day);
            await store.SaveRecordAsync(Stub.Utf8("""{"character_level":260,"character_exp_rate":"10.000"}"""), CharacterResource.Basic, "a", date);
            await store.SaveRecordAsync(
                Stub.Utf8($$"""{"final_stat":[{"stat_name":"전투력","stat_value":"{{100000000 + day * 12345678}}"}]}"""), CharacterResource.Stat, "a", date);
            await store.SaveRecordAsync(
                Stub.Utf8($$"""{"preset_no":1,"item_equipment_preset_1":[{"item_equipment_slot":"무기","item_name":"이름이 긴 시험용 무기","starforce":"{{17 + day}}"}]}"""),
                CharacterResource.ItemEquipment, "a", date);
        }
        var app = new TestApp(store, new MemoryKeyStore("dummy"), Server.Fixtures());
        using var model = new HistoryModel("a", store, new BackfillRunner(app.Access, store), _ => { });
        await model.LoadAsync();
        var window = new Window { Width = width, Height = 900, Content = new HistoryView { DataContext = model } };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        var gear = window.GetVisualDescendants().OfType<StackPanel>().Single(panel => panel.Classes.Contains("gear"));
        Assert.Equal(row, Grid.GetRow(gear));
        Assert.True(gear.Bounds.Width > 250, $"이름 폭 {gear.Bounds.Width}");
        window.Close();
    }
}
