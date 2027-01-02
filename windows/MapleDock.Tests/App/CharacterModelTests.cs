using System.Reflection;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using MapleDock.App.Characters;
using MapleDock.App.Equipment;
using MapleDock.App.Growth;
using MapleDock.App.Hexa;
using MapleDock.App.History;
using MapleDock.App.Overview;
using MapleDock.App.Settings;
using MapleDock.App.Shared;
using MapleDock.App.Skills;
using MapleDock.Core.Bosses;
using MapleDock.Core.Models;
using MapleDock.Core.OpenApi;
using MapleDock.Core.Storage;

namespace MapleDock.Tests.App;

public class CharacterModelTests : StoreTests
{
    private static readonly string[] CoreSlots = ["무기", "보조무기", "엠블렘", "모자", "상의", "하의", "신발", "장갑", "망토", "어깨장식"];

    /// <summary>점검에 걸릴 것이 없는 장비 한 벌.</summary>
    private static readonly string FullGear = Gear("");

    private static string Gear(string hat) => $$"""{"item_equipment":[{{string.Join(",", CoreSlots.Select(slot =>
        $$"""{"item_equipment_slot":"{{slot}}","item_equipment_part":"{{slot}}","item_name":"{{slot}}","potential_option_grade":"레어"{{(slot == "모자" ? hat : "")}}}"""))}}]}""";

    private const string Boss = """{"boss_contents":[{"content_name":"가"}],"weekly_boss_clear_count":3,"weekly_boss_clear_limit_count":12}""";

    /// <summary>정해 준 것만 다르게 답하고, 나머지는 시험 자료나 빈 값으로 답하는 서버.</summary>
    private static StubTransport Replying(Func<string, (int, string)?>? reply = null) => new(address =>
    {
        var name = address.Resource() == "skill" ? $"skill-{address.Query("character_skill_grade")}" : address.Resource();
        return reply?.Invoke(name) ?? (200, name switch
        {
            "basic" or "stat" => Stub.FixtureText(name),
            "item-equipment" => FullGear,
            "symbol-equipment" => """{"symbol":[{"symbol_name":"아케인심볼 : 가","symbol_force":10}]}""",
            _ when name.StartsWith("skill-", StringComparison.Ordinal) => $$"""{"character_skill":[{"skill_name":"{{name}}","skill_level":1}]}""",
            _ => "{}",
        });
    });

    /// <summary>기록은 성장 탭 안에 있어, 탭을 눌러서는 채우는 버튼이 있는 추이로 가지 못한다.</summary>
    [AvaloniaFact]
    public async Task 기록의_안내에서_추이를_바로_연다()
    {
        var (server, store) = (Replying(), Open());
        var model = await Model(server, store);
        await model.OpenAsync();
        await model.SelectPageCommand.ExecuteAsync(CharacterPage.History);
        await model.SelectTabCommand.ExecuteAsync(CharacterPage.Growth);
        var history = Assert.IsType<HistoryModel>(model.PageContent);
        Assert.Equal("추이에서 기록 채우기를 누르면 날짜별 변화가 나옵니다.", history.EmptyGuide.Text);
        var calls = server.Requests.Count;
        Press(history);
        await Until(() => model.PageContent is GrowthModel { IsLoading: false });
        Assert.Equal((HistoryRange.Quarter, true), (((GrowthModel)model.PageContent).Range, ((GrowthModel)model.PageContent).ShowsStartButton));

        // 90일은 모두 있고, 심볼·HEXA 가 빠진 날은 그보다 앞이다.
        var last = GameDate.LatestRecorded(DateTimeOffset.UtcNow);
        foreach (var day in Enumerable.Range(0, 90).Append(150).Append(151))
        {
            await store.SaveRecordAsync(Stub.Fixture("basic"), CharacterResource.Basic, "a", last.AddDays(-day));
            await store.SaveRecordAsync(Stub.Utf8($$"""{"final_stat":[{"stat_name":"전투력","stat_value":"{{(day > 150 ? 1000 : 1100)}}"}]}"""), CharacterResource.Stat, "a", last.AddDays(-day));
            await store.SaveRecordAsync(Stub.Utf8("""{"preset_no":1}"""), CharacterResource.ItemEquipment, "a", last.AddDays(-day));
        }
        await model.SelectPageCommand.ExecuteAsync(CharacterPage.History);
        Assert.Equal("2일은 심볼·HEXA 기록을 받지 않아 원인에서 빠졌을 수 있습니다. 추이의 기록 채우기로 받습니다.", history.MissingText);
        Press(history);
        await Until(() => model.PageContent is GrowthModel { Range: HistoryRange.Year, ShowsStartButton: true, Plan.DetailDays: 2 });
        // 빠진 날이 드는 기간을 고르고 있었으면 그대로 둔다.
        await ((GrowthModel)model.PageContent).SelectRangeCommand.ExecuteAsync(HistoryRange.All);
        await model.SelectPageCommand.ExecuteAsync(CharacterPage.History);
        Press(history);
        await Until(() => model.PageContent is GrowthModel { IsLoading: false });
        await Task.Delay(100, Cancellation);
        Assert.Equal(HistoryRange.All, ((GrowthModel)model.PageContent).Range);
        Assert.Equal(calls, server.Requests.Count);

        void Press(HistoryModel shown)
        {
            var window = new Window { Width = 1000, Height = 900, Content = new HistoryView { DataContext = shown } };
            window.DataTemplates.Add(new FuncDataTemplate<Guide>((_, _) => new GuideView()));
            window.Show();
            Dispatcher.UIThread.RunJobs();
            window.GetVisualDescendants().OfType<Button>().Single(button => button.IsEffectivelyVisible && button.Content is "추이 열기").Command!.Execute(null);
            window.Close();
        }
    }

    private static IEnumerable<string> Calls(StubTransport server) => server.Requests.Select(request => request.Address.Resource());

    private static async Task<CharacterModel> Model(StubTransport server, SnapshotStore store)
    {
        var app = new TestApp(store, new MemoryKeyStore("dummy"), server);
        await app.Access.LoadAsync();
        return new CharacterModel("a", app.Access, store);
    }

    [AvaloniaFact]
    public async Task 심볼이_하루에_얻는_수는_캐릭터마다_저장한다()
    {
        var store = Open();
        var model = await Shown();
        model.Groups[0].Daily = "20";
        Assert.Equal("약 24일", model.Groups[0].Cards[0].DaysText);
        await Until(() => store.ReadLatestAsync("a", saved => saved.SymbolDaily()).Result.Arcane == "20");
        Assert.Equal(("20", "약 24일"), ((await Shown()).Groups[0].Daily, (await Shown()).Groups[0].Cards[0].DaysText));

        // 저장이 밀려 있을 때 빠르게 적어도 마지막에 적은 것이 남는다.
        for (var round = 1000; round < 1100; round++)
        {
            var busy = store.ReadLatestAsync("a", _ => { Thread.Sleep(2); return 0; });
            foreach (var text in new[] { "1", "12", "123", $"{round}" }) model.Groups[0].Daily = text;
            await busy;
            await Task.Delay(5, Cancellation);
            await Until(() => store.ReadLatestAsync("a", saved => saved.SymbolDaily()).Result.Arcane == $"{round}");
        }

        async Task<SymbolsPageModel> Shown()
        {
            var model = await Model(Replying(name => name == "symbol-equipment" ? (200, """{"symbol":[{"symbol_name":"아케인심볼 : 가","symbol_growth_count":420,"symbol_require_growth_count":900}]}""") : null), store);
            await model.OpenAsync();
            await model.SelectPageCommand.ExecuteAsync(CharacterPage.Symbols);
            return Assert.IsType<SymbolsPageModel>(model.PageContent);
        }
    }

    /// <summary>한 종류의 답을 붙잡아 두고, 그것을 받는 동안을 본다.</summary>
    private sealed class Held(string resource) : IDisposable
    {
        private readonly ManualResetEventSlim answer = new();
        private readonly ManualResetEventSlim asked = new();

        public bool IsAsked => asked.IsSet;
        public void Release() => answer.Set();

        public (int, string)? Reply(string name)
        {
            if (name != resource) return null;
            asked.Set();
            Assert.True(answer.Wait(Limit, Cancellation));
            return null;
        }

        public void Dispose()
        {
            answer.Dispose();
            asked.Dispose();
        }
    }

    [AvaloniaFact]
    public async Task 오래_접속하지_않은_캐릭터는_까닭을_알린다()
    {
        // 200 으로 오고 모든 값이 null 이다.
        var server = Replying(name => (200, name switch
        {
            "basic" => """{"date":null,"character_name":null,"world_name":null,"character_class":null,"character_level":null}""",
            "stat" => """{"date":null,"character_class":null,"final_stat":null}""",
            _ => """{"preset_no":null,"item_equipment":null}""",
        }));
        var store = Open();
        // 허수딜 기록이 있어도 스탯이 없으면 안내만 보인다.
        await store.SaveDummyAsync("a", Dummy);
        var model = await Model(server, store);
        await model.OpenAsync();
        Assert.Equal("오래 접속하지 않아 넥슨에 정보가 없는 캐릭터입니다.", model.Notice);
        Assert.Equal(new Guide("아직 불러온 정보가 없습니다"), model.PageContent);
        await model.SelectPageCommand.ExecuteAsync(CharacterPage.Equipment);
        Assert.Equal("오래 접속하지 않아 넥슨에 정보가 없는 캐릭터입니다.", model.Notice);
    }

    [AvaloniaFact]
    public async Task 탭을_누르면_그_안에서_마지막에_본_화면이_열린다()
    {
        var model = await Model(Replying(), Open());
        await model.OpenAsync();
        Assert.False(model.HasPageChoices);
        await Press("장비", CharacterPage.Equipment);
        await model.SelectPageCommand.ExecuteAsync(CharacterPage.Symbols);
        Assert.Equal("심볼", Assert.Single(model.PageChoices, choice => choice.IsSelected).Title);
        await Press("스킬", CharacterPage.Skills);
        await Press("장비", CharacterPage.Symbols);
        // 보고 있는 탭을 눌러도 그대로다.
        await Press("장비", CharacterPage.Symbols);
        await Press("세팅", CharacterPage.Loadout);
        Assert.Empty(model.PageChoices);
        // 떠났다 돌아와도 남는다.
        model.Leave();
        model.Return();
        await Press("장비", CharacterPage.Symbols);

        async Task Press(string title, CharacterPage opened)
        {
            await model.SelectTabCommand.ExecuteAsync(model.PageTabs.Single(tab => tab.Title == title).Page);
            Assert.Equal((opened, title), (model.ActivePage, model.PageTabs.Single(tab => tab.IsSelected).Title));
        }
    }

    [AvaloniaFact]
    public async Task 개요에_다음_목표_보스를_켠_물약으로_적고_누르면_보스부터_연다()
    {
        var store = Open();
        for (var day = 1; day <= 2; day++)
        {
            await store.SaveRecordAsync(Stub.Fixture("basic"), CharacterResource.Basic, "a", Stub.Day($"2026-12-0{day}"));
            await store.SaveRecordAsync(Stub.Fixture("stat"), CharacterResource.Stat, "a", Stub.Day($"2026-12-0{day}"));
        }
        var server = Replying(name => name == "character-state" ? (200, Boss) : null);
        var model = await Model(server, store);
        await model.OpenAsync();
        var calls = server.Requests.Count;
        var next = Shown().NextBoss!;
        Assert.Equal(NextBoss.Find(BossTable.Current, CombatState.From(model.Basic!.Value, model.Stat!.Value, model.Equipment!.Value), model.Settings.PickedPotions), next);
        Assert.EndsWith("(흙도핑)", next.Detail);
        // 물약은 일정이나 허수딜에서 바꾼다. 그대로면 화면을 새로 만들지 않는다.
        Assert.Same(model.PageContent, model.PageContent);
        model.Settings.Potions = [];
        Assert.EndsWith("(노도핑)", Shown().NextBoss!.Detail);

        await model.ShowDayAsync(Stub.Day("2026-12-01"));
        Assert.Null(Shown().NextBoss);
        await model.ShowDayAsync(null);
        Assert.Equal(calls, server.Requests.Count);

        Shown().BossCommand!.Execute(null);
        await Until(() => model.PageContent is SchedulerModel { IsToBosses: true });
        Assert.Equal(CharacterPage.Scheduler, model.ActivePage);

        OverviewModel Shown() => Assert.IsType<OverviewModel>(model.PageContent);
    }

    /// <summary>적은 수는 저장하지 않지만, 새로 받았다고 지우지도 않는다.</summary>
    [AvaloniaFact]
    public async Task 코어마다_다음_레벨에_드는_것을_적고_가진_조각으로_올릴_수_있는_것을_표시한다()
    {
        const string cores = """{"character_hexa_core_equipment":[{"hexa_core_name":"가","hexa_core_level":9,"hexa_core_type":"스킬 코어"},{"hexa_core_name":"나","hexa_core_level":1,"hexa_core_type":"강화 코어"},{"hexa_core_name":"다","hexa_core_level":30,"hexa_core_type":"마스터리 코어"}]}""";
        var store = Open();
        var model = await Model(Replying(name => name == "hexamatrix" ? (200, cores) : null), store);
        await model.OpenAsync();
        await model.SelectPageCommand.ExecuteAsync(CharacterPage.Hexa);
        Assert.True(Hexa().HasNext);
        Assert.Equal(["다음 레벨: 솔 에르다 10, 조각 200", "다음 레벨: 솔 에르다 1, 조각 23", null], Cards().OrderBy(card => card.Name).Select(card => card.NextText));
        Assert.Equal(("", null), Marked(""));
        Assert.Equal(("", "올릴 수 있는 코어가 없습니다"), Marked("22"));
        Assert.Equal(("나", "올릴 수 있는 코어 1개"), Marked("23"));
        Assert.Equal(("가나", "올릴 수 있는 코어 2개"), Marked(" 1,200 "));
        Assert.Equal(("", null), Marked("많이"));

        Marked("23");
        await store.SaveLatestAsync(Stub.Utf8(cores.Replace("level\":1,", "level\":2,")), CharacterResource.HexaMatrix, "a", DateTimeOffset.UtcNow.AddMinutes(1));
        await model.ReloadAsync();
        Assert.Equal(("23", "올릴 수 있는 코어가 없습니다"), (Hexa().OwnedFragments, Hexa().AffordableSummary));
        Assert.Contains("다음 레벨: 솔 에르다 1, 조각 27", Cards().Select(card => card.NextText));

        HexaModel Hexa() => Assert.IsType<HexaModel>(model.PageContent);
        IEnumerable<HexaCoreCardModel> Cards() => Hexa().CoreGroups.SelectMany(group => group.Cores);
        (string, string?) Marked(string owned)
        {
            Hexa().OwnedFragments = owned;
            return (string.Concat(Cards().Where(card => card.IsAffordable).Select(card => card.Name).Order()), Hexa().AffordableSummary);
        }
    }

    private static string Cores(params (string Name, string Type, int Level)[] cores) =>
        $$"""{"character_hexa_core_equipment":[{{string.Join(",", cores.Select(core => $$"""{"hexa_core_name":"{{core.Name}}","hexa_core_level":{{core.Level}},"hexa_core_type":"{{core.Type}}"}"""))}}]}""";

    [AvaloniaFact]
    public void 목표까지_드는_것을_더하고_가진_조각으로_모자란_수를_적는다()
    {
        var hexa = new HexaModel(Matrix(("가", "스킬 코어", 9), ("나", "강화 코어", 1), ("다", "마스터리 코어", 30), ("라", "새 코어", 3)), null);
        var cards = hexa.CoreGroups.SelectMany(group => group.Cores).ToDictionary(card => card.Name);
        Assert.Equal(["가", "나"], cards.Values.Where(card => card.HasGoals).Select(card => card.Name).Order());
        Assert.Equal(["목표 없음", "Lv. 10", "Lv. 11"], cards["가"].GoalChoices.Take(3).Select(choice => choice.Label));
        Assert.Equal(("목표 없음", null, null), (cards["가"].GoalChoice!.Label, cards["가"].GoalText, hexa.GoalSummary));

        hexa.OwnedFragments = "230";
        Assert.Equal(("올릴 수 있는 코어 2개", null), (hexa.AffordableSummary, hexa.ShortageText));
        cards["가"].GoalChoice = cards["가"].GoalChoices[2];
        Assert.Equal("Lv. 11까지: 솔 에르다 13, 조각 280", cards["가"].GoalText);
        Assert.Equal(("코어 1개의 목표까지 솔 에르다 13, 조각 280", "조각 50개가 모자랍니다"), (hexa.GoalSummary, hexa.ShortageText));
        cards["나"].Pick(2);
        Assert.Equal(("코어 2개의 목표까지 솔 에르다 14, 조각 303", "조각 73개가 모자랍니다"), (hexa.GoalSummary, hexa.ShortageText));
        hexa.OwnedFragments = "303";
        Assert.Equal("가진 조각으로 모두 올릴 수 있습니다", hexa.ShortageText);

        // 한꺼번에 고르면 이미 그 레벨인 것은 풀리고, 합계는 한 번만 바뀐다.
        hexa.Update(Matrix(("가", "스킬 코어", 10), ("나", "강화 코어", 1), ("다", "마스터리 코어", 29)), null);
        Assert.Equal(11, cards["가"].Goal!.Level);
        List<string?> shortages = [];
        hexa.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(HexaModel.ShortageText)) shortages.Add(hexa.ShortageText); };
        hexa.PickAllCommand.Execute(20);
        Assert.Equal((20, 20), (cards["가"].Goal!.Level, cards["나"].Goal!.Level));
        Assert.Single(shortages);
        hexa.PickAllCommand.Execute(10);
        Assert.Equal((null, 10, null), (cards["가"].Goal, cards["나"].Goal!.Level, cards["다"].Goal));
        hexa.PickAllCommand.Execute(null);
        Assert.Equal((null, null), (hexa.GoalSummary, hexa.ShortageText));

        // 한 코어가 빠진 채로 왔다가 다시 와도 잇고, 그사이 한꺼번에 고른 것도 따른다.
        hexa.PickAllCommand.Execute(20);
        hexa.Update(Matrix(("가", "스킬 코어", 10)), null);
        Assert.StartsWith("코어 1개의", hexa.GoalSummary);
        hexa.Update(Matrix(("가", "스킬 코어", 10), ("나", "강화 코어", 1)), null);
        Assert.StartsWith("코어 2개의", hexa.GoalSummary);
        hexa.Update(Matrix(("가", "스킬 코어", 10)), null);
        hexa.PickAllCommand.Execute(null);
        hexa.Update(Matrix(("가", "스킬 코어", 10), ("나", "강화 코어", 1)), null);
        Assert.Null(hexa.GoalSummary);

        static HexaMatrix Matrix(params (string, string, int)[] cores) => Endpoint.Character(CharacterResource.HexaMatrix, "test").Decode(Stub.Utf8(Cores(cores)));
    }

    [AvaloniaFact]
    public void 가진_조각은_쉼표를_넣어_적어도_잘리지_않는다()
    {
        var hexa = new HexaModel(new HexaMatrix([new("가", 1, 0, "스킬 코어", [])]), null);
        var window = new Window { Content = new HexaView { DataContext = hexa } };
        window.Show();
        window.GetVisualDescendants().OfType<TextBox>().Single(box => box.Name == "OwnedBox").Focus();
        window.KeyTextInput("1,234,567");
        Assert.Equal("1,234,567", hexa.OwnedFragments);
        window.Close();
    }

    /// <summary>화면까지 띄워, 목록을 새로 놓을 때 고른 것이 비지 않는지도 본다. HEXA 스탯이 있으면 코어가 비어 와도 안내로 바뀌지 않는다.</summary>
    [AvaloniaTheory]
    [InlineData("{}"), InlineData("""{"character_hexa_stat_core":[{"slot_id":"0","main_stat_name":"크리티컬 데미지 증가","main_stat_level":8}]}""")]
    public async Task 고른_목표는_다른_탭에_다녀오거나_새로_받아도_남고_레벨이_닿으면_풀린다(string stat)
    {
        var store = Open();
        var body = Cores(("가", "스킬 코어", 9), ("가", "강화 코어", 1), ("나", "강화 코어", 3));
        var model = await Model(Replying(name => name switch { "hexamatrix" => (200, body), "hexamatrix-stat" => (200, stat), _ => null }), store);
        await model.OpenAsync();
        await model.SelectPageCommand.ExecuteAsync(CharacterPage.Hexa);
        var window = new Window { Width = 1000, Height = 1400, Content = new CharacterView { DataContext = model }, DataTemplates = { new FuncDataTemplate<HexaModel>((_, _) => new HexaView(), supportsRecycling: true) } };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        Cards().Single(card => card.LevelText == "Lv. 9").Pick(12);
        Cards().Single(card => card.LevelText == "Lv. 1").Pick(5);
        Cards().Single(card => card.Name == "나").Pick(4);
        Assert.Equal(["Lv. 12", "Lv. 5", "Lv. 4"], Shown());

        await model.SelectPageCommand.ExecuteAsync(CharacterPage.Equipment);
        Dispatcher.UIThread.RunJobs();
        await model.SelectPageCommand.ExecuteAsync(CharacterPage.Hexa);
        Assert.Equal(["Lv. 12", "Lv. 5", "Lv. 4"], Shown());

        // 이름이 같은 코어는 종류로 가린다. 새 코어가 끼어도 섞이지 않는다.
        await Receive(Cores(("새것", "스킬 코어", 1), ("가", "스킬 코어", 10), ("가", "강화 코어", 2), ("나", "강화 코어", 4)), 1);
        Assert.Equal(["목표 없음", "Lv. 12", "Lv. 5", "목표 없음"], Shown());
        await Receive("{}", 2);
        Assert.Equal(stat != "{}", model.PageContent is HexaModel { CoreGroups: [] });
        await Receive(Cores(("가", "스킬 코어", 11), ("가", "강화 코어", 6)), 3);
        Assert.Equal(["Lv. 12", "목표 없음"], Shown());
        Assert.Equal("코어 1개의 목표까지 솔 에르다 3, 조각 90", Hexa().GoalSummary);
        window.Close();

        HexaModel Hexa() => Assert.IsType<HexaModel>(model.PageContent);
        IEnumerable<HexaCoreCardModel> Cards() => Hexa().CoreGroups.SelectMany(group => group.Cores);
        IEnumerable<string?> Shown()
        {
            Dispatcher.UIThread.RunJobs();
            return window.GetVisualDescendants().OfType<GoalBox>().Where(box => box.IsEffectivelyVisible).Select(box => (box.SelectedItem as HexaGoalChoice)?.Label);
        }
        async Task Receive(string cores, int minutes)
        {
            await store.SaveLatestAsync(Stub.Utf8(cores), CharacterResource.HexaMatrix, "a", DateTimeOffset.UtcNow.AddMinutes(minutes));
            await model.ReloadAsync();
            Dispatcher.UIThread.RunJobs();
        }
    }

    [AvaloniaTheory]
    [InlineData(false), InlineData(true)]
    public async Task 보스로_가려던_것은_일정이_보이기_전에_다른_탭으로_가면_그만둔다(bool leaves)
    {
        var model = await Model(Replying(name => name == "character-state" ? (200, Boss) : null), Open());
        var showing = model.ShowBossesCommand.ExecuteAsync(null);
        Assert.IsType<Guide>(model.PageContent);
        if (leaves)
        {
            await model.SelectPageCommand.ExecuteAsync(CharacterPage.Equipment);
            await model.SelectPageCommand.ExecuteAsync(CharacterPage.Scheduler);
        }
        await showing;
        await Until(() => model.PageContent is SchedulerModel);
        Assert.Equal(!leaves, ((SchedulerModel)model.PageContent).IsToBosses);
    }

    [AvaloniaFact]
    public async Task 펼친_물약_칸은_새로고침하거나_다른_탭에_다녀와도_남는다()
    {
        var store = Open();
        var model = await Model(Replying(name => name == "character-state" ? (200, Boss) : null), store);
        await model.OpenAsync();
        await model.SelectPageCommand.ExecuteAsync(CharacterPage.Scheduler);
        var before = Section();
        Assert.False(before.Picker!.IsOpen);
        before.Picker!.IsOpen = true;
        await store.SaveLatestAsync(Stub.Utf8(Boss), CharacterResource.Scheduler, "a", DateTimeOffset.UtcNow.AddMinutes(1));
        await model.RefreshCommand.ExecuteAsync(null);
        Assert.NotSame(before, Section());
        Assert.True(Section().Picker!.IsOpen);
        await model.SelectPageCommand.ExecuteAsync(CharacterPage.Equipment);
        await model.SelectPageCommand.ExecuteAsync(CharacterPage.Scheduler);
        Assert.True(Section().Picker!.IsOpen);

        SchedulerSectionModel Section() => Assert.IsType<SchedulerModel>(model.PageContent).Sections.Single(section => section.ShowsBossFilters);
    }

    /// <summary>오래 접속하지 않으면 일정이 비거나 보스만 빠져 온다. 스탯으로 셈할 수 있는 보스컷까지 막지 않는다.</summary>
    [AvaloniaTheory]
    [InlineData("{}", 1)]
    [InlineData("""{"weekly_contents":[{"content_name":"시험 주간","now_count":0,"max_count":3}],"boss_contents":[{"content_name":"검은 마법사","difficulty":"hard","cycle":"bossMonthly","registration_flag":"false"}],"weekly_boss_clear_count":0,"weekly_boss_clear_limit_count":0}""", 2)]
    public async Task 일정에_보스가_없어도_보스컷은_보인다(string schedule, int sections)
    {
        var model = await Model(Replying(name => name == "character-state" ? (200, schedule) : null), Open());
        await model.OpenAsync();
        await model.ShowBossesCommand.ExecuteAsync(null);
        var shown = Assert.IsType<SchedulerModel>(model.PageContent);
        Assert.True(shown.IsToBosses);
        Assert.Equal(sections, shown.Sections.Count);
        Assert.Equal(("보스컷", BossTable.Current.Bosses.Count), (shown.Sections[^1].Title, shown.Sections[^1].Entries.Count()));
        Assert.Equal(["전체", "해볼 만"], shown.Sections[^1].BossFilters.Select(filter => filter.Title));
        // 점검은 표의 보스를 등록한 보스로 세지 않는다.
        await model.SelectPageCommand.ExecuteAsync(CharacterPage.Overview);
        Assert.DoesNotContain(Diagnostics(model), title => title.Contains("주간 보스", StringComparison.Ordinal));
    }

    /// <summary>목표 보스는 아직 잡지 못하는 것이라 "완료"나 "해볼 만"에서는 늘 가려진다.</summary>
    [AvaloniaTheory]
    [InlineData(BossFilter.Completed), InlineData(BossFilter.WorthTrying)]
    public async Task 보스컷_보기를_누르면_목표_보스가_이번만_보인다(BossFilter filter)
    {
        var store = Open();
        var bosses = string.Join(",", BossTable.Current.Bosses.Select(boss => $$"""{"content_name":"{{boss.Name}}","difficulty":"{{boss.Difficulty}}","cycle":"bossWeekly","registration_flag":"false"}"""));
        var app = new TestApp(store, new MemoryKeyStore("dummy"), Replying(name => name == "character-state" ? (200, $$"""{"boss_contents":[{{bosses}}],"weekly_boss_clear_count":1,"weekly_boss_clear_limit_count":12}""") : null));
        await app.Access.LoadAsync();
        var settings = new AppSettings { BossFilter = filter, RegisteredOnly = true };
        var model = new CharacterModel("a", app.Access, store) { Settings = settings };
        await model.OpenAsync();
        var overview = Assert.IsType<OverviewModel>(model.PageContent);
        await model.ShowBossesCommand.ExecuteAsync(overview.NextBoss!.Boss);
        var shown = Assert.IsType<SchedulerModel>(model.PageContent);
        var target = shown.Sections[^1].Cells.Single(cell => cell.IsSought);
        Assert.Equal((overview.NextBoss.Name, true), ($"{target.Row.FullName} {target.Row.Difficulty}", target.IsShown));
        Assert.Equal((BossFilter.All, false), (shown.BossFilter, shown.RegisteredOnly));
        Assert.Equal((filter, true), (settings.BossFilter, settings.RegisteredOnly));

        // 탭을 떠나면 골라 둔 거르기로 돌아간다.
        await model.SelectPageCommand.ExecuteAsync(CharacterPage.Overview);
        await model.SelectPageCommand.ExecuteAsync(CharacterPage.Scheduler);
        Assert.Same(shown, model.PageContent);
        Assert.Equal((filter, true, false), (shown.BossFilter, shown.RegisteredOnly, target.IsSought || target.IsShown));

        // 주간 보스에서 열면 "완료"만 푼다.
        await model.SelectPageCommand.ExecuteAsync(CharacterPage.Overview);
        await model.ShowBossesCommand.ExecuteAsync(null);
        Assert.Equal((filter == BossFilter.Completed ? BossFilter.All : filter, true), (((SchedulerModel)model.PageContent).BossFilter, shown.RegisteredOnly));
    }

    /// <summary>저장된 빈 일정을 읽은 것만으로는 그만두지 않는다. 다시 받아도 비었을 때 그만둔다.</summary>
    [AvaloniaTheory]
    [InlineData(false), InlineData(true)]
    public async Task 받은_일정이_비었으면_나중에_보스가_와도_내려가지_않는다(bool comesLater)
    {
        var store = Open();
        await store.SaveLatestAsync(Stub.Utf8("{}"), CharacterResource.Scheduler, "a", DateTimeOffset.UtcNow.AddDays(-1));
        var schedule = comesLater ? "{}" : Boss;
        // 스탯이 없어 보스컷도 보이지 못한다.
        var model = await Model(Replying(name => name == "character-state" ? (200, schedule) : name == "stat" ? (200, "{}") : null), store);
        await model.OpenAsync();
        var showing = model.ShowBossesCommand.ExecuteAsync(null);
        Assert.IsType<Guide>(model.PageContent);
        await showing;
        if (comesLater)
        {
            Assert.Equal("등록된 스케줄러 항목이 없습니다", Assert.IsType<Guide>(model.PageContent).Title);
            await store.SaveLatestAsync(Stub.Utf8(Boss), CharacterResource.Scheduler, "a", DateTimeOffset.UtcNow.AddMinutes(1));
            await model.ReloadAsync();
        }
        Assert.Equal(!comesLater, Assert.IsType<SchedulerModel>(model.PageContent).IsToBosses);
    }

    [AvaloniaTheory]
    // 호출 제한과 점검은 다시 받아 볼 만하고, 없는 캐릭터와 거절된 키는 다시 받아도 같다.
    [InlineData(429, "OPENAPI00007", true), InlineData(400, "OPENAPI00010", true), InlineData(500, "", true)]
    [InlineData(400, "OPENAPI00003", false), InlineData(400, "OPENAPI00004", false), InlineData(400, "OPENAPI00005", false)]
    public async Task 하나도_받지_못하면_다시_받아_볼_만할_때만_본문에_버튼을_둔다(int status, string code, bool canRetry)
    {
        var isDown = true;
        var model = await Model(Replying(name => isDown ? (status, code.Length > 0 ? Stub.Error(code) : "") : null), Open());
        await model.OpenAsync();
        Assert.NotNull(model.Notice);
        var guide = Assert.IsType<Guide>(model.PageContent);
        Assert.Equal((canRetry ? "정보를 불러오지 못했습니다" : "아직 불러온 정보가 없습니다", canRetry ? "다시 받기" : null), (guide.Title, guide.Action?.Text));
        if (!canRetry) return;

        // 다른 탭에서도 같고, 누르면 그 탭의 것을 받는다.
        await model.SelectPageCommand.ExecuteAsync(CharacterPage.Symbols);
        guide = Assert.IsType<Guide>(model.PageContent);
        Assert.Equal("다시 받기", guide.Action?.Text);
        isDown = false;
        guide.Action!.Command.Execute(null);
        await Until(() => model.PageContent is SymbolsPageModel && !model.IsRefreshing);
        Assert.Null(model.Notice);
    }

    [AvaloniaFact]
    public async Task 받는_중에_연_탭은_기다렸다가_이어서_받는다()
    {
        using var held = new Held("basic");
        var server = Replying(held.Reply);
        var model = await Model(server, Open());
        var opening = model.OpenAsync();
        await Until(() => held.IsAsked);
        var selecting = model.SelectPageCommand.ExecuteAsync(CharacterPage.Symbols);
        await Task.Delay(50, Cancellation);
        Assert.Equal("심볼을 불러오는 중", Assert.IsType<Guide>(model.PageContent).Title);
        Assert.Equal(["basic"], Calls(server));

        held.Release();
        await Task.WhenAll(opening, selecting);
        Assert.Equal(["basic", "stat", "item-equipment", "symbol-equipment"], Calls(server));
        Assert.IsType<SymbolsPageModel>(model.PageContent);
        Assert.False(model.IsRefreshing);
        Assert.Null(model.Notice);
    }

    [AvaloniaFact]
    public async Task 기다리는_사이_떠난_탭은_받지_않고_돌아온_탭은_한_번만_받는다()
    {
        using var held = new Held("basic");
        // 실패한 것은 비어 있는 채로 남아, 두 번 기다리면 두 번 부르게 된다.
        var server = Replying(name => name == "hexamatrix" ? (400, Stub.Error("OPENAPI00009")) : held.Reply(name));
        var model = await Model(server, Open());
        var opening = model.OpenAsync();
        await Until(() => held.IsAsked);
        CharacterPage[] visited = [CharacterPage.Symbols, CharacterPage.Hexa, CharacterPage.Scheduler, CharacterPage.Hexa];
        var selecting = visited.Select(page => model.SelectPageCommand.ExecuteAsync(page)).ToList();
        await Task.Delay(50, Cancellation);
        held.Release();
        await Task.WhenAll([opening, .. selecting]);
        Assert.Equal(["basic", "stat", "item-equipment", "hexamatrix", "hexamatrix-stat"], Calls(server));
    }

    [AvaloniaFact]
    public async Task 기다리는_사이_화면이_닫히면_받지_않는다()
    {
        using var held = new Held("basic");
        var server = Replying(held.Reply);
        var model = await Model(server, Open());
        var opening = model.OpenAsync();
        await Until(() => held.IsAsked);
        var selecting = model.SelectPageCommand.ExecuteAsync(CharacterPage.Symbols);
        await Task.Delay(50, Cancellation);
        model.Dispose();
        held.Release();
        await Task.WhenAll(opening, selecting);
        Assert.Equal(["basic"], Calls(server));
        Assert.Null(model.Notice);
    }

    [AvaloniaFact]
    public async Task 앞의_받기가_이미_채운_탭은_다시_부르지_않는다()
    {
        using var held = new Held("item-equipment");
        var server = Replying(held.Reply);
        var model = await Model(server, Open());
        var opening = model.OpenAsync();
        await Until(() => held.IsAsked);
        var selecting = model.SelectPageCommand.ExecuteAsync(CharacterPage.Equipment);
        await Task.Delay(50, Cancellation);
        held.Release();
        await Task.WhenAll(opening, selecting);
        Assert.Equal(["basic", "stat", "item-equipment"], Calls(server));
        Assert.Null(model.Notice);
    }

    [AvaloniaFact]
    public async Task 여는_사이_다른_탭으로_옮겨_가도_기본_정보를_받는다()
    {
        using var held = new Held("symbol-equipment");
        var server = Replying(held.Reply);
        var model = await Model(server, Open());
        var selecting = model.SelectPageCommand.ExecuteAsync(CharacterPage.Symbols);
        await Until(() => held.IsAsked);
        var opening = model.OpenAsync();
        await Task.Delay(50, Cancellation);
        held.Release();
        await Task.WhenAll(opening, selecting);
        Assert.NotNull(model.Basic);
        Assert.Equal(["symbol-equipment", "basic", "stat", "item-equipment"], Calls(server));
    }

    [AvaloniaFact]
    public async Task 기본_정보를_받는_중에_연_성장_탭도_이어서_열린다()
    {
        using var held = new Held("basic");
        var model = await Model(Replying(held.Reply), Open());
        var opening = model.OpenAsync();
        await Until(() => held.IsAsked);
        await model.SelectPageCommand.ExecuteAsync(CharacterPage.Growth);
        Assert.Equal("정보를 불러오는 중", Assert.IsType<Guide>(model.PageContent).Title);
        held.Release();
        await opening;
        await Until(() => model.PageContent is GrowthModel { IsLoading: false });
    }

    [AvaloniaFact]
    public async Task 장비만_없는_캐릭터를_다시_열면_장비만_받는다()
    {
        var store = Open();
        await store.SaveLatestAsync(Stub.Fixture("basic"), CharacterResource.Basic, "a", DateTimeOffset.UtcNow);
        await store.SaveLatestAsync(Stub.Fixture("stat"), CharacterResource.Stat, "a", DateTimeOffset.UtcNow);
        var server = Replying();
        var model = await Model(server, store);
        await model.OpenAsync();
        Assert.Equal(["item-equipment"], Calls(server));
        Assert.NotNull(model.Equipment);
    }

    [AvaloniaFact]
    public async Task 일부만_받았으면_없다고_말하지_않는다()
    {
        using var held = new Held("pet-equipment");
        var server = Replying(name => (held.Reply(name), name) switch
        {
            (_, "pet-equipment" or "hexamatrix-stat") => (400, Stub.Error("OPENAPI00009")),
            var (reply, _) => reply,
        });
        var model = await Model(server, Open());
        await model.OpenAsync();
        var selecting = model.SelectPageCommand.ExecuteAsync(CharacterPage.Expiration);
        await Until(() => held.IsAsked);
        Assert.Equal("만료일 정보를 불러오는 중", Assert.IsType<Guide>(model.PageContent).Title);
        held.Release();
        await selecting;
        Assert.Equal("아직 불러온 만료일 정보가 없습니다", Assert.IsType<Guide>(model.PageContent).Title);
        await model.SelectPageCommand.ExecuteAsync(CharacterPage.Hexa);
        Assert.Equal("아직 불러온 HEXA 정보가 없습니다", Assert.IsType<Guide>(model.PageContent).Title);
    }

    private const string HyperStat = """{"use_preset_no":"2","hyper_stat_preset_1":[],"hyper_stat_preset_2":[{"stat_type":"STR","stat_level":3,"stat_increase":"힘 90 증가"}],"hyper_stat_preset_3":[]}""";
    private const string NoAbility = """{"ability_info":[],"ability_preset_1":null,"ability_preset_2":null,"ability_preset_3":null}""";

    private static string Ability(string option) =>
        $$"""{"preset_no":1,"ability_info":[],"ability_preset_1":{"ability_info":[{"ability_grade":"레전드리","ability_value":"{{option}} 20% 증가"}]},"ability_preset_2":null,"ability_preset_3":null}""";

    private static (int, string)? LoadoutReply(string name) => name switch
    {
        "hyper-stat" => (200, HyperStat),
        "ability" => (200, Ability("메소 획득량")),
        "set-effect" => (200, """{"set_effect":[]}"""),
        _ => null,
    };

    [AvaloniaFact]
    public async Task 세팅은_탭을_처음_열_때만_세_건을_받는다()
    {
        var server = Replying(LoadoutReply);
        var store = Open();
        var model = await Model(server, store);
        await model.OpenAsync();
        Assert.Equal(["basic", "stat", "item-equipment"], Calls(server));
        await model.SelectPageCommand.ExecuteAsync(CharacterPage.Loadout);
        var shown = Assert.IsType<LoadoutModel>(model.PageContent);
        Assert.Equal(("하이퍼스탯 2번 · 어빌리티 1번 적용 중", null), (shown.Loadout.ActiveText, shown.Loadout.MissingText));
        await model.RefreshCommand.ExecuteAsync(null);
        await model.SelectPageCommand.ExecuteAsync(CharacterPage.Overview);
        await model.SelectPageCommand.ExecuteAsync(CharacterPage.Loadout);
        Assert.Same(shown, model.PageContent);
        Assert.Equal(["hyper-stat", "ability", "set-effect"], Calls(server).Skip(3));

        // 하루 갱신으로 새로 받은 것은 보고 있는 화면에도 보인다.
        await store.SaveLatestAsync(Stub.Utf8(HyperStat.Replace("\"2\"", "\"3\"")), CharacterResource.HyperStat, "a", DateTimeOffset.UtcNow.AddMinutes(1));
        await model.ReloadAsync();
        Assert.Equal("하이퍼스탯 3번 · 어빌리티 1번 적용 중", Assert.IsType<LoadoutModel>(model.PageContent).Loadout.ActiveText);
    }

    [AvaloniaFact]
    public async Task 세팅은_하나를_받지_못해도_나머지를_보이고_무엇인지_알린다()
    {
        var server = Replying(name => name == "ability" ? (400, Stub.Error("OPENAPI00009")) : LoadoutReply(name));
        var model = await Model(server, Open());
        await model.SelectPageCommand.ExecuteAsync(CharacterPage.Loadout);
        var shown = Assert.IsType<LoadoutModel>(model.PageContent).Loadout;
        Assert.Equal(("하이퍼스탯 2번 적용 중", "받지 못한 자료: 어빌리티"), (shown.ActiveText, shown.MissingText));
        Assert.NotNull(shown.SetEffect);
        Assert.NotNull(model.Notice);
    }

    private static (int, string)? UnionReply(string name) => name switch
    {
        "union" => (200, """{"union_level":8500,"union_grade":"시험 등급"}"""),
        "union-raider" => (200, """{"use_preset_no":1,"union_state_stat":["STR 5 증가"],"union_raider_stat":["STR 9 증가"],"union_state_stat_preset":[{"preset_no":1,"union_state_stat":["STR 5 증가"]}]}"""),
        "union-artifact" => (200, """{"union_artifact_effect":[],"union_artifact_remain_ap":2}"""),
        "union-champion" => (200, """{"champion_badge_total_info":[{"stat":"올스탯 20 증가"}]}"""),
        _ => LoadoutReply(name),
    };

    private static readonly string[] UnionCalls = ["union", "union-raider", "union-artifact", "union-champion"];

    [AvaloniaFact]
    public async Task 유니온은_버튼을_누를_때만_네_건을_받는다()
    {
        using var held = new Held("union-champion");
        var server = Replying(name => held.Reply(name) ?? UnionReply(name));
        var store = Open();
        var model = await Model(server, store);
        await model.OpenAsync();
        await model.SelectPageCommand.ExecuteAsync(CharacterPage.Loadout);
        await model.RefreshCommand.ExecuteAsync(null);
        Assert.DoesNotContain(Calls(server), UnionCalls.Contains);
        var shown = Assert.IsType<LoadoutModel>(model.PageContent);
        Assert.Equal((false, "유니온 받기 · 호출 4건"), (shown.Union.HasContent, shown.FetchUnionText));
        var (subtitle, before) = (model.Subtitle, server.Requests.Count);

        var fetching = model.FetchUnionCommand.ExecuteAsync(null);
        await Until(() => held.IsAsked);
        Assert.Same(shown, model.PageContent);
        Assert.Equal("유니온을 불러오는 중", shown.FetchUnionText);
        Assert.False(model.FetchUnionCommand.CanExecute(null) || model.RefreshCommand.CanExecute(null));
        held.Release();
        await fetching;
        Assert.Equal(UnionCalls, Calls(server).Skip(before));
        // 보던 자리가 남게 같은 화면의 내용만 바꾼다.
        Assert.Same(shown, model.PageContent);
        Assert.Equal((true, null, "유니온 받기 · 호출 4건"), (shown.Union.HasContent, shown.Union.MissingText, shown.FetchUnionText));
        Assert.Equal((subtitle, null), (model.Subtitle, model.Notice));
        Assert.True(model.FetchUnionCommand.CanExecute(null));

        // 15분 안에 다시 누르면 부르지 않고 그렇게 알린다.
        await model.FetchUnionCommand.ExecuteAsync(null);
        Assert.Equal(before + 4, server.Requests.Count);
        Assert.StartsWith("받은 지 15분이 안 돼", model.Notice, StringComparison.Ordinal);

        // 다시 열면 받아 둔 것을 먼저 보이고 부르지 않는다.
        var again = Replying();
        var next = await Model(again, store);
        await next.OpenAsync();
        await next.SelectPageCommand.ExecuteAsync(CharacterPage.Loadout);
        Assert.Equal("레벨 8,500 · 시험 등급", Assert.IsType<LoadoutModel>(next.PageContent).Union.Level?.Value.Text);
        Assert.Empty(again.Requests);
    }

    [AvaloniaTheory]
    // 그 종류만의 오류와 형식이 다른 응답은 나머지를 마저 받고, 한도 초과는 거기서 멈춘다.
    [InlineData(400, "OPENAPI00009", 4, "받지 못한 자료: 유니온 공격대")]
    [InlineData(200, null, 4, "받지 못한 자료: 유니온 공격대")]
    [InlineData(400, "OPENAPI00010", 2, "받지 못한 자료: 유니온 공격대, 유니온 아티팩트, 유니온 챔피언")]
    public async Task 유니온은_하나를_받지_못해도_나머지를_보이고_무엇인지_알린다(int status, string? error, int calls, string expected)
    {
        var server = Replying(name => name == "union-raider" ? (status, error is null ? "{}" : Stub.Error(error)) : UnionReply(name));
        var model = await Model(server, Open());
        await model.SelectPageCommand.ExecuteAsync(CharacterPage.Loadout);
        await model.FetchUnionCommand.ExecuteAsync(null);
        var union = Assert.IsType<LoadoutModel>(model.PageContent).Union;
        Assert.Equal(calls, Calls(server).Count(UnionCalls.Contains));
        Assert.Equal((expected, false, true), (union.MissingText, union.Level is null, union.Raider is null));
        Assert.NotNull(model.Notice);
    }

    [AvaloniaFact]
    public async Task 받아_둔_유니온은_개요의_받지_않은_자료와_조회_시각을_바꾸지_않는다()
    {
        var store = Open();
        var at = DateTimeOffset.UtcNow.AddMinutes(-1);
        await store.SaveLatestAsync(Stub.Utf8(BasicOf(250)), CharacterResource.Basic, "a", at);
        await store.SaveLatestAsync(Stub.Utf8(Stub.FixtureText("stat")), CharacterResource.Stat, "a", at);
        await store.SaveLatestAsync(Stub.Utf8(FullGear), CharacterResource.ItemEquipment, "a", at);
        var before = await Opened();
        await store.SaveLatestAsync(Stub.Utf8(UnionReply("union")!.Value.Item2), CharacterResource.Union, "a", at.AddDays(-3));
        Assert.Equal(before, await Opened());

        async Task<(string, string)> Opened()
        {
            var model = await Model(Replying(), store);
            await model.OpenAsync();
            var overview = Assert.IsType<OverviewModel>(model.Overview);
            return (model.Subtitle, string.Join('|', overview.Diagnostics!.Select(item => item.ToString())));
        }
    }

    /// <summary>저장된 값이 하나라도 있으면 연결 실패 그림을 보이지 않는다.</summary>
    [AvaloniaTheory]
    [InlineData("hyper-stat"), InlineData("ability"), InlineData("set-effect")]
    public async Task 세팅만_받아_두었어도_연결_실패_그림은_보이지_않는다(string saved)
    {
        var isOnline = true;
        var server = new StubTransport(address => !isOnline ? throw new HttpRequestException()
            : address.Resource() == saved && LoadoutReply(saved) is { } reply ? reply : (400, Stub.Error("OPENAPI00009")));
        var model = await Model(server, Open());
        await model.SelectPageCommand.ExecuteAsync(CharacterPage.Loadout);
        isOnline = false;
        await model.SelectPageCommand.ExecuteAsync(CharacterPage.Skills);
        Assert.Equal(GuideArt.None, Assert.IsType<Guide>(model.PageContent).Art);
    }

    [AvaloniaTheory]
    [InlineData(false, "하이퍼스탯, 어빌리티, 세트 효과가 비어 있습니다"), InlineData(true, "아직 불러온 세팅이 없습니다")]
    public async Task 세팅에_보일_것이_없으면_안내를_보인다(bool fails, string expected)
    {
        using var held = new Held("set-effect");
        var server = Replying(name => (held.Reply(name), name) switch
        {
            (_, "hyper-stat") => (200, """{"hyper_stat_preset_1":[],"hyper_stat_preset_2":[],"hyper_stat_preset_3":[]}"""),
            (_, "ability") => (200, NoAbility),
            (_, "set-effect") => fails ? (400, Stub.Error("OPENAPI00009")) : LoadoutReply(name),
            _ => null,
        });
        var model = await Model(server, Open());
        var selecting = model.SelectPageCommand.ExecuteAsync(CharacterPage.Loadout);
        await Until(() => held.IsAsked);
        Assert.Equal("세팅을 불러오는 중", Assert.IsType<Guide>(model.PageContent).Title);
        held.Release();
        await selecting;
        // 비어 왔을 때는 유니온 버튼이 있는 화면에 적는다.
        Assert.Equal(expected, fails ? Assert.IsType<Guide>(model.PageContent).Title : Assert.IsType<LoadoutModel>(model.PageContent).Guide);
    }

    [AvaloniaFact]
    public async Task 기간제_항목이_하나도_없으면_다른_빈_화면과_같은_안내를_보인다()
    {
        var model = await Model(Replying(name => name == "item-equipment" ? (200, FullGear) : null), Open());
        await model.OpenAsync();
        await model.SelectPageCommand.ExecuteAsync(CharacterPage.Expiration);
        Assert.Equal("기간제 항목이 없습니다", Assert.IsType<Guide>(model.PageContent).Title);
    }

    [AvaloniaTheory]
    // 그 차수만의 오류면 나머지를 마저 받고, 한도 초과면 멈추지만 받은 것은 보인다. 한도 초과는 한 번 다시 불러 본 뒤다.
    [InlineData(400, "OPENAPI00009", 11, 12), InlineData(429, "", 2, 4)]
    public async Task 스킬_일부를_받지_못해도_받은_차수는_보인다(int status, string code, int groups, int calls)
    {
        var server = Replying(name => name switch
        {
            "skill-hyperactive" => (status, Stub.Error(code)),
            "link-skill" => (200, """{"character_link_skill":[{"skill_name":"링크","skill_level":1}]}"""),
            _ => null,
        });
        var model = await Model(server, Open());
        await model.SelectPageCommand.ExecuteAsync(CharacterPage.Skills);
        Assert.Equal(groups, model.Skills?.Count);
        Assert.IsType<SkillsModel>(model.PageContent);
        Assert.NotNull(model.Notice);
        Assert.Equal(calls, server.Requests.Count);
    }

    [AvaloniaFact]
    public async Task 스킬은_온_차수부터_보이고_고른_것이_남는다()
    {
        using var held = new Held("skill-hyperactive");
        var model = await Model(Replying(held.Reply), Open());
        var selecting = model.SelectPageCommand.ExecuteAsync(CharacterPage.Skills);
        await Until(() => held.IsAsked);
        await Until(() => model.Skills?.Count == 2);
        var shown = Assert.IsType<SkillsModel>(model.PageContent);
        Assert.Equal(["6차 스킬", "5차 스킬"], shown.Groups.Select(group => group.Title));
        Assert.True(model.IsRefreshing);
        shown.SelectCommand.Execute(model.Skills![1].Skills[0]);
        shown.SelectGroupCommand.Execute("5차 스킬");

        held.Release();
        await selecting;
        Assert.Equal(11, model.Skills?.Count);
        Assert.Same(shown, model.PageContent);
        Assert.Equal(("skill-5", "5차 스킬"), (shown.Selected?.Name, shown.SelectedGroup));
        // "전체"와 차수 열하나.
        Assert.Equal(12, shown.FilterChips.Count);
        Assert.False(model.IsRefreshing);
    }

    [AvaloniaFact]
    public void 다음_레벨은_값이_있을_때만_보인다()
    {
        var skills = new[] { "다음", "", null }.Select((next, index) => new Skill($"스킬 {index}", 1, null, null, next, null)).ToList();
        var model = new SkillsModel([("6차 스킬", skills)]);
        Assert.Equal([true, false, false], skills.Select(skill =>
        {
            model.SelectCommand.Execute(skill);
            return model.HasNextEffect;
        }));
    }

    [AvaloniaFact]
    public void 스킬을_고르면_고른_표시가_달라진_칸만_바뀐다()
    {
        var skills = Enumerable.Range(0, 5).Select(index => new Skill($"스킬 {index}", 1, null, null, null, null)).ToList();
        var model = new SkillsModel([("6차 스킬", skills[..3]), ("5차 스킬", skills[3..])]);
        var (groups, before) = (model.Groups, Cells());
        model.SelectCommand.Execute(skills[4]);
        Assert.Same(groups, model.Groups);
        Assert.Equal(["스킬 0", "스킬 4"], Cells().Where((cell, index) => !ReferenceEquals(cell, before[index])).Select(cell => cell.Name));
        Assert.Equal("스킬 4", Assert.Single(Cells(), cell => cell.IsSelected).Name);

        List<SkillCellModel> Cells() => [.. model.Groups.SelectMany(group => group.Skills)];
    }

    [AvaloniaFact]
    public async Task 저장된_차수_하나가_풀리지_않아도_나머지_스킬은_보인다()
    {
        var store = Open();
        await store.SaveLatestAsync(Stub.Utf8("""{"character_skill":"-"}"""), CharacterResource.Skills(6), "a", DateTimeOffset.UtcNow);
        var model = await Model(Replying(), store);
        await model.SelectPageCommand.ExecuteAsync(CharacterPage.Skills);
        Assert.Equal(10, model.Skills?.Count);
        Assert.NotNull(model.Notice);
    }

    [AvaloniaFact]
    public async Task 장비를_받으면_만료_배지와_점검을_다시_만든다()
    {
        var store = Open();
        var gear = Gear(",\"date_expire\":\"expired\"");
        var model = await Model(Replying(name => name == "item-equipment" ? (200, gear) : null), store);
        await model.OpenAsync();
        Assert.Equal("1", Badge());
        Assert.Contains("만료된 아이템 1개", Diagnostics(model));

        // 개요에서 새로고침해 바뀐 장비가 와도 따라간다.
        var old = DateTimeOffset.UtcNow.AddMinutes(-16);
        await store.SaveLatestAsync(Stub.Utf8(FullGear), CharacterResource.ItemEquipment, "a", old);
        await model.ReloadAsync();
        Assert.Equal("", Badge());
        await model.RefreshCommand.ExecuteAsync(null);
        Assert.Equal("1", Badge());

        string Badge() => model.PageTabs.Single(tab => tab.Page == CharacterPage.Equipment).Badge;
    }

    [AvaloniaTheory]
    [InlineData("", "")]
    [InlineData("pet-equipment", "펫"), InlineData("cashitem-equipment", "캐시"), InlineData("symbol-equipment", "심볼"), InlineData("hexamatrix", "HEXA"), InlineData("scheduler", "오늘 일정")]
    public async Task 받지_않은_자료가_있으면_이상이_없다고_단정하지_않는다(string missing, string name)
    {
        var store = Open();
        await Save(CharacterResource.PetEquipment);
        await Save(CharacterResource.CashItemEquipment);
        await Save(CharacterResource.SymbolEquipment);
        await Save(CharacterResource.HexaMatrix);
        await Save(CharacterResource.Scheduler);
        var model = await Model(Replying(), store);
        await model.OpenAsync();
        // 다 살펴보지 못했으면 이상이 없다는 초록 표시도 하지 않는다.
        var row = Assert.Single(Assert.IsType<OverviewModel>(model.Overview).Diagnostics);
        Assert.Equal(
            missing.Length == 0 ? ("특이 사항 없음", "장비·펫·캐시·심볼·HEXA·일정을 모두 살펴봤습니다.") : ("받은 자료에서는 특이 사항 없음", $"아직 받지 않은 자료: {name}"),
            (row.Title, row.Detail));
        Assert.Equal((missing.Length == 0, false), (row.IsOk, row.IsWarning));

        async Task Save<T>(CharacterResource<T> resource)
        {
            if (resource.Name != missing) await store.SaveLatestAsync(Stub.Utf8("{}"), resource, "a", DateTimeOffset.UtcNow);
        }
    }

    private static RestButton? Rest(CharacterModel model) => Assert.IsType<OverviewModel>(model.PageContent).Diagnostics[^1].Rest;

    [AvaloniaFact]
    public async Task 점검에_빠진_자료만_적힌_수만큼_받고_각_탭은_다시_부르지_않는다()
    {
        var server = Replying();
        var model = await Model(server, Open());
        await model.OpenAsync();
        Assert.Equal("나머지 받기 · 호출 5건", Rest(model)!.Text);
        var opened = server.Requests.Count;
        var (shown, button) = (model.PageContent, Rest(model)!);
        var fetching = model.FetchRestCommand.ExecuteAsync(null);
        // 받는 동안 글만 바뀌고 다시 누를 수 없다.
        Assert.Same(shown, model.PageContent);
        Assert.Equal("불러오는 중", button.Text);
        Assert.False(model.FetchRestCommand.CanExecute(null) || model.RefreshCommand.CanExecute(null));
        await fetching;
        Assert.Equal(["pet-equipment", "cashitem-equipment", "symbol-equipment", "hexamatrix", "character-state"], Calls(server).Skip(opened));
        Assert.Null(Rest(model));
        Assert.Null(model.Notice);
        Assert.DoesNotContain(Diagnostics(model), title => title.StartsWith("아직", StringComparison.Ordinal));
        opened = server.Requests.Count;
        foreach (var page in new[] { CharacterPage.Equipment, CharacterPage.Symbols, CharacterPage.Expiration, CharacterPage.Scheduler, CharacterPage.Hexa }) await model.SelectPageCommand.ExecuteAsync(page);
        // HEXA 스탯은 점검에 쓰지 않아 HEXA 를 열 때 받는다.
        Assert.Equal(["hexamatrix-stat"], Calls(server).Skip(opened));
    }

    [AvaloniaTheory]
    [InlineData(400, "OPENAPI00009", 5, "받지 못한 자료: 펫. 데이터가 아직 준비되지 않았습니다. 잠시 뒤 다시 시도해 주세요.", "나머지 받기 · 호출 1건")]
    [InlineData(400, "OPENAPI00010", 1, "받지 못한 자료: 펫, 캐시, 심볼, HEXA, 오늘 일정. 넥슨 점검 중입니다.", "나머지 받기 · 호출 5건")]
    [InlineData(400, "OPENAPI00005", 1, "받지 못한 자료: 펫, 캐시, 심볼, HEXA, 오늘 일정. API 키가 올바르지 않습니다. 설정에서 키를 확인해 주세요.", "나머지 받기 · 호출 5건")]
    public async Task 하나를_받지_못해도_나머지를_받고_무엇을_왜_받지_못했는지_적는다(int status, string code, int calls, string notice, string left)
    {
        var server = Replying(name => name == "pet-equipment" ? (status, Stub.Error(code)) : null);
        var model = await Model(server, Open());
        await model.OpenAsync();
        var opened = server.Requests.Count;
        await model.FetchRestCommand.ExecuteAsync(null);
        Assert.Equal((calls, notice, left), (server.Requests.Count - opened, model.Notice, Rest(model)!.Text));
        Assert.False(model.IsRefreshing);
    }

    [AvaloniaFact]
    public async Task 나머지를_받다가_다른_캐릭터로_가면_멈추고_돌아오면_남은_것을_받는다()
    {
        CharacterModel model = null!;
        var isLeaving = true;
        var server = Replying(name =>
        {
            if (name == "cashitem-equipment" && isLeaving) model.Leave();
            return null;
        });
        model = await Model(server, Open());
        await model.OpenAsync();
        await model.FetchRestCommand.ExecuteAsync(null);
        Assert.DoesNotContain("symbol-equipment", Calls(server));
        isLeaving = false;
        model.Return();
        await model.OpenAsync();
        Assert.Null(model.Notice);
        Assert.Equal(("나머지 받기 · 호출 3건", true), (Rest(model)!.Text, model.FetchRestCommand.CanExecute(null)));
        await model.FetchRestCommand.ExecuteAsync(null);
        Assert.Null(Rest(model));
        Assert.Single(Calls(server), name => name == "pet-equipment");
    }

    [AvaloniaFact]
    public async Task 비어_온_일정은_이번_주에_받아_둔_것을_지우지_않고_살펴본_것으로_친다()
    {
        var store = Open();
        var saved = GameDate.Containing(DateTimeOffset.UtcNow).BossWeekStart() == GameDate.Containing(DateTimeOffset.UtcNow) ? DateTimeOffset.UtcNow.AddDays(-8) : DateTimeOffset.UtcNow.AddDays(-1);
        await store.SaveLatestAsync(Stub.Utf8(Boss), CharacterResource.Scheduler, "a", saved);
        var model = await Model(Replying(), store);
        await model.OpenAsync();
        await model.FetchRestCommand.ExecuteAsync(null);
        Assert.Null(Rest(model));
        var isThisWeek = WeeklyBossStatus.IsThisWeek(saved, DateTimeOffset.UtcNow);
        Assert.Equal(isThisWeek, (await store.LatestAsync(CharacterResource.Scheduler, "a"))!.Value.Boss.Count == 1);
    }

    [AvaloniaFact]
    public async Task 지난_날짜를_보거나_내_키가_없으면_나머지_받기가_없다()
    {
        var store = Open();
        var day = GameDate.LatestRecorded(DateTimeOffset.UtcNow);
        await store.SaveRecordAsync(Stub.Fixture("basic"), CharacterResource.Basic, "a", day);
        await store.SaveRecordAsync(Stub.Fixture("stat"), CharacterResource.Stat, "a", day);
        var model = await Model(Replying(), store);
        await model.OpenAsync();
        Assert.NotNull(Assert.IsType<OverviewModel>(model.PageContent).Rest);
        await model.ShowDayAsync(day);
        Assert.Null(Assert.IsType<OverviewModel>(model.PageContent).Rest);
        await model.ShowDayAsync(null);
        model.IsManual = true;
        Assert.Equal("나머지 받기 · 호출 4건", Rest(model)!.Text);
    }

    [AvaloniaFact]
    public async Task 닉네임으로_더한_캐릭터는_일정을_부르지_않고_점검에서도_기다리지_않는다()
    {
        var store = Open();
        await store.SaveLatestAsync(Stub.Utf8(Boss), CharacterResource.Scheduler, "a", DateTimeOffset.UtcNow);
        var server = Replying(name => name == "symbol-equipment" ? (200, "{}") : null);
        var model = await Model(server, store);
        model.IsManual = true;
        await model.OpenAsync();
        foreach (var page in new[] { CharacterPage.Symbols, CharacterPage.Hexa, CharacterPage.Expiration, CharacterPage.Scheduler })
        {
            await model.SelectPageCommand.ExecuteAsync(page);
        }
        // 받아 둔 일정이 있어도 보스컷만 보인다.
        Assert.True(Assert.IsType<SchedulerModel>(model.PageContent).IsCutOnly);
        await model.RefreshOldScheduleAsync();
        Assert.DoesNotContain("character-state", Calls(server));

        await model.SelectPageCommand.ExecuteAsync(CharacterPage.Overview);
        Assert.True(model.RefreshCommand.CanExecute(null));
        var row = Assert.Single(Assert.IsType<OverviewModel>(model.Overview).Diagnostics);
        Assert.Equal(("특이 사항 없음", "장비·펫·캐시·심볼·HEXA를 모두 살펴봤습니다."), (row.Title, row.Detail));

        // 계정을 불러와 그 계정의 캐릭터로 밝혀지면 받는다.
        model.IsManual = false;
        await model.SelectPageCommand.ExecuteAsync(CharacterPage.Scheduler);
        Assert.False(Assert.IsType<SchedulerModel>(model.PageContent).IsCutOnly);
    }

    [AvaloniaFact]
    public async Task 일정_탭을_보는_동안_계정의_캐릭터로_밝혀지면_바로_받는다()
    {
        var server = Replying(name => name == "character-state" ? (200, Boss) : null);
        var model = await Model(server, Open());
        model.IsManual = true;
        await model.OpenAsync();
        await model.SelectPageCommand.ExecuteAsync(CharacterPage.Scheduler);
        Assert.True(Assert.IsType<SchedulerModel>(model.PageContent).IsCutOnly);
        model.IsManual = false;
        await Until(() => model.PageContent is SchedulerModel { IsCutOnly: false });
        Assert.Single(Calls(server), "character-state");
    }

    [AvaloniaFact]
    public async Task 어제_받은_일정만_있으면_이상이_없다고_단정하지_않는다()
    {
        var store = Open();
        var model = await Model(Replying(name => name == "symbol-equipment" ? (200, "{}") : null), store);
        await model.OpenAsync();
        foreach (var page in new[] { CharacterPage.Symbols, CharacterPage.Hexa, CharacterPage.Expiration, CharacterPage.Scheduler })
        {
            await model.SelectPageCommand.ExecuteAsync(page);
        }
        Assert.Equal(["특이 사항 없음"], Diagnostics(model));
        await store.SaveLatestAsync(Stub.Utf8("{}"), CharacterResource.Scheduler, "a", DateTimeOffset.UtcNow.AddDays(-1));
        await model.ReloadAsync();
        Assert.Equal(["받은 자료에서는 특이 사항 없음"], Diagnostics(model));
    }

    [AvaloniaFact]
    public async Task 보스컷은_받은_스탯으로_저절로_나오고_강해지면_바뀐다()
    {
        const string bosses = """{"boss_contents":[{"content_name":"스우","difficulty":"hard","cycle":"bossWeekly"}]}""";
        static string Stats(int power) =>
            $$"""{"final_stat":[{"stat_name":"방어율 무시","stat_value":"92.00"},{"stat_name":"아케인포스","stat_value":"900"},{"stat_name":"어센틱포스","stat_value":"0"},{"stat_name":"전투력","stat_value":"{{power}}"}]}""";
        var store = Open();
        await store.SaveLatestAsync(Stub.Utf8(bosses), CharacterResource.Scheduler, "a", DateTimeOffset.UtcNow);
        await store.SaveLatestAsync(Stub.Utf8(Stub.FixtureText("basic")), CharacterResource.Basic, "a", DateTimeOffset.UtcNow.AddMinutes(-5));
        await store.SaveLatestAsync(Stub.Utf8(Stats(1_000_000)), CharacterResource.Stat, "a", DateTimeOffset.UtcNow.AddMinutes(-5));
        var model = await Model(Replying(), store);
        await model.OpenAsync();
        await model.SelectPageCommand.ExecuteAsync(CharacterPage.Scheduler);
        var content = Assert.IsType<SchedulerModel>(model.PageContent);
        var before = Cell();
        Assert.Equal(["부족", "부족"], before.Rows.Select(row => row.Text));

        await store.SaveLatestAsync(Stub.Utf8(Stats(900_000_000)), CharacterResource.Stat, "a", DateTimeOffset.UtcNow);
        await model.ReloadAsync();
        Assert.Same(content, model.PageContent);
        Assert.Equal(["넉넉함", "넉넉함"], Cell().Rows.Select(row => row.Text));
        // 필요 전투력은 내 전투력이 아니라 레벨·방어율 무시·포스로 정해진다.
        Assert.Equal(before.Rows.Select(row => row.Range), Cell().Rows.Select(row => row.Range));

        BossCutCell Cell() => content.Sections.Single().Entries.Single().Cut!;
    }

    [AvaloniaFact]
    public async Task 받아_둔_장비가_있으면_보스컷이_거기서_공격력_퍼센트를_읽고_새로_부르지_않는다()
    {
        var store = Open();
        await store.SaveLatestAsync(Stub.Utf8(Boss), CharacterResource.Scheduler, "a", DateTimeOffset.UtcNow);
        await store.SaveLatestAsync(Stub.Fixture("basic"), CharacterResource.Basic, "a", DateTimeOffset.UtcNow);
        await store.SaveLatestAsync(Stub.Fixture("stat"), CharacterResource.Stat, "a", DateTimeOffset.UtcNow);
        var server = Replying();
        var model = await Model(server, store);
        await model.SelectPageCommand.ExecuteAsync(CharacterPage.Scheduler);
        var content = Assert.IsType<SchedulerModel>(model.PageContent);
        Assert.Equal("공격력% 80%로 가정", Text());
        Assert.DoesNotContain("item-equipment", Calls(server));

        await store.SaveLatestAsync(Stub.Utf8(Gear(",\"potential_option_1\":\"공격력 +5%\"")), CharacterResource.ItemEquipment, "a", DateTimeOffset.UtcNow);
        await model.SelectPageCommand.ExecuteAsync(CharacterPage.Skills);
        await model.SelectPageCommand.ExecuteAsync(CharacterPage.Scheduler);
        Assert.Same(content, model.PageContent);
        Assert.Equal("장비에서 읽은 공격력% 5%", Text());
        Assert.DoesNotContain("item-equipment", Calls(server));

        string? Text() => ((SchedulerModel)model.PageContent).Sections.Single().Cut?.AttackPercentText;
    }

    [AvaloniaFact]
    public async Task 사냥_어빌리티를_받아_두었으면_보스컷에_한_줄_적고_새로_부르지_않는다()
    {
        var store = Open();
        var server = Replying(name => name == "character-state" ? (200, Boss) : null);
        var model = await Model(server, store);
        await model.OpenAsync();
        await model.SelectPageCommand.ExecuteAsync(CharacterPage.Scheduler);
        Assert.Null(HuntingText());
        Assert.DoesNotContain("ability", Calls(server));

        await store.SaveLatestAsync(Stub.Utf8(Ability("메소 획득량")), CharacterResource.Ability, "a", DateTimeOffset.UtcNow);
        await model.SelectPageCommand.ExecuteAsync(CharacterPage.Overview);
        await model.SelectPageCommand.ExecuteAsync(CharacterPage.Scheduler);
        Assert.Equal("어빌리티에 메소 획득량이 있어 사냥 세팅일 수 있습니다", HuntingText());
        Assert.DoesNotContain("ability", Calls(server));

        // 개요의 다음 목표 보스에도 같은 글이 나온다.
        await model.SelectPageCommand.ExecuteAsync(CharacterPage.Overview);
        var overview = Assert.IsType<OverviewModel>(model.PageContent);
        Assert.Equal(("어빌리티에 메소 획득량이 있어 사냥 세팅일 수 있습니다", "이 전투력대에서 혼자 잡은 기록이 적어 덜 정확합니다"), (overview.HuntingText, overview.NextBoss!.Warning));
        await store.SaveLatestAsync(Stub.Utf8(Ability("크리티컬 확률")), CharacterResource.Ability, "a", DateTimeOffset.UtcNow.AddMinutes(1));
        await model.ReloadAsync();
        Assert.Null(Assert.IsType<OverviewModel>(model.PageContent).HuntingText);
        Assert.DoesNotContain("ability", Calls(server));

        string? HuntingText() => Assert.IsType<SchedulerModel>(model.PageContent).Sections.Single().HuntingText;
    }

    [AvaloniaTheory]
    [InlineData(1, true), InlineData(0, false)]
    public async Task 어제_받은_일정은_쓰지_않고_탭을_열면_다시_받는다(int daysAgo, bool isOld)
    {
        var store = Open();
        await store.SaveLatestAsync(Stub.Utf8(Boss), CharacterResource.Scheduler, "a", DateTimeOffset.UtcNow.AddDays(-daysAgo));
        var server = Replying(name => name == "character-state" ? (200, Boss.Replace(":3,", ":4,", StringComparison.Ordinal)) : null);
        var model = await Model(server, store);
        await model.OpenAsync();
        Assert.Equal(!isOld, Summary().Contains("3 / 12", StringComparison.Ordinal));
        Assert.Equal(!isOld, Diagnostics(model).Contains("주간 보스 결정석 9개 남음"));

        await model.SelectPageCommand.ExecuteAsync(CharacterPage.Scheduler);
        Assert.Equal(isOld, Calls(server).Contains("character-state"));
        Assert.Equal($"주간 보스 결정석 {(isOld ? 4 : 3)} / 12", Assert.IsType<SchedulerModel>(model.PageContent).CrystalSummary);
        Assert.Contains(isOld ? "4 / 12" : "3 / 12", Summary());

        string Summary() => Assert.IsType<OverviewModel>(model.Overview).Banner.SummaryText!;
    }

    [AvaloniaTheory]
    // 앞선 시계로 받은 뒤 시계를 바로잡으면 받은 때가 앞날로 남는다.
    [InlineData(20, true), InlineData(5, false), InlineData(-20, true)]
    public async Task 일정_탭을_열거나_창으로_돌아오면_오래된_일정만_다시_받는다(int minutesAgo, bool isOld)
    {
        var store = Open();
        if (await SaveToday(store, minutesAgo) is not { } savedAt) return;
        var server = Replying(name => name == "character-state" ? (200, Boss.Replace(":3,", ":4,", StringComparison.Ordinal)) : null);
        var model = await Model(server, store);
        await model.OpenAsync();
        // 다른 탭을 보고 있으면 창으로 돌아와도 받지 않는다.
        await model.RefreshOldScheduleAsync();
        Assert.Empty(Calls(server));

        await model.SelectPageCommand.ExecuteAsync(CharacterPage.Scheduler);
        Assert.Equal(isOld ? ["character-state"] : [], Calls(server));
        Assert.Equal($"주간 보스 결정석 {(isOld ? 4 : 3)} / 12", Assert.IsType<SchedulerModel>(model.PageContent).CrystalSummary);
        Assert.Null(model.Notice);

        // 방금 불러 봤으면 창을 오갈 때마다 부르지 않는다.
        await store.SaveLatestAsync(Stub.Utf8(Boss), CharacterResource.Scheduler, "a", savedAt);
        await model.ReloadAsync();
        await model.RefreshOldScheduleAsync();
        Assert.Equal(isOld ? 1 : 0, Calls(server).Count());
    }

    [AvaloniaTheory]
    [InlineData(400, true), InlineData(200, false)]
    public async Task 오래된_일정을_받지_못하거나_비어_와도_보이던_일정이_남는다(int status, bool isNoticed)
    {
        var store = Open();
        if (await SaveToday(store, 20) is null) return;
        var server = Replying(name => name == "character-state" ? (status, status == 200 ? "{}" : Stub.Error("OPENAPI00009")) : null);
        var model = await Model(server, store);
        await model.OpenAsync();
        await model.SelectPageCommand.ExecuteAsync(CharacterPage.Scheduler);
        var content = Assert.IsType<SchedulerModel>(model.PageContent);
        Assert.Equal("주간 보스 결정석 3 / 12", content.CrystalSummary);
        Assert.Equal(isNoticed, model.Notice is not null);
        await model.RefreshOldScheduleAsync();
        Assert.Equal(["character-state"], Calls(server));
        Assert.Same(content, model.PageContent);
    }

    [AvaloniaTheory]
    [InlineData(true), InlineData(false)]
    public async Task 날이_바뀐_뒤_비어_온_일정은_탭에_빈_것으로_보이고_이번_주의_것만_저장소에_남긴다(bool isThisWeek)
    {
        var store = Open();
        var now = DateTimeOffset.UtcNow;
        var week = GameDate.Containing(now).BossWeekStart();
        Assert.SkipWhen(isThisWeek && week == GameDate.Containing(now), "이번 주의 첫날에는 앞날이 없다");
        await store.SaveLatestAsync(Stub.Utf8(Boss), CharacterResource.Scheduler, "a", isThisWeek ? week.Start : week.Start.AddMinutes(-1));
        var server = Replying(name => name == "character-state" ? (200, "{}") : null);
        var model = await Model(server, store);
        await model.OpenAsync();
        await model.SelectPageCommand.ExecuteAsync(CharacterPage.Scheduler);
        // 어제의 완료 표시 대신 표의 보스로 보스컷만 보인다.
        var shown = Assert.IsType<SchedulerModel>(model.PageContent);
        Assert.Equal(("보스컷", null), (shown.Sections.Single().Title, shown.CrystalSummary));
        Assert.StartsWith($"{now.ToLocalTime():M월 d일}", model.Subtitle);
        Assert.Equal(!isThisWeek, (await store.LatestAsync(CharacterResource.Scheduler, "a"))!.Value.IsEmpty);
        // 창으로 돌아와도 15분 안에는 부르지 않는다.
        await model.RefreshOldScheduleAsync();
        Assert.Single(Calls(server), "character-state");
        // 새로고침을 누르면 서버 값을 따른다.
        await model.RefreshCommand.ExecuteAsync(null);
        Assert.True((await store.LatestAsync(CharacterResource.Scheduler, "a"))!.Value.IsEmpty);
    }

    [AvaloniaFact]
    public async Task 차례를_기다리다_탭을_떠났으면_다시_열_때_일정을_받는다()
    {
        var store = Open();
        if (await SaveToday(store, 20) is null) return;
        using var held = new Held("symbol-equipment");
        var server = Replying(held.Reply);
        var model = await Model(server, store);
        await model.OpenAsync();
        var symbols = model.SelectPageCommand.ExecuteAsync(CharacterPage.Symbols);
        await Until(() => held.IsAsked);
        var waiting = model.SelectPageCommand.ExecuteAsync(CharacterPage.Scheduler);
        await model.SelectPageCommand.ExecuteAsync(CharacterPage.Overview);
        held.Release();
        await Task.WhenAll(symbols, waiting);
        Assert.DoesNotContain("character-state", Calls(server));
        await model.SelectPageCommand.ExecuteAsync(CharacterPage.Scheduler);
        Assert.Contains("character-state", Calls(server));
    }

    [AvaloniaFact]
    public async Task 오늘_받은_일정이_없을_때도_실패하면_창을_오갈_때마다_부르지_않는다()
    {
        var server = Replying(name => name == "character-state" ? (400, Stub.Error("OPENAPI00009")) : null);
        var model = await Model(server, Open());
        await model.OpenAsync();
        await model.SelectPageCommand.ExecuteAsync(CharacterPage.Scheduler);
        await model.RefreshOldScheduleAsync();
        Assert.Single(Calls(server), "character-state");
    }

    [AvaloniaFact]
    public async Task 앞선_시계로_불러_본_일정은_시계를_바로잡으면_다시_부른다()
    {
        var server = Replying(name => name == "character-state" ? (400, Stub.Error("OPENAPI00009")) : null);
        var model = await Model(server, Open());
        await model.OpenAsync();
        await model.SelectPageCommand.ExecuteAsync(CharacterPage.Scheduler);
        // 시계를 돌릴 길이 없어, 불러 본 때를 앞날로 적는다.
        typeof(CharacterModel).GetField("scheduleTriedAt", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(model, DateTimeOffset.UtcNow.AddMinutes(20));
        await model.RefreshOldScheduleAsync();
        Assert.Equal(2, Calls(server).Count(name => name == "character-state"));
    }

    /// <summary>개요와 일정을 몇 분 전에 받아 둔 것으로 한다. 그때가 오늘이 아니면(자정 앞뒤) 시험할 수 없어 null.</summary>
    private static async Task<DateTimeOffset?> SaveToday(SnapshotStore store, int minutesAgo)
    {
        var savedAt = DateTimeOffset.UtcNow.AddMinutes(-minutesAgo);
        if (GameDate.Containing(savedAt) != GameDate.Containing(DateTimeOffset.UtcNow)) return null;
        await store.SaveLatestAsync(Stub.Utf8(Stub.FixtureText("basic")), CharacterResource.Basic, "a", savedAt);
        await store.SaveLatestAsync(Stub.Utf8(Stub.FixtureText("stat")), CharacterResource.Stat, "a", savedAt);
        await store.SaveLatestAsync(Stub.Utf8(FullGear), CharacterResource.ItemEquipment, "a", savedAt);
        await store.SaveLatestAsync(Stub.Utf8(Boss), CharacterResource.Scheduler, "a", savedAt);
        return savedAt;
    }

    [AvaloniaFact]
    public async Task 조회_시각은_보고_있는_탭의_자료를_받은_때다()
    {
        var store = Open();
        var now = DateTimeOffset.UtcNow;
        await Save(CharacterResource.Basic, Stub.FixtureText("basic"), 1);
        await Save(CharacterResource.Stat, Stub.FixtureText("stat"), 2);
        await Save(CharacterResource.ItemEquipment, FullGear, 3);
        await Save(CharacterResource.PetEquipment, "{}", 4);
        await Save(CharacterResource.CashItemEquipment, "{}", 1);
        await Save(CharacterResource.SymbolEquipment, "{}", 5);
        await Save(CharacterResource.HexaMatrix, "{}", 6);
        await Save(CharacterResource.HexaMatrixStat, "{}", 1);
        await Save(CharacterResource.HyperStat, HyperStat, 1);
        await Save(CharacterResource.Ability, NoAbility, 8);
        await Save(CharacterResource.SetEffect, """{"set_effect":[]}""", 1);
        foreach (var grade in Core.Sync.SnapshotLoader.AllSkillGradeKeys) await Save(CharacterResource.Skills(grade), "{}", grade == "3" ? 7 : 1);
        await Save(CharacterResource.LinkSkills, "{}", 1);
        var model = await Model(Replying(), store);
        await model.OpenAsync();

        // 여럿이면 가장 오래된 것이고, 날짜별 기록을 보는 탭에는 없다.
        (CharacterPage Page, int? DaysAgo)[] expected =
        [
            (CharacterPage.Equipment, 3), (CharacterPage.Skills, 7), (CharacterPage.Symbols, 5), (CharacterPage.Hexa, 6),
            (CharacterPage.Loadout, 8), (CharacterPage.Expiration, 4), (CharacterPage.Growth, null), (CharacterPage.History, null), (CharacterPage.Overview, 2),
        ];
        foreach (var (page, daysAgo) in expected)
        {
            await model.SelectPageCommand.ExecuteAsync(page);
            Assert.Equal((page, daysAgo is { } days ? $"{now.AddDays(-days).ToLocalTime():M월 d일 HH:mm} 조회" : ""), (page, model.Subtitle));
            // 개요는 배너를 제 화면에 두고, 나머지는 얇은 배너를 쓴다. 시각은 어느 배너에나 적는다.
            Assert.Equal(page == CharacterPage.Overview, model.Banner is null);
            Assert.Equal(model.Subtitle, (model.Banner ?? Assert.IsType<OverviewModel>(model.PageContent).Banner).Note);
        }
        await model.ShowDayAsync(GameDate.Containing(now.AddDays(-10)));
        Assert.Equal("", model.Subtitle);

        Task Save<T>(CharacterResource<T> resource, string body, int daysAgo) => store.SaveLatestAsync(Stub.Utf8(body), resource, "a", now.AddDays(-daysAgo));
    }

    private const string Schedule = """{"boss_contents":[{"content_name":"시험 보스","now_count":0}]}""";

    private static string BasicOf(int level, string job = "아란") =>
        $$"""{"character_name":"시험","world_name":"스카니아","character_class":"{{job}}","character_level":{{level}}}""";

    /// <summary>개요와 다른 탭에 쓰는 것을 모두 받아 둔다.</summary>
    private static async Task SaveAll(SnapshotStore store, DateTimeOffset at, int level = 250, string? broken = null)
    {
        await Save(CharacterResource.Basic, BasicOf(level));
        await Save(CharacterResource.Stat, Stub.FixtureText("stat"), """{"final_stat":"-"}""");
        await Save(CharacterResource.ItemEquipment, FullGear);
        await Save(CharacterResource.SymbolEquipment, """{"symbol":[{"symbol_name":"아케인심볼 : 가","symbol_force":10}]}""", """{"symbol":"-"}""");
        await Save(CharacterResource.HexaMatrix, "{}");
        await Save(CharacterResource.HexaMatrixStat, "{}");
        await Save(CharacterResource.HyperStat, HyperStat);
        await Save(CharacterResource.Ability, NoAbility);
        await Save(CharacterResource.SetEffect, """{"set_effect":[]}""");
        await Save(CharacterResource.Scheduler, Schedule, """{"boss_contents":"-"}""");
        await Save(CharacterResource.PetEquipment, "{}");
        await Save(CharacterResource.CashItemEquipment, "{}");

        Task Save<T>(CharacterResource<T> resource, string body, string wrong = "") =>
            store.SaveLatestAsync(Stub.Utf8(resource.Name == broken ? wrong : body), resource, "a", at);
    }

    /// <summary>보인 개요를 차례로 모은다.</summary>
    private static List<OverviewModel> Shown(CharacterModel model)
    {
        var shown = new List<OverviewModel>();
        model.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(CharacterModel.PageContent) && model.PageContent is OverviewModel now && !shown.Contains(now)) shown.Add(now);
        };
        return shown;
    }

    private static int? Level(CharacterModel model) => (model.ActiveBasic ?? model.Basic?.Value)?.Level;

    [AvaloniaFact]
    public async Task 저장된_것을_열거나_다시_읽을_때_개요를_한_번만_만든다()
    {
        var store = Open();
        await SaveAll(store, DateTimeOffset.UtcNow.AddMinutes(-2));
        var server = Replying();
        var model = await Model(server, store);
        var shown = Shown(model);
        var names = new List<string?>();
        model.PropertyChanged += (_, e) => names.Add(e.PropertyName);
        await model.OpenAsync();
        Assert.Same(Assert.Single(shown), model.PageContent);
        // 목록은 이 이름을 보고 다시 읽는다.
        Assert.Single(names, nameof(CharacterModel.Basic));

        await SaveAll(store, DateTimeOffset.UtcNow.AddMinutes(-1), level: 251);
        await model.ReloadAsync();
        Assert.Equal(2, shown.Count);
        Assert.Same(shown[1], model.PageContent);
        Assert.Equal(251, Level(model));
        Assert.Empty(server.Requests);
    }

    [AvaloniaTheory]
    // 개요에 꼭 있어야 하는 것이면 알리고, 곁들이는 것이면 알리지 않고 넘어간다.
    [InlineData("stat", true), InlineData("symbol-equipment", false), InlineData("scheduler", false)]
    public async Task 저장된_것_하나를_읽지_못해도_나머지는_보인다(string broken, bool isNoticed)
    {
        var store = Open();
        await SaveAll(store, DateTimeOffset.UtcNow, broken: broken);
        var server = Replying();
        var model = await Model(server, store);
        await model.OpenAsync();
        Assert.Equal(isNoticed, model.Notice is not null);
        Assert.Empty(server.Requests);
        Assert.Equal(broken, Assert.Single(new (string Name, object? Value)[]
        {
            ("basic", model.Basic), ("stat", model.Stat), ("item-equipment", model.Equipment), ("symbol-equipment", model.Symbols), ("hexamatrix", model.HexaMatrix),
            ("hexamatrix-stat", model.HexaStat), ("hyper-stat", model.HyperStat), ("ability", model.Ability), ("set-effect", model.SetEffect),
            ("scheduler", model.Scheduler), ("pet-equipment", model.Pets), ("cashitem-equipment", model.Cash),
        }, item => item.Value is null).Name);
    }

    [AvaloniaFact]
    public async Task 닉네임으로_더한_캐릭터는_저장된_일정이_풀리지_않아도_알리지_않는다()
    {
        var store = Open();
        await SaveAll(store, DateTimeOffset.UtcNow, broken: "scheduler");
        var model = await Model(Replying(), store);
        model.IsManual = true;
        await model.OpenAsync();
        await model.SelectPageCommand.ExecuteAsync(CharacterPage.Scheduler);
        Assert.Null(model.Notice);
    }

    [AvaloniaTheory]
    [InlineData(true, false), InlineData(true, true), InlineData(false, false), InlineData(false, true)]
    public async Task 읽는_사이_누구의_캐릭터인지_밝혀지면_일정은_그것을_따른다(bool isManual, bool isReloading)
    {
        var store = Open();
        await SaveAll(store, DateTimeOffset.UtcNow);
        var model = await Model(Replying(), store);
        model.IsManual = !isManual;
        if (isReloading) await model.OpenAsync();
        using var release = new ManualResetEventSlim();
        var busy = store.ReadLatestAsync("a", _ => release.Wait(Limit));
        var reading = isReloading ? model.ReloadAsync() : model.OpenAsync();
        model.IsManual = isManual;
        release.Set();
        await reading;
        Assert.True(await busy);
        Assert.Equal(isManual, model.Scheduler is null);
    }

    [AvaloniaFact]
    public async Task 받는_사이_저장된_것을_다시_읽어도_새로_받은_값이_남는다()
    {
        var store = Open();
        await SaveAll(store, DateTimeOffset.UtcNow.AddMinutes(-20));
        using var held = new Held("stat");
        var model = await Model(Replying(name => name == "basic" ? (200, BasicOf(260, "비숍")) : held.Reply(name)), store);
        await model.OpenAsync();
        var refreshing = model.RefreshCommand.ExecuteAsync(null);
        await Until(() => held.IsAsked);
        var reloading = model.ReloadAsync();
        held.Release();
        await Task.WhenAll(refreshing, reloading);
        Assert.Equal(260, Level(model));
        Assert.Equal("비숍", Assert.IsType<OverviewModel>(model.PageContent).Banner.Job);
        await model.ReloadAsync();
        Assert.Equal(260, Level(model));
    }

    private static readonly SavedDummy Dummy = new(new DummyEntry("12조", "2분"), Stub.Day("2026-12-28"), new DummyState(12_345_678, 90, new DamageStats(1_500, 250, 40)));

    private static DpsLine? Dps(CharacterModel model) => Assert.IsType<OverviewModel>(model.PageContent).Banner.Dps;

    [AvaloniaTheory]
    [InlineData(false), InlineData(true)]
    public async Task 개요에_실전_예상_DPS_를_두고_허수딜_기록이_있으면_처음부터_그것을_둔다(bool isManual)
    {
        var store = Open();
        await SaveAll(store, DateTimeOffset.UtcNow);
        var server = Replying();
        var model = await Model(server, store);
        model.IsManual = isManual;
        await model.OpenAsync();
        Assert.Equal(DpsLine.Expected(12_345_678), Dps(model));

        // 보는 사이에 저장하거나 지운 것은 다시 읽으면 바뀐다.
        await store.SaveDummyAsync("a", Dummy);
        await model.ReloadAsync();
        Assert.StartsWith("내 허수딜 1,000억 · ", Dps(model)!.Text);
        await store.RemoveDummyAsync("a");
        await model.ReloadAsync();
        Assert.StartsWith("실전 예상 DPS ", Dps(model)!.Text);

        await store.SaveDummyAsync("a", Dummy);
        var reopened = await Model(server, store);
        reopened.IsManual = isManual;
        var shown = Shown(reopened);
        await reopened.OpenAsync();
        Assert.StartsWith("내 허수딜 ", Assert.Single(shown).Banner.Dps!.Text);
        Assert.Empty(server.Requests);
    }

    [AvaloniaTheory]
    // 스탯만 깨졌으면 손으로 적은 값은 살린다.
    [InlineData("state = '{'", "내 허수딜 1,000억 · "), InlineData("date = '어제'", "실전 예상 DPS "), InlineData("damage = '많이'", "실전 예상 DPS "), InlineData("time = x'FFFF'", "실전 예상 DPS ")]
    public async Task 허수딜_기록을_읽지_못해도_개요는_열리고_알리지_않는다(string broken, string expected)
    {
        var store = Open();
        await SaveAll(store, DateTimeOffset.UtcNow);
        await store.SaveDummyAsync("a", Dummy);
        using (var database = new SqliteDatabase(File)) database.Execute($"UPDATE dummy_damage SET {broken}");
        var model = await Model(Replying(), store);
        await model.OpenAsync();
        Assert.StartsWith(expected, Dps(model)!.Text);
        Assert.Equal(expected.StartsWith('내'), Dps(model)!.Help.Contains("잴 때의 전투력을 몰라"));
        Assert.Null(model.Notice);
    }

    [AvaloniaFact]
    public async Task 전투력을_읽지_못하면_허수딜_기록이_있을_때만_줄을_둔다()
    {
        var store = Open();
        await SaveAll(store, DateTimeOffset.UtcNow.AddMinutes(-1));
        await store.SaveLatestAsync(Stub.Utf8(Stub.FixtureText("stat").Replace("\"전투력\"", "\"모르는 스탯\"")), CharacterResource.Stat, "a", DateTimeOffset.UtcNow);
        var model = await Model(Replying(), store);
        await model.OpenAsync();
        Assert.Null(Dps(model));
        await store.SaveDummyAsync("a", Dummy);
        await model.ReloadAsync();
        Assert.StartsWith("내 허수딜 1,000억 · ", Dps(model)!.Text);
    }

    [AvaloniaFact]
    public async Task 다른_탭에서_물약을_바꾸면_개요의_도핑한_값도_바뀐다()
    {
        var store = Open();
        await SaveAll(store, DateTimeOffset.UtcNow);
        await store.SaveDummyAsync("a", Dummy);
        var model = await Model(Replying(), store);
        await model.OpenAsync();
        var before = model.PageContent;
        Assert.Contains("도핑 적용 ", Dps(model)!.Help);
        await model.SelectPageCommand.ExecuteAsync(CharacterPage.Equipment);
        await model.SelectPageCommand.ExecuteAsync(CharacterPage.Overview);
        Assert.Same(before, model.PageContent);

        await model.SelectPageCommand.ExecuteAsync(CharacterPage.Equipment);
        model.Settings.Potions = ["great-hero"];
        await model.SelectPageCommand.ExecuteAsync(CharacterPage.Overview);
        Assert.Contains("\n도핑 적용 1,029억 (노도핑보다 +2.9%)\n", Dps(model)!.Help);
    }

    [AvaloniaFact]
    public async Task 이날_보기를_오가도_옛_값이_남지_않는다()
    {
        var store = Open();
        await SaveAll(store, DateTimeOffset.UtcNow.AddMinutes(-2));
        var day = GameDate.Containing(DateTimeOffset.UtcNow.AddDays(-10));
        await store.SaveRecordAsync(Stub.Utf8(BasicOf(240)), CharacterResource.Basic, "a", day);
        await store.SaveRecordAsync(Stub.Fixture("stat"), CharacterResource.Stat, "a", day);
        await store.SaveRecordAsync(Stub.Utf8(FullGear), CharacterResource.ItemEquipment, "a", day);
        await store.SaveDummyAsync("a", Dummy);
        var model = await Model(Replying(), store);
        await model.OpenAsync();
        var today = model.PageContent;
        await model.ShowDayAsync(day);
        var then = Assert.IsType<OverviewModel>(model.PageContent);
        Assert.Equal((240, false, ""), (Level(model), then.HasDiagnostics, then.Banner.Note));
        Assert.Null(then.Banner.Dps);

        // 그날을 보는 사이에 온 새 값은 그날의 화면을 바꾸지 않고, 돌아오면 보인다.
        await SaveAll(store, DateTimeOffset.UtcNow.AddMinutes(-1), level: 251);
        await model.ReloadAsync();
        Assert.Equal(240, Level(model));
        await model.ShowDayAsync(null);
        Assert.Equal(251, Level(model));
        Assert.NotSame(today, model.PageContent);
        Assert.True(Assert.IsType<OverviewModel>(model.PageContent).HasDiagnostics);
        Assert.StartsWith("내 허수딜 ", Dps(model)!.Text);
        await model.ShowDayAsync(day);
        Assert.Equal(240, Level(model));
    }

    [AvaloniaFact]
    public async Task 덜_받은_날을_열어_본_뒤_마저_받으면_그날과_옆_날이_다_보인다()
    {
        var store = Open();
        var (day, before) = (GameDate.Containing(DateTimeOffset.UtcNow.AddDays(-10)), GameDate.Containing(DateTimeOffset.UtcNow.AddDays(-11)));
        await store.SaveRecordAsync(Stub.Utf8(BasicOf(241)), CharacterResource.Basic, "a", day);
        await store.SaveRecordAsync(Stub.Utf8(BasicOf(240)), CharacterResource.Basic, "a", before);
        var model = await Model(Replying(), store);
        await model.ShowDayAsync(day);
        Assert.IsType<Guide>(model.PageContent);

        foreach (var date in new[] { day, before })
        {
            await store.SaveRecordAsync(Stub.Fixture("stat"), CharacterResource.Stat, "a", date);
            await store.SaveRecordAsync(Stub.Utf8(FullGear), CharacterResource.ItemEquipment, "a", date);
        }
        await model.ShowEarlierDayCommand.ExecuteAsync(null);
        Assert.IsType<OverviewModel>(model.PageContent);
        await model.ShowDayAsync(null);
        await model.ShowDayAsync(day);
        Assert.IsType<OverviewModel>(model.PageContent);
        await model.SelectPageCommand.ExecuteAsync(CharacterPage.Equipment);
        Assert.IsType<EquipmentModel>(model.PageContent);
    }

    [AvaloniaTheory]
    [InlineData(nameof(CharacterPage.Overview), typeof(OverviewModel)), InlineData(nameof(CharacterPage.Equipment), typeof(EquipmentModel))]
    public async Task 덜_받은_날을_연_채_마저_받고_탭으로_돌아와도_보인다(string page, Type content)
    {
        var store = Open();
        var day = GameDate.Containing(DateTimeOffset.UtcNow.AddDays(-10));
        await store.SaveRecordAsync(Stub.Utf8(BasicOf(241)), CharacterResource.Basic, "a", day);
        var model = await Model(Replying(), store);
        await model.ShowDayAsync(day);
        await model.SelectPageCommand.ExecuteAsync(CharacterPage.History);
        await store.SaveRecordAsync(Stub.Fixture("stat"), CharacterResource.Stat, "a", day);
        await store.SaveRecordAsync(Stub.Utf8(FullGear), CharacterResource.ItemEquipment, "a", day);
        await model.SelectPageCommand.ExecuteAsync(Enum.Parse<CharacterPage>(page));
        Assert.IsType(content, model.PageContent);
        Assert.True(model.ShowsDayBar);
    }

    [AvaloniaFact]
    public async Task 새_값이_오거나_날을_옮겨도_고른_장비_칸과_프리셋이_남는다()
    {
        static string Presets(int active, string second = "모자") =>
            $$"""{"preset_no":{{active}},"item_equipment":[],"item_equipment_preset_1":[{{Item("모자")}}],"item_equipment_preset_2":[{{Item(second)}}],"item_equipment_preset_3":[{{Item("모자")}}]}""";
        static string Item(string slot) => $$"""{"item_equipment_slot":"{{slot}}","item_name":"{{slot}}"}""";
        // 가운데 날의 장비는 비어 왔고, 첫날에는 프리셋이 없었다.
        var store = Open();
        var today = GameDate.Containing(DateTimeOffset.UtcNow);
        foreach (var (daysAgo, gear) in new[] { (3, $$"""{"item_equipment":[{{Item("모자")}}]}"""), (2, """{"item_equipment":null}"""), (1, Presets(1)) })
        {
            await store.SaveRecordAsync(Stub.Utf8(BasicOf(240)), CharacterResource.Basic, "a", today.AddDays(-daysAgo));
            await store.SaveRecordAsync(Stub.Utf8(gear), CharacterResource.ItemEquipment, "a", today.AddDays(-daysAgo));
        }
        await Receive(Presets(1), minutesAgo: 9);
        var model = await Model(Replying(), store);
        await model.OpenAsync();
        await model.SelectPageCommand.ExecuteAsync(CharacterPage.Equipment);
        Shown().SelectSlotCommand.Execute("모자");
        // 프리셋을 고르지 않았으면 적용 중인 것을 따른다.
        await Receive(Presets(3), minutesAgo: 8);
        await model.ReloadAsync();
        Assert.Equal((3, "모자"), (Shown().Preset, Shown().SelectedSlot));
        Shown().SelectPresetCommand.Execute(2);
        await Receive(Presets(1, second: "벨트"), minutesAgo: 7);
        await model.ReloadAsync();
        Assert.Equal((2, "모자", "모자 자리가 비어 있습니다."), (Shown().Preset, Shown().SelectedSlot, Shown().EmptyDetailText));

        await model.ShowDayAsync(today.AddDays(-1));
        Assert.Equal((2, "모자"), (Shown().Preset, Shown().SelectedDetail?.Name));
        await model.ShowEarlierDayCommand.ExecuteAsync(null);
        Assert.IsType<Guide>(model.PageContent);
        await model.ShowEarlierDayCommand.ExecuteAsync(null);
        Assert.Equal((1, "모자"), (Shown().Preset, Shown().SelectedDetail?.Name));
        await model.ShowDayAsync(null);
        Assert.Equal((2, "모자"), (Shown().Preset, Shown().SelectedSlot));

        EquipmentModel Shown() => Assert.IsType<EquipmentModel>(model.PageContent);
        async Task Receive(string gear, int minutesAgo)
        {
            await SaveAll(store, DateTimeOffset.UtcNow.AddMinutes(-minutesAgo));
            await store.SaveLatestAsync(Stub.Utf8(gear), CharacterResource.ItemEquipment, "a", DateTimeOffset.UtcNow.AddMinutes(-minutesAgo));
        }
    }

    [AvaloniaFact]
    public async Task 새_값이_와도_고른_만료_종류가_남는다()
    {
        var store = Open();
        await Receive(1, minutesAgo: 9);
        var model = await Model(Replying(), store);
        await model.OpenAsync();
        await model.SelectPageCommand.ExecuteAsync(CharacterPage.Expiration);
        Shown().SelectCategoryCommand.Execute(ExpirationCategory.Pet);
        Assert.Equal(["펫 1"], Shown().Rows.Select(row => row.Name));
        await Receive(2, minutesAgo: 8);
        await model.ReloadAsync();
        Assert.Equal((ExpirationCategory.Pet, "펫 (1)"), (Shown().Category, Assert.Single(Shown().FilterTabs, tab => tab.IsSelected).Title));
        Assert.Equal(["펫 2"], Shown().Rows.Select(row => row.Name));

        ExpirationModel Shown() => Assert.IsType<ExpirationModel>(model.PageContent);
        async Task Receive(int number, int minutesAgo)
        {
            var at = DateTimeOffset.UtcNow.AddMinutes(-minutesAgo);
            await SaveAll(store, at);
            await store.SaveLatestAsync(Stub.Utf8(Gear(",\"date_expire\":\"expired\"")), CharacterResource.ItemEquipment, "a", at);
            await store.SaveLatestAsync(Stub.Utf8($$"""{"pet_1_name":"펫 {{number}}","pet_1_date_expire":"2030-01-02T23:59+09:00"}"""), CharacterResource.PetEquipment, "a", at);
        }
    }

    private static IEnumerable<string> Diagnostics(CharacterModel model) =>
        Assert.IsType<OverviewModel>(model.Overview).Diagnostics.Select(row => row.Title);
}
