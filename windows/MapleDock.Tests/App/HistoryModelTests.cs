using System.ComponentModel;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using MapleDock.App.Growth;
using MapleDock.App.History;
using MapleDock.App.Shared;
using MapleDock.Core.Models;
using MapleDock.Core.OpenApi;
using MapleDock.Core.Storage;

namespace MapleDock.Tests.App;

public class HistoryModelTests : StoreTests
{
    private static readonly GameDate First = GameDate.Parse("2026-10-01")!.Value;

    [Fact]
    public async Task 레벨을_모르는_날은_달라진_날로_세지_않는다()
    {
        var store = Open();
        foreach (var (day, level) in new[] { "260", "null", "260", "261" }.Index())
        {
            await store.SaveRecordAsync(Stub.Utf8($$"""{"character_level":{{level}},"character_exp_rate":null}"""), CharacterResource.Basic, "a", First.AddDays(day));
        }
        var app = new TestApp(store, new MemoryKeyStore("dummy"), Server.Fixtures());
        using var model = new HistoryModel("a", store, new BackfillRunner(app.Access, store), _ => { });
        await model.LoadAsync();
        // 바로 앞의 레벨을 모르는 셋째 날도 달라졌다고 하지 않는다.
        Assert.Equal([true, false, false, false], model.Rows!.Select(row => row.HasChange));
    }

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

        var total = Assert.Single(model.Summary!.Totals);
        Assert.Equal(("합계", "+340"), (total.Caption, total.TotalText));
        Assert.Equal([new PowerShareModel("그 밖 34일", "+340")], total.Shares);
        Assert.False(model.Presets.HasChoice);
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
    public async Task 달라진_기록이_없으면_다시_열어도_줄을_새로_만들지_않는다()
    {
        var store = Open();
        await Save(store, 260, (1, 1000), (1, 1100));
        var app = new TestApp(store, new MemoryKeyStore("dummy"), Server.Fixtures());
        using var model = new HistoryModel("a", store, new BackfillRunner(app.Access, store), _ => { });
        await model.LoadAsync();
        var rows = model.Rows;
        Assert.StartsWith("2일은 심볼·HEXA 기록을", model.MissingText);
        await model.LoadAsync();
        Assert.Same(rows, model.Rows);

        // 다른 캐릭터를 채우는 동안에도 그대로다. 새로 만들면 펼쳐 둔 것이 접힌다.
        await store.SaveRecordAsync(Stub.Utf8("{}"), CharacterResource.Basic, "b", First);
        await store.MarkAbsentAsync("b", First, GameDate.Containing(DateTimeOffset.UtcNow));
        await model.LoadAsync();
        Assert.Same(rows, model.Rows);

        await store.SaveRecordAsync(Stub.Utf8("{}"), CharacterResource.Basic, "a", First.AddDays(2));
        await model.LoadAsync();
        Assert.Equal(3, model.Rows?.Count);

        // 없는 날로 적으면 심볼·HEXA 를 채울 날이 줄어든다.
        await store.MarkAbsentAsync("a", First, GameDate.Containing(DateTimeOffset.UtcNow));
        await model.LoadAsync();
        Assert.StartsWith("1일은 심볼·HEXA 기록을", model.MissingText);
    }

    [Fact]
    public async Task 읽는_사이에_쓴_기록은_다시_열면_보인다()
    {
        var store = Open();
        var app = new TestApp(store, new MemoryKeyStore("dummy"), Server.Fixtures());
        using var model = new HistoryModel("a", store, new BackfillRunner(app.Access, store), _ => { });
        for (var day = 0; day < HistoryModel.PageSize; day++)
        {
            var loading = model.LoadAsync();
            await store.SaveRecordAsync(Stub.Utf8("{}"), CharacterResource.Basic, "a", First.AddDays(day));
            await loading;
            await model.LoadAsync();
            Assert.Equal(day + 1, model.Rows?.Count);
        }
    }

    [Fact]
    public async Task 없는_날로_믿는_기간이_지나면_쓴_것이_없어도_다시_읽는다()
    {
        var store = Open();
        await Save(store, 260, (1, 1000), (1, 1100));
        var today = First.AddDays(10);
        await store.MarkAbsentAsync("a", First, today);
        var app = new TestApp(store, new MemoryKeyStore("dummy"), Server.Fixtures());
        using var model = new HistoryModel("a", store, new BackfillRunner(app.Access, store), _ => { });
        await model.LoadAsync(today.AddDays(29).Start);
        Assert.StartsWith("1일은 심볼·HEXA 기록을", model.MissingText);
        await model.LoadAsync(today.AddDays(30).Start);
        Assert.StartsWith("2일은 심볼·HEXA 기록을", model.MissingText);
    }

    /// <summary>하루에 하나씩. 프리셋이 null 이면 장비 응답이 없는 날이다. 2번 프리셋의 무기는 셋째 날에 바뀐다.</summary>
    private static async Task Save(SnapshotStore store, int level, params (int? Preset, int Power)[] days)
    {
        foreach (var (index, day) in days.Index())
        {
            var date = First.AddDays(index);
            await store.SaveRecordAsync(Stub.Utf8($$"""{"character_level":{{level}},"character_exp_rate":"10.000"}"""), CharacterResource.Basic, "a", date);
            await store.SaveRecordAsync(
                Stub.Utf8($$"""{"final_stat":[{"stat_name":"전투력","stat_value":"{{day.Power}}"}]}"""), CharacterResource.Stat, "a", date);
            if (day.Preset is not { } preset) continue;
            string Gear(string name, int star) => $$"""[{"item_equipment_slot":"무기","item_name":"{{name}}","starforce":"{{star}}"}]""";
            await store.SaveRecordAsync(
                Stub.Utf8($$"""{"preset_no":{{preset}},"item_equipment_preset_1":{{Gear("검", 17)}},"item_equipment_preset_2":{{Gear("사냥 검", index < 2 ? 5 : 6)}}}"""),
                CharacterResource.ItemEquipment, "a", date);
        }
    }

    [Fact]
    public async Task 전투력은_같은_프리셋끼리만_견주고_요약을_프리셋마다_적는다()
    {
        var store = Open();
        await Save(store, 260, (1, 1000), (1, 1100), (1, 1150), (2, 5000), (2, 5200), (1, 1300));
        var app = new TestApp(store, new MemoryKeyStore("dummy"), Server.Fixtures());
        using var model = new HistoryModel("a", store, new BackfillRunner(app.Access, store), _ => { });
        await model.LoadAsync();

        // 돌아온 날은 앞의 1번과 견주고, 어느 날과 견주었는지 적는다.
        var back = model.Rows![0];
        Assert.Equal(("2 → 1", "+150 (+13.0%)", "전투력은 26.10.3 기록과 비교"), (back.PresetChange, back.PowerChange, back.GapText));
        // 2번의 첫 기록은 숫자 대신 까닭이 나온다.
        var switched = model.Rows[2];
        Assert.Equal((null, "프리셋 2의 첫 기록", "1 → 2"), (switched.PowerChange, switched.CauseText, switched.PresetChange));

        Assert.Equal(["전체", "프리셋 1", "프리셋 2"], model.Presets.Tabs.Select(tab => tab.Title));
        Assert.Equal([("프리셋 1 합계", "+300"), ("프리셋 2 합계", "+200")], model.Summary!.Totals.Select(total => (total.Caption, total.TotalText)));
        Assert.Equal(["프리셋 2 · 그 밖의 변화", "프리셋 1 · 그 밖의 변화", "프리셋 1 · 그 밖의 변화"], model.Summary.Largest.Select(gain => gain.CauseText));
        Assert.StartsWith("바로 앞이 아닌 기록과 견준 1일은", model.Summary.SkippedText);
        Assert.StartsWith("5일은 심볼·HEXA 기록을", model.MissingText);

        model.Presets.SelectCommand.Execute(2);
        Assert.Equal(["전체", "프리셋 1", "프리셋 2"], model.Presets.Tabs.Select(tab => tab.Title));
        Assert.Equal([First.AddDays(4), First.AddDays(3), First.AddDays(2)], model.Rows.Select(row => row.Date));
        // 적용하지 않은 날은 그 프리셋의 장비가 바뀐 것만 보이고 전투력은 비운다.
        Assert.Equal(("-", "프리셋 1 적용 중", "사냥 검 ★5 → ★6"), (model.Rows[2].PowerText, model.Rows[2].CauseText, Assert.Single(model.Rows[2].Changes).Title));
        Assert.Equal([("합계", "+200")], model.Summary!.Totals.Select(total => (total.Caption, total.TotalText)));
        Assert.Equal("26.10.4 ~ 26.10.5", model.Summary.PeriodText);
        Assert.Equal("그 밖의 변화", Assert.Single(model.Summary.Largest).CauseText);
        Assert.Null(model.Summary.SkippedText);
        Assert.StartsWith("2일은 심볼·HEXA 기록을", model.MissingText);

        model.Presets.SelectCommand.Execute(null);
        Assert.Equal(6, model.Rows.Count);
    }

    /// <param name="first">첫날에 받은 심볼·HEXA. 돌아온 날은 늘 다 받는다.</param>
    [Theory]
    [InlineData(199, "", null)]
    [InlineData(200, "", 1)]
    [InlineData(259, "심볼", null)]
    [InlineData(260, "심볼", 1)]
    [InlineData(270, "심볼 HEXA", 1)]
    // HEXA 스탯은 받았지만 비어 있다. 받지 않은 것으로 세지 않는다.
    [InlineData(270, "심볼 HEXA 스탯", null)]
    public async Task 돌아온_날은_심볼과_HEXA_를_받지_않은_것만_센다(int level, string first, int? skipped)
    {
        var store = Open();
        await Save(store, level, (1, 1000), (2, 5000), (1, 1100));
        foreach (var (day, received) in new[] { (0, first), (2, "심볼 HEXA 스탯") })
        {
            async Task Receive<T>(string name, CharacterResource<T> resource, string body)
            {
                if (received.Split(' ').Contains(name)) await store.SaveRecordAsync(Stub.Utf8(body), resource, "a", First.AddDays(day));
            }
            await Receive("심볼", CharacterResource.SymbolEquipment, $$"""{"symbol":[{"symbol_name":"아케인심볼 : 가","symbol_level":{{5 + day}}}]}""");
            await Receive("HEXA", CharacterResource.HexaMatrix, """{"character_hexa_core_equipment":[{"hexa_core_name":"오리진","hexa_core_level":1}]}""");
            await Receive("스탯", CharacterResource.HexaMatrixStat, "{}");
        }
        var app = new TestApp(store, new MemoryKeyStore("dummy"), Server.Fixtures());
        using var model = new HistoryModel("a", store, new BackfillRunner(app.Access, store), _ => { });
        await model.LoadAsync();

        Assert.Equal(first.Contains("심볼") ? "심볼" : "그 밖의 변화", model.Rows![0].CauseText);
        Assert.Equal(
            skipped is null ? null : $"바로 앞이 아닌 기록과 견준 {skipped}일은 심볼·HEXA 기록을 받지 않아 원인에서 빠졌을 수 있습니다.",
            model.Summary!.SkippedText);
    }

    [Fact]
    public async Task 성장은_전투력만_프리셋마다_나눈다()
    {
        var store = Open();
        await Save(store, 260, (1, 1000), (2, 5000), (null, 7000), (1, 1300), (1, 1200));
        var app = new TestApp(store, new MemoryKeyStore("dummy"), Server.Fixtures());
        using var model = new GrowthModel("a", null, store, new BackfillRunner(app.Access, store), app.Access);
        await model.LoadAsync();
        await model.SelectRangeCommand.ExecuteAsync(HistoryRange.All);

        Assert.Equal(
            [
                new PresetPowerText(1, "프리셋 1", "1000 → 1200 (최고\u00a01300)"),
                new PresetPowerText(2, "프리셋 2", "5000 → 5000 (최고\u00a05000)"),
                new PresetPowerText(null, "프리셋 모름", "1일"),
            ],
            model.PowerSummary);
        Assert.Equal(5, model.PowerRecords.Count);

        var level = model.LevelSummary;
        model.Presets.SelectCommand.Execute(1);
        Assert.Equal([new PresetPowerText(1, "프리셋 1", "1000 → 1200 (최고\u00a01300)")], model.PowerSummary);
        Assert.Equal(3, model.PowerRecords.Count);
        // 레벨과 하루 성장량은 그대로다.
        Assert.Equal((5, 4, level), (model.Records.Count, model.Growth.Count, model.LevelSummary));
    }

    [Fact]
    public void 고른_프리셋의_기록이_없어지면_전체로_돌아간다()
    {
        var changes = 0;
        var choice = new PresetChoice(() => changes++);
        choice.Update([1, 3]);
        choice.SelectCommand.Execute(3);
        choice.Update([1, 2, 3]);
        Assert.Equal((3, 1), (choice.Selected, changes));
        choice.Update([1, 2]);
        Assert.Null(choice.Selected);
        Assert.True(choice.Tabs[0].IsSelected);
        choice.Update([]);
        Assert.False(choice.HasChoice);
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
    public async Task 성장의_기간을_잇달아_바꿔도_고른_기간의_계획을_보인다()
    {
        var store = Open();
        await Save(store, 260, (1, 1000), (1, 1100));
        var app = new TestApp(store, new MemoryKeyStore("dummy"), Server.Fixtures());
        using var model = new GrowthModel("a", null, store, new BackfillRunner(app.Access, store), app.Access);
        await model.LoadAsync();
        // 읽는 차례는 정할 수 없어 되풀이한다. 견주지 않으면 다섯 번에 한 번꼴로 앞 기간의 계획이 남았다.
        for (var i = 0; i < 100; i++)
        {
            await Task.WhenAll(model.SelectRangeCommand.ExecuteAsync(HistoryRange.Year), model.SelectRangeCommand.ExecuteAsync(HistoryRange.Month));
            Assert.Equal(HistoryRange.Month.FirstDay(model.Plan!.Last, GameDate.FirstRecorded), model.Plan.First);
            await model.SelectRangeCommand.ExecuteAsync(HistoryRange.Quarter);
        }
    }

    [Fact]
    public async Task 다른_캐릭터를_채우는_동안에도_채우기를_누르라고_하지_않는다()
    {
        using var answer = new ManualResetEventSlim();
        var store = Open();
        var app = new TestApp(store, new MemoryKeyStore("dummy"), new StubTransport(address =>
        {
            Assert.True(answer.Wait(Limit, Cancellation));
            return Server.Answer(address);
        }));
        await app.Access.LoadAsync();
        var runner = new BackfillRunner(app.Access, store);
        using var model = new GrowthModel("a", null, store, runner, app.Access);
        await model.LoadAsync();
        Assert.True(model.IsEmpty);
        _ = runner.Start(model.Plan!, "b");
        Assert.Equal((false, true), (model.IsEmpty, model.IsBackfillingOther));
        runner.Stop();
        answer.Set();
        await Until(() => model.IsEmpty);
        Assert.Equal((true, true), (model.IsEmpty, model.ShowsStartButton));
    }

    [Fact]
    public async Task 프리셋을_모르는_날은_견주지_않고_건너뛴다()
    {
        var store = Open();
        await Save(store, 260, (1, 1000), (null, 1100), (1, 1200));
        var app = new TestApp(store, new MemoryKeyStore("dummy"), Server.Fixtures());
        using var model = new HistoryModel("a", store, new BackfillRunner(app.Access, store), _ => { });
        await model.LoadAsync();

        Assert.Equal((null, null), (model.Rows![1].PowerChange, model.Rows[1].CauseText));
        Assert.Equal(("+200 (+20.0%)", "전투력은 26.10.1 기록과 비교"), (model.Rows[0].PowerChange, model.Rows[0].GapText));
        Assert.False(model.Presets.HasChoice);
    }

    /// <summary>지금 조회할 수 있는 가장 최근 날과, 그날이 어제인 때.</summary>
    private static (GameDate Last, DateTimeOffset Now) Latest()
    {
        var last = GameDate.LatestRecorded(DateTimeOffset.UtcNow);
        return (last, last.AddDays(1).Start.AddHours(12));
    }

    /// <summary>하루치 기록. 날짜마다 전투력이 다르다.</summary>
    private static (int, string) Day(Uri address) => (200, address.Resource() switch
    {
        "basic" => """{"character_level":270,"character_exp_rate":"10.000"}""",
        "stat" => $$"""{"final_stat":[{"stat_name":"전투력","stat_value":"{{address.Query("date")!.Replace("-", "")}}"}]}""",
        "item-equipment" => """{"preset_no":1,"item_equipment":[]}""",
        _ => "{}",
    });

    /// <summary>심볼·HEXA 를 받지 않은 기록.</summary>
    private static async Task Fill(SnapshotStore store, params GameDate[] days)
    {
        var loader = Loader(new StubTransport(Day), store);
        foreach (var day in days)
        {
            await loader.LoadRecordAsync(CharacterResource.Basic, "a", day, cancellation: Cancellation);
            await loader.LoadRecordAsync(CharacterResource.Stat, "a", day, cancellation: Cancellation);
            await loader.LoadRecordAsync(CharacterResource.ItemEquipment, "a", day, cancellation: Cancellation);
        }
    }

    [Fact]
    public async Task 가장_최근_날이_빠졌으면_그_하루와_견줄_앞_기록까지만_받는다()
    {
        var store = Open();
        var (last, now) = Latest();
        // 앞 기록이 바로 앞날이 아니고, 더 앞의 날에도 받지 않은 것이 남아 있다.
        await Fill(store, last.AddDays(-9), last.AddDays(-6), last.AddDays(-3));
        var server = new StubTransport(Day);
        var app = new TestApp(store, new MemoryKeyStore("dummy"), server);
        await app.Access.LoadAsync();
        using var model = new HistoryModel("a", store, new BackfillRunner(app.Access, store), _ => { });
        await model.LoadAsync(now);
        Assert.Equal(("어제 기록이 없습니다", "어제 기록 받기 · 호출 3건 이상", true), (model.LackingText, model.ReceiveText, model.ReceiveCommand.CanExecute(null)));
        Assert.Empty(server.Requests);

        await model.ReceiveCommand.ExecuteAsync(null);
        Assert.Equal(
            [
                $"{last} basic", $"{last} stat", $"{last} item-equipment", $"{last} symbol-equipment", $"{last} hexamatrix", $"{last} hexamatrix-stat",
                $"{last.AddDays(-3)} symbol-equipment", $"{last.AddDays(-3)} hexamatrix", $"{last.AddDays(-3)} hexamatrix-stat",
            ],
            server.Requests.Select(request => $"{request.Address.Query("date")} {request.Address.Resource()}"));
        Assert.Equal((null, last, false), (model.LackingText, model.Rows![0].Date, model.ReceiveCommand.CanExecute(null)));
    }

    [Fact]
    public async Task 두_시_전에는_그저께를_날짜로_적고_두_시가_되면_어제로_바꾼다()
    {
        var store = Open();
        await Fill(store, First);
        var app = new TestApp(store, new MemoryKeyStore("dummy"), Server.Fixtures());
        using var model = new HistoryModel("a", store, new BackfillRunner(app.Access, store), _ => { });
        var two = First.AddDays(3).Start.AddHours(2);
        await model.LoadAsync(two.AddMinutes(-1));
        Assert.Equal(("2026년 10월 2일 (금) 기록이 없습니다", "2026년 10월 2일 (금) 기록 받기 · 호출 3건 이상"), (model.LackingText, model.ReceiveText));
        // 키가 없으면 받을 수 없다.
        Assert.False(model.ReceiveCommand.CanExecute(null));
        await model.LoadAsync(two);
        Assert.Equal("어제 기록이 없습니다", model.LackingText);
    }

    [Fact]
    public async Task 가장_최근_날이_빠지지_않았거나_기록이_없으면_알리지_않는다()
    {
        var store = Open();
        var app = new TestApp(store, new MemoryKeyStore("dummy"), Server.Fixtures());
        using var model = new HistoryModel("a", store, new BackfillRunner(app.Access, store), _ => { });
        var now = First.AddDays(3).Start.AddHours(12);
        await model.LoadAsync(now);
        Assert.Equal((true, null), (model.IsEmpty, model.LackingText));

        // 앞의 날만 비었다.
        await Fill(store, First, First.AddDays(2));
        await model.LoadAsync(now);
        Assert.Null(model.LackingText);

        // 서버에 기록이 없는 날로 적어 두었다.
        await store.MarkAbsentAsync("a", First.AddDays(3), First.AddDays(4));
        await model.LoadAsync(now.AddDays(1));
        Assert.Null(model.LackingText);
        await model.LoadAsync(now.AddDays(2));
        Assert.Equal("어제 기록이 없습니다", model.LackingText);
    }

    [AvaloniaTheory]
    [InlineData("OPENAPI00009", 1000, "아직 서버에 기록이 없습니다. 잠시 뒤 다시 받아 주세요.")]
    [InlineData("OPENAPI00010", 1000, "넥슨 점검 중입니다.")]
    [InlineData("OPENAPI00010", 0, "새로고침에 쓸 몫을 남기고 오늘의 호출을 다 썼습니다. 내일 다시 받을 수 있습니다.")]
    public async Task 하루를_받지_못하면_까닭을_적고_다시_받을_수_있다(string code, int perDay, string text)
    {
        var store = Open();
        var (last, now) = Latest();
        await Fill(store, last.AddDays(-1));
        var app = new TestApp(store, new MemoryKeyStore("dummy"), new StubTransport(400, Stub.Error(code)));
        app.Access.Apply(new CallLimits(1000, perDay));
        await app.Access.LoadAsync();
        var runner = new BackfillRunner(app.Access, store);
        using var model = new HistoryModel("a", store, runner, _ => { });
        using var other = new HistoryModel("b", store, runner, _ => { });
        using var growth = new GrowthModel("a", null, store, runner, app.Access);
        await growth.LoadAsync();
        await model.LoadAsync(now);
        await model.ReceiveCommand.ExecuteAsync(null);
        Assert.Equal((text, true), (model.LackingText, model.ReceiveCommand.CanExecute(null)));
        Assert.Null(other.LackingText);
        await growth.LoadAsync();
        Assert.Null(growth.Notice);
        // 까닭은 앞의 키로 받다가 난 것이라 키를 바꾸면 지운다.
        await app.Access.SaveAsync(ApiKey.Parse("other")!);
        Assert.Null(runner.Notice);
        Assert.EndsWith(" 기록이 없습니다", model.LackingText);
    }

    [AvaloniaFact]
    public async Task 받는_중에_키를_지우면_늦게_온_것을_저장하지_않고_이어서_받으라고_하지_않는다()
    {
        using var asked = new ManualResetEventSlim();
        using var answer = new ManualResetEventSlim();
        var store = Open();
        var (last, now) = Latest();
        await Fill(store, last.AddDays(-1));
        var app = new TestApp(store, new MemoryKeyStore("dummy"), new StubTransport(address =>
        {
            if (address.Resource() == "stat")
            {
                asked.Set();
                Assert.True(answer.Wait(Limit, Cancellation));
            }
            return Day(address);
        }));
        await app.Access.LoadAsync();
        var runner = new BackfillRunner(app.Access, store);
        using var model = new HistoryModel("a", store, runner, _ => { });
        await model.LoadAsync(now);
        var receiving = model.ReceiveCommand.ExecuteAsync(null);
        Assert.Equal(("기록을 받는 중입니다", false), (model.LackingText, model.ReceiveCommand.CanExecute(null)));
        Assert.True(await Task.Run(() => asked.Wait(Limit, Cancellation), Cancellation));
        await app.Access.DeleteKeyAsync();
        answer.Set();
        await receiving;

        // 먼저 온 기본 정보만 남아 있다.
        Assert.Equal((null, 2), (runner.Notice, (await store.BackfillPlanAsync("a", last, last)).CallCount));
        Assert.EndsWith(" 기록을 다 받지 못했습니다", model.LackingText);
        Assert.False(model.ReceiveCommand.CanExecute(null));
    }

    [AvaloniaFact]
    public async Task 받는_중에_다른_캐릭터를_열면_그쪽에는_받는_중이라고_하지_않고_받은_것은_제_캐릭터에_남는다()
    {
        using var answer = new ManualResetEventSlim();
        var store = Open();
        var (last, now) = Latest();
        await Fill(store, last.AddDays(-1));
        await store.SaveRecordAsync(Stub.Utf8("{}"), CharacterResource.Basic, "b", last.AddDays(-1));
        var app = new TestApp(store, new MemoryKeyStore("dummy"), new StubTransport(address =>
        {
            Assert.True(answer.Wait(Limit, Cancellation));
            return Day(address);
        }));
        await app.Access.LoadAsync();
        var runner = new BackfillRunner(app.Access, store);
        var first = new HistoryModel("a", store, runner, _ => { });
        await first.LoadAsync(now);
        var receiving = first.ReceiveCommand.ExecuteAsync(null);
        first.Dispose();
        using var model = new HistoryModel("b", store, runner, _ => { });
        await model.LoadAsync(now);
        Assert.Equal(("다른 기록을 채우는 중입니다", false), (model.LackingText, model.ReceiveCommand.CanExecute(null)));
        answer.Set();
        await receiving;
        // 02:00 전에는 마지막 기록 날짜가 어제가 아니다.
        await Until(() => model.LackingText?.EndsWith(" 기록이 없습니다", StringComparison.Ordinal) == true);
        Assert.True(model.ReceiveCommand.CanExecute(null));
        Assert.Equal((0, 3), ((await store.BackfillPlanAsync("a", last, last)).Days.Count, (await store.BackfillPlanAsync("b", last, last)).CallCount));
    }

    /// <summary>하루치 스탯과 장비 하나를 넣는다.</summary>
    private static async Task SaveStats(SnapshotStore store, int day, int? preset, int power, string stats, string gear = "")
    {
        await store.SaveRecordAsync(Stub.Utf8($$"""{"final_stat":[{"stat_name":"전투력","stat_value":"{{power}}"}{{stats}}]}"""), CharacterResource.Stat, "a", First.AddDays(day));
        await store.SaveRecordAsync(
            Stub.Utf8($$"""{"preset_no":{{preset?.ToString() ?? "null"}},"item_equipment_preset_1":[{"item_equipment_slot":"반지1","item_name":"반지"{{gear}}}]}"""),
            CharacterResource.ItemEquipment, "a", First.AddDays(day));
    }

    private static string Stat(string name, string value) => $$""",{"stat_name":"{{name}}","stat_value":"{{value}}"}""";

    [Fact]
    public async Task 달라진_스탯과_추가옵션을_적고_견주지_못하면_까닭을_적는다()
    {
        var store = Open();
        await SaveStats(store, 0, 1, 1000, Stat("STR", "40000") + Stat("HP", "1234567") + Stat("데미지", "50.00") + Stat("재사용 대기시간 감소 (초)", "1"),
            ""","item_add_option":{"str":"0"},"special_ring_level":3""");
        await SaveStats(store, 1, 1, 1100, Stat("데미지", "47.50") + Stat("재사용 대기시간 감소 (초)", "3") + Stat("HP", "1244567") + Stat("STR", "40500"),
            ""","item_add_option":{"str":"30","all_stat":"3"},"special_ring_level":4""");
        await SaveStats(store, 2, 2, 400, Stat("STR", "9"));
        await SaveStats(store, 3, null, 500, Stat("STR", "9"));
        // 돌아온 날. 전투력만 달라지고 견준 스탯은 그대로다.
        await SaveStats(store, 4, 1, 1150, Stat("STR", "40500"));
        await SaveStats(store, 5, 1, 1160, "");
        var app = new TestApp(store, new MemoryKeyStore("dummy"), Server.Fixtures());
        using var model = new HistoryModel("a", store, new BackfillRunner(app.Access, store), _ => { });
        await model.LoadAsync();

        var changed = model.Rows![4];
        Assert.Equal("달라진 스탯 4개", changed.StatsTitle);
        Assert.Equal(
            [
                new StatLineModel("STR", "40,000 → 40,500", "+500", 1), new StatLineModel("HP", "123만 4567 → 124만 4567", "+10,000", 1),
                new StatLineModel("데미지", "50% → 47.5%", "-2.5%p", -1), new StatLineModel("재사용 대기시간 감소", "1초 → 3초", "+2초", 1),
            ],
            changed.Stats);
        Assert.Equal(["추가옵션 없음 → STR +30, 올스탯 +3%", "특수 반지 레벨 3 → 4"], Assert.Single(changed.Changes).Details);
        Assert.Equal(("반지", "전투력 +100"), (changed.Changes[0].Title, changed.Changes[0].PowerText));

        Assert.Equal(
            [null, "견준 스탯은 그대로입니다.", "프리셋을 몰라 스탯을 견주지 않았습니다.", "앞 기록과 프리셋이 달라 스탯을 견주지 않았습니다.", null, null],
            model.Rows.Select(row => row.NoStatsText));
        Assert.Equal("26.10.2 기록과 비교", model.Rows[1].GapText?.Replace("전투력과 스탯은 ", ""));
        Assert.Equal([4], model.Rows.Index().Where(row => row.Item.HasStats).Select(row => row.Index));
    }

    [Fact]
    public async Task 요약을_다시_만드는_동안_기록을_정리하는_중이라고_알린다()
    {
        await Save(Open(), 260, (1, 1000), (1, 1100));
        using (var old = new SqliteDatabase(File)) old.Execute("PRAGMA user_version = 4");
        var store = Open();
        var app = new TestApp(store, new MemoryKeyStore("dummy"), Server.Fixtures());
        using var history = new HistoryModel("a", store, new BackfillRunner(app.Access, store), _ => { });
        using var growth = new GrowthModel("a", null, store, new BackfillRunner(app.Access, store), app.Access);
        var shown = new List<(string Screen, bool IsRebuilding, bool IsEmpty, bool HasContent)>();
        history.PropertyChanged += (_, change) => Note(change, "기록", history.IsRebuilding, history.IsEmpty, history.HasRows);
        growth.PropertyChanged += (_, change) => Note(change, "성장", growth.IsRebuilding, growth.IsEmpty, growth.HasRecords);
        await history.LoadAsync();
        // 기록을 열며 다 만들었으므로, 성장을 열기 전에 다시 만들 것으로 적는다.
        using (var old = new SqliteDatabase(File)) old.Execute("INSERT INTO summary_pending VALUES ('record', 'a', '')");
        await growth.LoadAsync();
        await growth.SelectRangeCommand.ExecuteAsync(HistoryRange.All);

        Assert.Equal([("기록", true, false, false), ("기록", false, false, true), ("성장", true, false, false), ("성장", false, false, false)], shown);
        Assert.Equal((2, 2), (history.Rows!.Count, growth.Records.Count));

        // 다 만든 뒤에는 다시 열어도 알리지 않는다.
        await history.LoadAsync();
        await growth.LoadAsync();
        Assert.Equal(4, shown.Count);

        void Note(PropertyChangedEventArgs change, string screen, bool isRebuilding, bool isEmpty, bool hasContent)
        {
            if (change.PropertyName == nameof(HistoryModel.IsRebuilding)) shown.Add((screen, isRebuilding, isEmpty, hasContent));
        }
    }

    [AvaloniaFact]
    public async Task 스탯은_접어_두고_누르면_펼치며_줄을_더_보여도_남는다()
    {
        var store = Open();
        for (var day = 0; day < HistoryModel.PageSize + 5; day++) await SaveStats(store, day, 1, 1000 + day, Stat("STR", $"{day}"));
        var app = new TestApp(store, new MemoryKeyStore("dummy"), Server.Fixtures());
        using var model = new HistoryModel("a", store, new BackfillRunner(app.Access, store), _ => { });
        await model.LoadAsync();
        var window = new Window { Width = 1000, Height = 900, Content = new HistoryView { DataContext = model } };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        int Shown() => window.GetVisualDescendants().OfType<TextBlock>().Count(text => text.Text == DayRowModel.StatsNote && text.IsEffectivelyVisible);

        Assert.Equal(0, Shown());
        window.GetVisualDescendants().OfType<ToggleButton>().First(button => button.Name == "StatsToggle").IsChecked = true;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(1, Shown());
        model.ShowMoreCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(1, Shown());
        window.Close();
    }

    [AvaloniaFact]
    public async Task 더_보면_보이던_줄은_그대로_두고_뒤에_잇는다()
    {
        var store = Open();
        for (var day = 0; day < HistoryModel.PageSize * 3 + 5; day++) await SaveStats(store, day, 1, 1000 + day, Stat("STR", $"{day}"));
        var app = new TestApp(store, new MemoryKeyStore("dummy"), Server.Fixtures());
        using var model = new HistoryModel("a", store, new BackfillRunner(app.Access, store), _ => { });
        await model.LoadAsync();
        var window = new Window { Width = 1000, Height = 900, Content = new HistoryView { DataContext = model } };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        List<Button> Buttons() => [.. window.GetVisualDescendants().OfType<Button>().Where(button => button is { Tag: GameDate, Content: "이날 보기" })];
        var scroller = window.GetVisualDescendants().OfType<ScrollViewer>().First();
        var before = Buttons();
        before[30].Focus();
        scroller.Offset = new Vector(0, 2000);
        Dispatcher.UIThread.RunJobs();

        foreach (var count in new[] { HistoryModel.PageSize * 3, HistoryModel.PageSize * 3 + 5 })
        {
            model.ShowMoreCommand.Execute(null);
            Dispatcher.UIThread.RunJobs();
            var after = Buttons();
            Assert.Equal(before, after.Take(before.Count));
            // 화면의 줄이 최근 날부터 빠짐없이 이어진다.
            Assert.Equal(Enumerable.Range(0, count).Select(at => First.AddDays(HistoryModel.PageSize * 3 + 4 - at)), after.Select(button => (GameDate)button.Tag!));
            Assert.True(before[30].IsFocused);
            Assert.Equal(2000, scroller.Offset.Y);
        }
        Assert.False(model.HasMore);
        window.Close();
    }

    [Fact]
    public async Task 기간을_고르면_모든_날로_견준_뒤에_자른다()
    {
        var store = Open();
        var (last, now) = Latest();
        async Task Save(int daysAgo, int preset, int power)
        {
            await store.SaveRecordAsync(Stub.Utf8("""{"character_level":199,"character_exp_rate":"10.000"}"""), CharacterResource.Basic, "a", last.AddDays(-daysAgo));
            await store.SaveRecordAsync(Stub.Utf8($$"""{"final_stat":[{"stat_name":"전투력","stat_value":"{{power}}"}]}"""), CharacterResource.Stat, "a", last.AddDays(-daysAgo));
            await store.SaveRecordAsync(Stub.Utf8($$"""{"preset_no":{{preset}},"item_equipment":[]}"""), CharacterResource.ItemEquipment, "a", last.AddDays(-daysAgo));
        }
        await Save(120, 2, 900);
        await Save(50, 2, 900);
        await Save(30, 1, 1100);
        await Save(29, 1, 1600);
        await Save(0, 1, 1600);
        var app = new TestApp(store, new MemoryKeyStore("dummy"), Server.Fixtures());
        using var model = new HistoryModel("a", store, new BackfillRunner(app.Access, store), _ => { });
        await model.LoadAsync(now);
        Assert.Equal([("30일", false), ("90일", false), ("1년", false), ("전체", true)], model.RangeTabs.Select(tab => (tab.Title, tab.IsSelected)));
        Assert.Equal("기록 5일 중 달라진 날 2일", model.CountText);

        // 첫날의 변화도 기간 앞의 기록과 견준 그대로다.
        model.SelectRangeCommand.Execute(HistoryRange.Month);
        Assert.Equal("기록 2일 중 달라진 날 1일", model.CountText);
        var total = Assert.Single(model.Summary!.Totals);
        // 기간에 프리셋이 하나만 들어도, 둘을 쓰는 캐릭터면 어느 것의 합계인지 적는다.
        Assert.Equal(("프리셋 1 합계", "+500"), (total.Caption, total.TotalText));
        Assert.Null(model.NoGainText);

        model.Presets.SelectCommand.Execute(2);
        Assert.Equal((true, "이 기간에는 기록이 없습니다.", "기록 0일 중 달라진 날 0일"), (model.IsFilteredEmpty, model.FilteredEmptyText, model.CountText));
        Assert.Null(model.NoGainText);
        model.SelectRangeCommand.Execute(HistoryRange.Quarter);
        Assert.Equal((false, 1, "이 기간에는 같은 프리셋에서 달라진 전투력이 없습니다."), (model.IsFilteredEmpty, model.Rows!.Count, model.NoGainText));
        model.ChangedOnly = true;
        Assert.Equal("달라진 날이 없습니다.", model.FilteredEmptyText);
        model.SelectRangeCommand.Execute(HistoryRange.All);
        Assert.Null(model.NoGainText);
        // 모든 날이 드는 기간은 전체와 같다. 웹도 전체의 것을 함께 쓴다.
        model.ChangedOnly = false;
        model.SelectRangeCommand.Execute(HistoryRange.Year);
        Assert.Equal((2, null), (model.Rows!.Count, model.NoGainText));
    }

    [AvaloniaFact]
    public async Task 가장_크게_오른_날을_누르면_그_줄까지_펼치고_초점을_옮긴다()
    {
        var store = Open();
        // 첫날 다음 날이 가장 크게 올랐다.
        for (var day = 0; day < HistoryModel.PageSize * 2; day++) await SaveStats(store, day, 1, (day == 0 ? 1000 : 9000) + day, Stat("STR", $"{day}"));
        var app = new TestApp(store, new MemoryKeyStore("dummy"), Server.Fixtures());
        using var model = new HistoryModel("a", store, new BackfillRunner(app.Access, store), _ => { });
        await model.LoadAsync();
        var window = new Window { Width = 1000, Height = 900, Content = new HistoryView { DataContext = model } };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var date = First.AddDays(1);
        List<Button> Buttons() => [.. window.GetVisualDescendants().OfType<Button>().Where(button => Equals(button.Tag, date))];
        var gain = Assert.Single(Buttons());
        Assert.Equal($"{date.ShortText()} +8001 (+800.1%) 그 밖의 변화", AutomationProperties.GetName(gain));

        gain.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(HistoryModel.PageSize * 2 - 1, model.Rows!.Count);
        Assert.Equal("이전 기록 더 보기 (1일 남음)", model.MoreText);
        var row = Buttons()[1];
        Assert.True(row.IsFocused);
        Assert.InRange(row.TranslatePoint(default, window)!.Value.Y, 0, 850);
        window.Close();
    }

    [AvaloniaFact]
    public async Task 두_날_비교는_펼쳐야_견주고_다시_읽어도_고른_날이_남는다()
    {
        var store = Open();
        for (var day = 0; day < 40; day++) await SaveStats(store, day, 1, 1000 + day, Stat("STR", $"{day}"));
        var app = new TestApp(store, new MemoryKeyStore("dummy"), Server.Fixtures());
        using var model = new HistoryModel("a", store, new BackfillRunner(app.Access, store), _ => { });
        await model.LoadAsync();
        var comparison = model.Comparison;
        var window = new Window { Width = 1000, Height = 900, Content = new HistoryView { DataContext = model } };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        Assert.True(comparison.CanCompare);
        Assert.Null(comparison.Result);
        ComboBox Box(string name) => window.GetVisualDescendants().OfType<ComboBox>().Single(box => AutomationProperties.GetName(box) == name);
        async Task<string?> Compared()
        {
            await comparison.Comparing;
            Dispatcher.UIThread.RunJobs();
            return comparison.Result?.PeriodText;
        }

        window.GetVisualDescendants().OfType<ToggleButton>().Single(button => button.Name == "ComparisonToggle").IsChecked = true;
        Assert.Equal("26.10.10 → 26.11.9", await Compared());
        Assert.Equal(("+30 (+3.0%)", "9 → 39"), (comparison.Result!.Changes[0].PowerText, comparison.Result.Stats[0].Text));
        Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(), text => text.Text == "26.10.10 → 26.11.9" && text.IsEffectivelyVisible);

        // 시작이 늦어도 이른 날부터 견준다.
        Box("시작 날").SelectedIndex = 0;
        Assert.Null(await Compared());
        Assert.Equal("서로 다른 두 날을 골라 주세요.", comparison.StatusText);
        Box("끝 날").SelectedIndex = 1;
        Assert.Equal("26.11.8 → 26.11.9", await Compared());
        Assert.Null(comparison.StatusText);

        // 새 날이 생겨 목록이 바뀌어도 고른 날을 지키고 값은 새로 견준다.
        await SaveStats(store, 40, 1, 2000, Stat("STR", "99"));
        await SaveStats(store, 39, 1, 1500, Stat("STR", "39"));
        await model.LoadAsync();
        Assert.Equal("26.11.8 → 26.11.9", await Compared());
        Assert.Equal((1, 2, 41), (Box("시작 날").SelectedIndex, Box("끝 날").SelectedIndex, comparison.Days.Count));
        Assert.Equal("1038 → 1500", comparison.Result!.Changes[0].Title);
        window.Close();
    }

    [Fact]
    public async Task 두_날_비교에서_고르지_않은_날은_기록이_늘면_새_처음_값이_된다()
    {
        var store = Open();
        for (var day = 38; day < 40; day++) await SaveStats(store, day, 1, 1000 + day, "");
        var app = new TestApp(store, new MemoryKeyStore("dummy"), Server.Fixtures());
        using var model = new HistoryModel("a", store, new BackfillRunner(app.Access, store), _ => { });
        await model.LoadAsync();
        var comparison = model.Comparison;
        // 펼치기 전에 앞의 날과 새 날을 받았다.
        for (var day = 0; day <= 40; day++) await SaveStats(store, day, 1, 1000 + day, "");
        await model.LoadAsync();
        Assert.Equal((First.AddDays(10), First.AddDays(40)), (comparison.Start!.Date, comparison.End!.Date));

        // 시작만 골랐으면 끝만 옮긴다.
        comparison.Start = comparison.Days.Single(day => day.Date == First.AddDays(20));
        await SaveStats(store, 41, 1, 1041, "");
        await model.LoadAsync();
        Assert.Equal((First.AddDays(20), First.AddDays(41)), (comparison.Start!.Date, comparison.End!.Date));
    }

    [Fact]
    public async Task 기록이_하루뿐이면_두_날_비교를_두지_않는다()
    {
        var store = Open();
        await Save(store, 260, (1, 1000));
        var app = new TestApp(store, new MemoryKeyStore("dummy"), Server.Fixtures());
        using var model = new HistoryModel("a", store, new BackfillRunner(app.Access, store), _ => { });
        await model.LoadAsync();
        Assert.False(model.Comparison.CanCompare);
    }

    [Fact]
    public async Task 기록을_읽지_못하면_없다고_하지_않고_오류만_보인다()
    {
        var store = Open();
        var app = new TestApp(store, new MemoryKeyStore("dummy"), Server.Fixtures());
        using var model = new GrowthModel("a", null, store, new BackfillRunner(app.Access, store), app.Access);
        Assert.Equal("정보를 불러오는 중", model.WaitGuide?.Title);
        store.Dispose();

        await model.LoadAsync();

        Assert.NotNull(model.Error);
        Assert.False(model.IsEmpty);
        Assert.Equal(("정보를 불러오지 못했습니다", "다시 받기"), (model.WaitGuide?.Title, model.WaitGuide?.Action?.Text));
        // 까닭은 캐릭터 화면 위의 알림에 적는다.
        Assert.Null(model.Notice);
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
