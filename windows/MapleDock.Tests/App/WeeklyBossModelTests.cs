using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using MapleDock.App;
using MapleDock.App.Characters;
using MapleDock.App.Settings;
using MapleDock.App.Shared;
using MapleDock.App.WeeklyBoss;
using MapleDock.Core.Models;
using MapleDock.Core.Storage;
using MapleDock.Core.Sync;

namespace MapleDock.Tests.App;

public class WeeklyBossModelTests : StoreTests
{
    private const string Two = """{"boss_contents":[{"content_name":"시험 보스 가","difficulty":"hard","cycle":"bossWeekly","complete_flag":"false"},{"content_name":"시험 보스 나","difficulty":"normal","cycle":"bossWeekly","complete_flag":"true"}],"weekly_boss_clear_count":1,"weekly_boss_clear_limit_count":12}""";
    private const string Done = """{"boss_contents":[{"content_name":"시험 보스 가","difficulty":"hard","cycle":"bossWeekly","complete_flag":"true"}],"weekly_boss_clear_count":2,"weekly_boss_clear_limit_count":12}""";

    private const string Reduced = """{"boss_contents":[{"content_name":"검은 마법사","difficulty":"hard","cycle":"bossMonthly","registration_flag":"false","complete_flag":"false"}],"weekly_boss_clear_count":0,"weekly_boss_clear_limit_count":0}""";

    /// <summary>캐릭터마다 정한 답. 바꾸면 다음 호출부터 쓴다.</summary>
    private readonly Dictionary<string, (int, string)> answers = new() { ["ocid-1"] = (200, Done), ["ocid-2"] = (200, Two), ["ocid-3"] = (200, Two) };
    private readonly StubTransport server;
    private readonly AppSettings settings = new();

    public WeeklyBossModelTests() =>
        server = new StubTransport(address => address.Resource() == "character-state" ? answers[address.Query("ocid")!] : Server.Answer(address));

    private List<string> Called => [.. server.Requests.Where(request => request.Address.Resource() == "character-state").Select(request => request.Address.Query("ocid")!)];

    [AvaloniaFact]
    public async Task 고르고_받기를_누를_때만_한_명에_한_건을_부르고_남은_캐릭터를_앞에_둔다()
    {
        var (_, model) = await OpenPage(Open());
        Assert.Equal((true, false, false, null), (model.IsPicking, model.CanFetch, model.HasDue, model.EmptyGuide));
        Assert.Equal(["시험하나", "시험둘", "시험셋"], model.Choices.Select(choice => choice.Character.Name));

        model.PickAllCommand.Execute(true);
        Assert.Equal((3, "고른 캐릭터 3명", "받기 · 호출 3건", true), (model.Rows.Count, model.PickedText, model.FetchText, model.HasDue));
        Assert.All(model.Rows, row => Assert.Equal("아직 받지 않았습니다", row.Status.Note));
        Assert.Empty(Called);

        await model.FetchCommand.ExecuteAsync(null);
        Assert.Equal(["ocid-1", "ocid-2", "ocid-3"], Called);
        Assert.Equal(
            [("시험둘", "1 / 12", "시험 보스 가\u00a0하드"), ("시험셋", "1 / 12", "시험 보스 가\u00a0하드"), ("시험하나", "2 / 12", null)],
            model.Rows.Select(row => (row.Character.Name, row.Status.CountText, row.Status.RemainingText)));
        Assert.Equal((false, false, null, "받기 · 호출 0건"), (model.IsPicking, model.IsFetching, model.Notice, model.FetchText));

        // 15분 안에 또 누르면 부르지 않고 까닭을 알린다. 그래서 주요 버튼은 아니지만 누를 수는 있다.
        Assert.Equal((true, false), (model.CanFetch, model.HasDue));
        await model.FetchCommand.ExecuteAsync(null);
        Assert.Equal((3, NoticeList.StillRecent), (Called.Count, model.Notice));
    }

    [AvaloniaFact]
    public async Task 월드_버튼은_고른_것을_화면_읽기에_알린다()
    {
        var (_, model) = await OpenPage(Open());
        var window = new Window { Width = 1000, Height = 700, Content = new WeeklyBossView { DataContext = model } };
        window.Show();
        model.SelectWorldCommand.Execute("스카니아");
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(model.Worlds.Select(tab => tab.World.AccessibleName + (tab.World.Name == "스카니아" ? ", 선택됨" : "")),
            window.GetVisualDescendants().OfType<Button>().Where(button => button.DataContext is WeeklyBossWorldTab).Select(AccessibleNameTests.Name));
        window.Close();
    }

    [AvaloniaFact]
    public async Task 월드로_고르고_고른_것은_남으며_받아_둔_일정은_부르지_않고_보인다()
    {
        var store = Open();
        var (_, model) = await OpenPage(store);
        Assert.Equal(["전체", "스카니아", "크로아"], model.Worlds.Select(tab => tab.World.Title));
        model.SelectWorldCommand.Execute("스카니아");
        Assert.Equal(["시험둘", "시험셋"], model.Choices.Select(choice => choice.Character.Name));
        model.PickAllCommand.Execute(true);
        model.Choices[1].IsPicked = false;
        Assert.Equal(["ocid-2"], settings.WeeklyBossPicks);
        await model.FetchCommand.ExecuteAsync(null);
        Assert.Equal(["ocid-2"], Called);

        // 앱을 다시 켠 것처럼 같은 저장소와 설정으로 새로 연다.
        var (_, again) = await OpenPage(store);
        Assert.Equal((false, "시험 보스 가\u00a0하드", "받기 · 호출 0건"), (again.IsPicking, Assert.Single(again.Rows).Status.RemainingText, again.FetchText));
        Assert.Single(Called);
    }

    [AvaloniaFact]
    public async Task 하나가_실패해도_나머지를_받고_계속해도_소용없으면_멈춘다()
    {
        answers["ocid-1"] = (400, Stub.Error("OPENAPI00004"));
        var (_, model) = await OpenPage(Open());
        model.PickAllCommand.Execute(true);
        await model.FetchCommand.ExecuteAsync(null);
        Assert.Equal((3, WeeklyBossText.PartlyFailed(1)), (Called.Count, model.Notice));
        Assert.Equal(("시험하나", "받지 못했습니다", null), (model.Rows[2].Character.Name, model.Rows[2].Status.AttemptText, model.Rows[2].Status.Note));

        // 다시 누르면 받지 못한 것만 부른다. 점검이면 멈춘다.
        Assert.Equal("받기 · 호출 1건", model.FetchText);
        answers["ocid-1"] = (400, Stub.Error("OPENAPI00010"));
        await model.FetchCommand.ExecuteAsync(null);
        Assert.Equal((4, "넥슨 점검 중입니다. 나머지는 받지 않았습니다."), (Called.Count, model.Notice));
    }

    [AvaloniaTheory]
    [InlineData("OPENAPI00005"), InlineData("OPENAPI00010")]
    public async Task 첫_명에서_소용없는_오류가_나면_나머지를_부르지_않는다(string code)
    {
        answers["ocid-1"] = (400, Stub.Error(code));
        var (_, model) = await OpenPage(Open());
        model.PickAllCommand.Execute(true);
        await model.FetchCommand.ExecuteAsync(null);
        Assert.Equal(["ocid-1"], Called);
        Assert.EndsWith(WeeklyBossText.StoppedByError, model.Notice);
    }

    [AvaloniaFact]
    public async Task 받다가_멈추면_다음에_남은_캐릭터부터_받는다()
    {
        var (_, model) = await OpenPage(Open());
        model.PickAllCommand.Execute(true);
        model.PropertyChanged += (_, change) =>
        {
            if (change.PropertyName == nameof(model.Finished) && model.Finished == 1 && Called.Count == 1) model.StopCommand.Execute(null);
        };
        await model.FetchCommand.ExecuteAsync(null);
        Assert.Equal((1, WeeklyBossText.Stopped, "받기 · 호출 2건"), (Called.Count, model.Notice, model.FetchText));
        await model.FetchCommand.ExecuteAsync(null);
        Assert.Equal(["ocid-1", "ocid-2", "ocid-3"], Called);
    }

    [AvaloniaFact]
    public async Task 받는_사이_다른_데서_받은_캐릭터는_또_부르지_않는다()
    {
        var store = Open();
        var (_, model) = await OpenPage(store);
        model.PickAllCommand.Execute(true);
        Task? saving = null;
        model.PropertyChanged += (_, change) =>
        {
            if (change.PropertyName == nameof(model.Finished) && model.Finished == 1) saving = store.SaveLatestAsync(Stub.Utf8(Done), CharacterResource.Scheduler, "ocid-3", DateTimeOffset.UtcNow);
        };
        await model.FetchCommand.ExecuteAsync(null);
        await saving!;
        Assert.Equal(["ocid-1", "ocid-2"], Called);
        Assert.Equal((3, null, "2 / 12"), (model.Finished, model.Notice, model.Rows.Single(row => row.Character.Ocid == "ocid-3").Status.CountText));
    }

    [AvaloniaFact]
    public async Task 받는_동안에는_창으로_돌아와도_줄의_차례를_바꾸지_않는다()
    {
        var (_, model) = await OpenPage(Open());
        model.PickAllCommand.Execute(true);
        List<string> during = [];
        model.PropertyChanged += (_, change) =>
        {
            if (change.PropertyName != nameof(model.ProgressText) || model.Finished != 2) return;
            // 창으로 돌아오면 저장된 것을 읽고 줄을 다시 놓는다.
            model.Show();
            during = [.. model.Rows.Select(row => row.Character.Name)];
        };
        await model.FetchCommand.ExecuteAsync(null);
        Assert.Equal(["시험하나", "시험둘", "시험셋"], during);
        Assert.Equal(["시험둘", "시험셋", "시험하나"], model.Rows.Select(row => row.Character.Name));
    }

    [AvaloniaFact]
    public async Task 보고_있는_동안_15분이_지나면_버튼의_호출_수가_는다()
    {
        var store = Open();
        settings.WeeklyBossPicks = ["ocid-1"];
        var savedAt = DateTimeOffset.UtcNow - SnapshotLoader.UpdateInterval + TimeSpan.FromSeconds(4);
        Assert.SkipWhen(GameDate.Containing(savedAt) != GameDate.Containing(DateTimeOffset.UtcNow.AddMinutes(1)), "자정 앞뒤");
        await store.SaveLatestAsync(Stub.Utf8(Two), CharacterResource.Scheduler, "ocid-1", savedAt);
        var (_, model) = await OpenPage(store);
        Assert.Equal("받기 · 호출 0건", model.FetchText);
        await Until(() =>
        {
            model.Show();
            return model.FetchText == "받기 · 호출 1건";
        });
    }

    [AvaloniaFact]
    public async Task 앞선_시계로_받은_일정은_시계를_바로잡으면_다시_받아_바꾼다()
    {
        var store = Open();
        settings.WeeklyBossPicks = ["ocid-1"];
        var ahead = DateTimeOffset.UtcNow.AddMinutes(30);
        Assert.SkipWhen(GameDate.Containing(ahead) != GameDate.Containing(DateTimeOffset.UtcNow), "자정 직전");
        await store.SaveLatestAsync(Stub.Utf8(Two), CharacterResource.Scheduler, "ocid-1", ahead);
        var (_, model) = await OpenPage(store);
        Assert.Equal("받기 · 호출 1건", model.FetchText);
        await model.FetchCommand.ExecuteAsync(null);
        Assert.Equal(("2 / 12", "받기 · 호출 0건"), (Assert.Single(model.Rows).Status.CountText, model.FetchText));
    }

    [AvaloniaTheory]
    [InlineData("{}"), InlineData(Reduced)]
    public async Task 일정_탭에서_새로고침한_것에_보스가_없어도_이번_주에_받은_것을_보인다(string body)
    {
        var store = Open();
        var now = DateTimeOffset.UtcNow;
        var thisWeek = GameDate.Containing(now).BossWeekStart().Start;
        Assert.SkipWhen(now - thisWeek < TimeSpan.FromMinutes(16), "주간 초기화 직후");
        await store.SaveLatestAsync(Stub.Utf8(Two), CharacterResource.Scheduler, "ocid-1", thisWeek);
        settings.WeeklyBossPicks = ["ocid-1"];
        answers["ocid-1"] = (200, body);
        var (_, model) = await OpenPage(store);
        await store.SaveLatestAsync(Stub.Utf8(body), CharacterResource.Scheduler, "ocid-1", now);
        await model.LoadAsync();
        Assert.Equal(("1 / 12", "다시 받은 것에 보스가 없어 전에 받은 것을 보입니다", "받기 · 호출 0건"), (model.Rows[0].Status.CountText, model.Rows[0].Status.AttemptText, model.FetchText));
    }

    [AvaloniaTheory]
    [InlineData("{}", "빈 응답이 왔습니다"), InlineData(Reduced, "이번 주의 보스를 알 수 없는 응답이 왔습니다")]
    public async Task 보스가_없는_응답은_이번_주에_받아_둔_것을_지우지_않고_지난주의_것은_바꾼다(string body, string note)
    {
        var store = Open();
        var now = DateTimeOffset.UtcNow;
        // 이번 주의 첫 순간에 받았다. 목요일 0시부터 15분 동안만 "방금 받은 것"이 되므로 그때는 이 시험을 건너뛴다.
        var thisWeek = GameDate.Containing(now).BossWeekStart().Start;
        Assert.SkipWhen(now - thisWeek < TimeSpan.FromMinutes(16), "주간 초기화 직후");
        await store.SaveLatestAsync(Stub.Utf8(Two), CharacterResource.Scheduler, "ocid-1", thisWeek);
        await store.SaveLatestAsync(Stub.Utf8(Two), CharacterResource.Scheduler, "ocid-2", thisWeek.AddMinutes(-1));
        settings.WeeklyBossPicks = ["ocid-1", "ocid-2"];
        (answers["ocid-1"], answers["ocid-2"]) = ((200, body), (200, body));
        var (_, model) = await OpenPage(store);
        Assert.Equal([("시험하나", "1 / 12"), ("시험둘", null)], model.Rows.Select(row => (row.Character.Name, row.Status.CountText)));

        await model.FetchCommand.ExecuteAsync(null);
        Assert.Equal(("시험 보스 가\u00a0하드", "다시 받은 것에 보스가 없어 전에 받은 것을 보입니다"), (model.Rows[0].Status.RemainingText, model.Rows[0].Status.AttemptText));
        Assert.StartsWith(note, model.Rows[1].Status.Note);
        // 둘 다 방금 받아 보았으니 15분 안에는 다시 부르지 않는다.
        Assert.Equal((2, "받기 · 호출 0건"), (Called.Count, model.FetchText));
    }

    [AvaloniaFact]
    public async Task 이번_주의_보스를_아는_줄의_결정만_더한다()
    {
        const string Cleared = """{"boss_contents":[{"content_name":"스우","difficulty":"hard","cycle":"bossWeekly","complete_flag":"true"},{"content_name":"루시드","difficulty":"normal","cycle":"bossWeekly","complete_flag":"false"}],"weekly_boss_clear_count":1,"weekly_boss_clear_limit_count":12}""";
        (answers["ocid-1"], answers["ocid-2"], answers["ocid-3"]) = ((200, Cleared), (200, Reduced), (200, Cleared));
        var (_, model) = await OpenPage(Open());
        model.PickAllCommand.Execute(true);
        // 받지 않은 것을 0 으로 보이지 않는다.
        Assert.Empty(model.Tiles);
        List<string> during = [];
        model.PropertyChanged += (_, change) =>
        {
            if (change.PropertyName == nameof(model.Tiles) && model.IsFetching && model.Tiles.Count > 0) during.Add(model.Tiles[0].Value);
        };
        await model.FetchCommand.ExecuteAsync(null);
        Assert.Equal(["1", "2"], during.Distinct());
        Assert.Equal(["2", "9780만", "3560만"], model.Tiles.Select(tile => tile.Value));
        // 숫자만 보고도 줄에 적힌 것과 같다는 것을 화면 읽기에도 알린다.
        Assert.Equal(["남은 값 1780만", null, "남은 값 1780만"], model.Rows.OrderBy(row => row.Character.Ocid).Select(row => row.Status.LeftText));
        Assert.Contains("루시드\u00a0노멀, 남은 값 1780만", model.Rows.First(row => row.Status.LeftText is not null).AccessibleName);
        Assert.Equal("3명 가운데 이번 주 보스를 알 수 있는 2명만 셌습니다.", model.PartlyCountedText);

        // 센 캐릭터만 남기면 알릴 것이 없고, 다 빼면 숫자도 사라진다.
        model.TogglePickingCommand.Execute(null);
        model.Choices.Single(choice => choice.Character.Ocid == "ocid-2").IsPicked = false;
        Assert.Equal((3, null), (model.Tiles.Count, model.PartlyCountedText));
        model.PickAllCommand.Execute(false);
        Assert.Empty(model.Tiles);
    }

    [AvaloniaFact]
    public async Task 닉네임으로_더한_캐릭터와_숨긴_캐릭터는_받지_않는다()
    {
        var store = Open();
        await store.SaveCharacterAsync(new SavedCharacter("ocid-9", "시험아홉", "스카니아", "비숍", 260, CharacterOrigin.Manual));
        settings.WeeklyBossPicks = ["ocid-9", "ocid-3"];
        var (app, model) = await OpenPage(store);
        Assert.Equal(["시험셋"], model.Rows.Select(row => row.Character.Name));
        model.TogglePickingCommand.Execute(null);
        model.PickAllCommand.Execute(true);
        Assert.Equal("받기 · 호출 3건", model.FetchText);
        await app.Library.SetHiddenAsync(true, app.Library.Characters.Single(character => character.Ocid == "ocid-1"));
        Assert.Equal("받기 · 호출 2건", model.FetchText);
    }

    [AvaloniaFact]
    public async Task 닉네임으로_더한_캐릭터는_목록과_월드의_수에서_빠지고_까닭은_어느_월드에서나_보인다()
    {
        var store = Open();
        await store.SaveCharacterAsync(new SavedCharacter("ocid-8", "시험여덟", "크로아", "비숍", 260, CharacterOrigin.Manual));
        await store.SaveCharacterAsync(new SavedCharacter("ocid-9", "시험아홉", "크로아", "비숍", 260, CharacterOrigin.Manual));
        await store.SaveCharacterAsync(new SavedCharacter("ocid-7", "시험일곱", "루나", "비숍", 260, CharacterOrigin.Manual));
        var (app, model) = await OpenPage(store);
        Assert.Equal(["전체 6", "크로아 3", "스카니아 2", "루나 1"], app.Main.Worlds.Select(world => $"{world.Title} {world.Count}"));
        // 뺀 뒤의 수로 차례도 다시 정한다.
        Assert.Equal(["전체 3", "스카니아 2", "크로아 1"], Worlds(model));
        Assert.Equal(["시험하나", "시험둘", "시험셋"], model.Choices.Select(choice => choice.Character.Name));
        foreach (var tab in model.Worlds)
        {
            model.SelectWorldCommand.Execute(tab.World.Name);
            Assert.Equal(tab.World.Count, model.Choices.Count);
            Assert.True(model.HasManual);
        }
    }

    [AvaloniaFact]
    public async Task 닉네임으로_더한_캐릭터를_빼고_한_월드만_남으면_그_월드만_둔다()
    {
        var (_, model) = await OpenPage(Open());
        SavedCharacter mine = new("ocid-1", "시험하나", "크로아", "비숍", 251, CharacterOrigin.Account), added = new("ocid-9", "시험아홉", "스카니아", "비숍", 260, CharacterOrigin.Manual);
        model.Update([new("", 2), new("스카니아", 1), new("크로아", 1)], [mine, added]);
        Assert.Equal(["크로아 1"], Worlds(model));
        // 숨긴 캐릭터가 다른 월드에 있으면 목록처럼 전체를 둔다.
        model.Update([new("", 1), new("크로아", 1)], [mine]);
        Assert.Equal((false, "전체 1, 크로아 1"), (model.HasManual, string.Join(", ", Worlds(model))));
        // 고를 캐릭터가 없어도 까닭은 보인다.
        model.Update([new("스카니아", 1)], [added]);
        Assert.Equal((true, 0, 0, null), (model.HasManual, model.Worlds.Count, model.Choices.Count, model.EmptyGuide));
        model.Update([], []);
        Assert.Equal("캐릭터가 없습니다", model.EmptyGuide?.Title);
    }

    private static IEnumerable<string> Worlds(WeeklyBossModel model) => model.Worlds.Select(tab => $"{tab.World.Title} {tab.World.Count}");

    [AvaloniaFact]
    public async Task 키를_지우면_고른_것도_지운다()
    {
        var (app, model) = await OpenPage(Open());
        model.PickAllCommand.Execute(true);
        await app.Access.DeleteKeyAsync();
        Assert.Empty(settings.WeeklyBossPicks);
        Assert.Equal((0, false, "내 API 키가 필요합니다"), (model.Rows.Count, model.CanFetch, model.EmptyGuide?.Title));
    }

    [AvaloniaFact]
    public async Task 받는_중에_키를_지우면_더_부르지_않는다()
    {
        var (app, model) = await OpenPage(Open());
        model.PickAllCommand.Execute(true);
        Task? deleting = null;
        model.PropertyChanged += (_, change) =>
        {
            if (change.PropertyName == nameof(model.Finished) && model.Finished == 1) deleting = app.Access.DeleteKeyAsync();
        };
        await model.FetchCommand.ExecuteAsync(null);
        await deleting!;
        Assert.Equal((1, null, false), (Called.Count, model.Notice, model.IsFetching));
    }

    [AvaloniaFact]
    public async Task 줄을_누르면_그_캐릭터의_일정이_보스부터_보인다()
    {
        settings.WeeklyBossPicks = ["ocid-1", "ocid-2"];
        // 일일 콘텐츠가 길어 보스가 첫 화면에 없고, 보스도 많아 제목이 위까지 올라오는 캐릭터.
        var bosses = string.Concat(Enumerable.Repeat("""{"content_name":"시험 월간 보스","difficulty":"hard","cycle":"bossMonthly","complete_flag":"false"},""", 9));
        answers["ocid-2"] = (200, $$"""{"daily_contents":[{{string.Join(",", Enumerable.Range(0, 60).Select(index => $$"""{"content_name":"시험 {{index}}","now_count":0,"max_count":1}"""))}}],{{Two.Replace("[", "[" + bosses)[1..]}}""");
        var app = new TestApp(Open(), new MemoryKeyStore("dummy"), server, settings);
        var window = new MainWindow { DataContext = app.Main, Width = 1040, Height = 700 };
        window.Show();
        await Until(() => app.Library.Characters.Count == 3 && app.Main.Selected is not null);
        app.Main.Selected = app.PageRow(Destination.WeeklyBoss);
        var model = Assert.IsType<WeeklyBossModel>(app.Main.Detail);
        Assert.Contains("primary", Fetch().Classes);
        await model.FetchCommand.ExecuteAsync(null);
        await Until(() => Rows().Count == 2);
        Assert.DoesNotContain("primary", Fetch().Classes);
        await PressFirst();
        // 일정을 보다 주간 보스로 와서 다시 눌러도 같다.
        app.Main.Selected = app.PageRow(Destination.WeeklyBoss);
        await Until(() => Rows().Count == 2);
        await PressFirst();
        window.Close();

        async Task PressFirst()
        {
            var row = Rows()[0];
            Assert.Equal("시험둘", ((WeeklyBossRow)row.DataContext!).Character.Name);
            row.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            var opened = Assert.IsType<CharacterModel>(app.Main.Detail);
            Assert.Equal(("ocid-2", CharacterPage.Scheduler), (opened.Ocid, opened.ActivePage));
            await Until(() => !opened.IsRefreshing);
            await Until(() => window.FocusManager?.GetFocusedElement() is TextBlock { Text: "보스" } title && title.TranslatePoint(default, window) is { Y: > 0 and < 250 });
        }

        Button Fetch()
        {
            Dispatcher.UIThread.RunJobs();
            return window.GetVisualDescendants().OfType<Button>().Single(button => button.Name == "FetchButton");
        }

        List<Button> Rows()
        {
            Dispatcher.UIThread.RunJobs();
            return [.. window.GetVisualDescendants().OfType<Button>().Where(button => button.DataContext is WeeklyBossRow)];
        }
    }

    [AvaloniaFact]
    public async Task 받는_동안_초점은_보이는_버튼에_있고_돌아오면_눌렀던_줄로_간다()
    {
        var list = string.Join(",", Enumerable.Range(0, 40).Select(n =>
            $$"""{"ocid":"many-{{n}}","character_name":"시험{{n}}","world_name":"스카니아","character_class":"비숍","character_level":{{290 - n}}}"""));
        using var release = new ManualResetEventSlim();
        var many = new StubTransport(address =>
        {
            if (address.Resource() == "list") return (200, $$"""{"account_list":[{"account_id":"account","character_list":[{{list}}]}]}""");
            if (address.Resource() != "character-state") return Server.Answer(address);
            release.Wait(TimeSpan.FromSeconds(20));
            return (200, Two);
        });
        settings.WeeklyBossPicks = [.. Enumerable.Range(0, 40).Select(n => $"many-{n}")];
        var app = new TestApp(Open(), new MemoryKeyStore("dummy"), many, settings);
        var window = new MainWindow { DataContext = app.Main, Width = 1040, Height = 700 };
        window.Show();
        await Until(() => app.Library.Characters.Count == 40 && app.Main.Selected is not null);
        app.Main.Selected = app.PageRow(Destination.WeeklyBoss);
        await Until(() => Find("FetchButton") is not null);
        var model = (WeeklyBossModel)app.Main.Detail!;
        await model.Loading;

        Find("FetchButton")!.Focus();
        window.KeyPress(Avalonia.Input.Key.Enter, Avalonia.Input.RawInputModifiers.None, Avalonia.Input.PhysicalKey.Enter, null);
        await Until(() => Focused() is Button { Name: "StopButton" });
        release.Set();
        await Until(() => !model.IsFetching && Focused() is Button { Name: "FetchButton" });

        var row = window.GetVisualDescendants().OfType<Button>().Single(button => button.DataContext is WeeklyBossRow { Character.Name: "시험32" });
        row.Focus();
        row.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        await Until(() => app.Main.Detail is CharacterModel { IsRefreshing: false });
        app.Main.Selected = app.PageRow(Destination.WeeklyBoss);
        await Until(() => Focused() is Button { DataContext: WeeklyBossRow { Character.Name: "시험32" } });
        var button = (Button)Focused()!;
        await Until(() => button.TranslatePoint(default, window) is { Y: > 0 and < 700 });
        window.Close();

        Button? Find(string name) => window.GetVisualDescendants().OfType<Button>().FirstOrDefault(button => button.Name == name);
        object? Focused() => window.FocusManager?.GetFocusedElement();
    }

    /// <summary>계정의 캐릭터를 불러온 뒤 주간 보스를 연다.</summary>
    private async Task<(TestApp App, WeeklyBossModel Model)> OpenPage(SnapshotStore store)
    {
        var app = new TestApp(store, new MemoryKeyStore("dummy"), server, settings);
        await app.Access.LoadAsync();
        await app.Library.SyncAccountAsync();
        app.Main.Selected = app.PageRow(Destination.WeeklyBoss);
        var model = Assert.IsType<WeeklyBossModel>(app.Main.Detail);
        await model.LoadAsync();
        return (app, model);
    }
}
