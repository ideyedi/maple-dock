using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using MapleDock.App.Characters;
using MapleDock.App.Enhancement;
using MapleDock.App.Settings;
using MapleDock.App.Shared;
using MapleDock.Core.Models;

namespace MapleDock.Tests.App;

public class EnhancementModelTests : StoreTests
{
    [Fact]
    public async Task 기간을_좁혀_강화가_없으면_앞서_보던_표를_남기지_않는다()
    {
        var store = Open();
        var last = GameDate.LatestRecorded(DateTimeOffset.UtcNow);
        // 보름 전에 두 캐릭터가 강화했다. 30일에는 들고 7일에는 들지 않는다.
        var day = last.AddDays(-15).ToString();
        var seed = new StubTransport(address =>
        {
            var kind = address.Resource();
            var items = kind == "starforce" && address.Query("date") == day
                ? string.Join(",", new[] { "가", "가", "나" }.Select((name, index) =>
                    $$"""{"id":"s{{index}}","item_upgrade_result":"성공","before_starforce_count":10,"after_starforce_count":11,"upgrade_item":"","character_name":"{{name}}","date_create":"{{day}}T12:00:00.000+09:00"}"""))
                : "";
            return (200, $$"""{"count":0,"next_cursor":null,"{{kind}}_history":[{{items}}]}""");
        });
        var account = AccountId.Parse("account")!;
        await Loader(seed, store, perDay: 1000).LoadEnhancementsAsync(
            await store.EnhancementPlanAsync(account, last.AddDays(-29), last), cancellation: Cancellation);

        var app = new TestApp(store, new MemoryKeyStore("dummy"), Server.Fixtures());
        await app.Access.LoadAsync();
        var model = new EnhancementModel(app.Access, store, new AppSettings());
        await model.SelectPeriodCommand.ExecuteAsync(EnhancementPeriod.Month);
        await model.LoadAsync();
        Assert.True(model.HasStatistics);
        Assert.Equal(["가", "나"], model.CharacterRows.Select(row => row.Name));
        Assert.True(model.ShowsCharacterRows);
        Assert.Equal("3", model.Tiles[0].Value);
        Assert.Equal(30, model.DayBars.Count);
        Assert.Single(model.DayBars, bar => bar.StarforceHeight > 0);

        Assert.Null(model.UnreceivedText);

        await model.SelectPeriodCommand.ExecuteAsync(EnhancementPeriod.Week);
        Assert.Equal("이 기간에는 강화하지 않았습니다", model.EmptyGuide?.Title);
        Assert.False(model.ShowsCharacterRows);
        Assert.Empty(model.CharacterRows);
        Assert.Empty(model.Tiles);
        Assert.Empty(model.DayBars);
    }

    [AvaloniaFact]
    public async Task 받지_않은_날을_강화하지_않은_날이라고_하지_않는다()
    {
        var store = Open();
        var last = GameDate.LatestRecorded(DateTimeOffset.UtcNow);
        // 가장 최근 날에만 강화했고 이레치만 받는다.
        var server = new StubTransport(address => (200, address.Resource() == "starforce" && address.Query("date") == last.ToString()
            ? $$"""{"count":1,"starforce_history":[{"id":"1","item_upgrade_result":"성공","before_starforce_count":10,"after_starforce_count":11,"character_name":"가","date_create":"{{last}}T12:00:00.000+09:00"}]}"""
            : $$"""{"count":0,"{{address.Resource().Replace('-', '_')}}_history":[]}"""));
        var app = new TestApp(store, new MemoryKeyStore("dummy"), server, new AppSettings { Account = "account" });
        await app.Access.LoadAsync();
        await Loader(server, store).LoadEnhancementsAsync(await store.EnhancementPlanAsync(app.Access.Account!, last.AddDays(-6), last), cancellation: Cancellation);
        var model = new EnhancementModel(app.Access, store, new AppSettings());
        await model.LoadAsync();
        Assert.Equal(("7일 중", null), (model.Tiles[3].Caption, model.UnreceivedText));
        Assert.Equal([$"{last.AddDays(-1).ShortText()} · 강화 없음", $"{last.ShortText()} · 스타포스 1회 · 큐브·재설정 0회"], model.DayBars.Skip(5).Select(bar => bar.Tip));

        await model.SelectPeriodCommand.ExecuteAsync(EnhancementPeriod.Quarter);
        Assert.Equal(("90일 중 7일 받음", "받지 않은 날 83일"), (model.Tiles[3].Caption, model.UnreceivedText));
        Assert.Equal((83, $"{last.AddDays(-89).ShortText()} · 받지 않음"), (model.DayBars.Count(bar => bar.IsUnreceived), model.DayBars[0].Tip));
        Assert.All(model.DayBars.Skip(83), bar => Assert.False(bar.IsUnreceived));

        // 소울 잠재능력을 고르면 그것만 따로 적고, 받은 날은 그대로다.
        model.IncludesSoulPotential = true;
        await Until(() => model.CanFetch);
        Assert.Equal(("90일 중 7일 받음 · 소울 잠재능력은 0일 받음", "받지 않은 날 83일"), (model.Tiles[3].Caption, model.UnreceivedText));
        Assert.EndsWith(" · 스타포스 1회 · 큐브·재설정 0회 · 소울 잠재능력은 받지 않음", model.DayBars[^1].Tip);

        // 폭이 90으로 나누어떨어지지 않아도 마지막 날이 끝에 닿는다. 긴 설명은 좁으면 접혀 숫자 넷이 둘씩 놓인다.
        foreach (var (width, rows) in new[] { (400, 2), (481, 2), (1200, 1) })
        {
            var window = new Window { Content = new EnhancementView { DataContext = model }, Width = width, Height = 900 };
            window.Show();
            Dispatcher.UIThread.RunJobs();
            var bars = window.GetVisualDescendants().OfType<ItemsControl>().Single(items => items.ItemsSource == model.DayBars);
            var bar = bars.ContainerFromIndex(89)!;
            Assert.InRange(bar.TranslatePoint(new Point(bar.Bounds.Width, 0), bars)!.Value.X, bars.Bounds.Width - 1, bars.Bounds.Width + 1);
            var tiles = window.GetVisualDescendants().OfType<ItemsControl>().Single(items => items.ItemsSource == model.Tiles);
            Assert.Equal(rows, tiles.GetRealizedContainers().Select(tile => tile.Bounds.Y).Distinct().Count());
            window.Close();
        }
    }

    /// <summary>막대를 눌러 하루만 본다. 0일 전: 모자 17 → 18 → 12성(가), 3일 전: 장갑 둘(가, 나)과 큐브, 20일 전: 신발(나).</summary>
    [AvaloniaFact]
    public async Task 막대를_누르면_그날만_보고_앞뒤로_강화한_날로_옮긴다()
    {
        var store = Open();
        var last = GameDate.LatestRecorded(DateTimeOffset.UtcNow);
        var id = 0;
        var server = new StubTransport(address =>
        {
            var (kind, date) = (address.Resource(), address.Query("date"));
            string Star(string item, int before, int after, string name) =>
                $$"""{"id":"s{{id++}}","target_item":"{{item}}","item_upgrade_result":"{{(after > before ? "성공" : "파괴")}}","before_starforce_count":{{before}},"after_starforce_count":{{after}},"upgrade_item":"","character_name":"{{name}}","date_create":"{{date}}T12:00:00.000+09:00"}""";
            string[] items = (kind, last.Date.DayNumber - GameDate.Parse(date!)!.Value.Date.DayNumber) switch
            {
                ("starforce", 0) => [Star("모자", 18, 12, "가"), Star("모자", 17, 18, "가")],
                ("starforce", 3) => [Star("장갑", 5, 6, "나"), Star("장갑", 9, 10, "가"), Star("장갑", 3, 4, "가")],
                ("starforce", 20) => [Star("신발", 1, 2, "나")],
                ("cube", 3) => [$$"""{"id":"c1","cube_type":"블랙 큐브","target_item":"무기","upgrade_guarantee_count":5,"character_name":"가","date_create":"{{date}}T01:00:00.000+09:00","before_potential_option":[{"value":"a","grade":"유니크"}],"after_potential_option":[{"value":"b","grade":"유니크"}]}"""],
                _ => [],
            };
            return (200, $$"""{"count":{{items.Length}},"{{kind.Replace('-', '_')}}_history":[{{string.Join(",", items)}}]}""");
        });
        var app = new TestApp(store, new MemoryKeyStore("dummy"), server, new AppSettings { Account = "account" });
        await app.Access.LoadAsync();
        await Loader(server, store, perDay: 1000).LoadEnhancementsAsync(await store.EnhancementPlanAsync(app.Access.Account!, last.AddDays(-29), last), cancellation: Cancellation);
        var model = new EnhancementModel(app.Access, store, new AppSettings());
        var window = new Window { Width = 620, Height = 1300, Content = new EnhancementView { DataContext = model } };
        FocusKeeper.Attach(window);
        window.Show();
        await model.SelectPeriodCommand.ExecuteAsync(EnhancementPeriod.Month);
        var asked = server.Requests.Count;
        List<Button> Bars() { Dispatcher.UIThread.RunJobs(); return [.. window.GetVisualDescendants().OfType<Button>().Where(button => button.IsEffectivelyVisible && button.Classes.Contains("bar"))]; }
        Button Named(string name) => window.GetVisualDescendants().OfType<Button>().Single(button => button.Content as string == name || AutomationProperties.GetName(button) == name);
        string Text(int days) => $"{last.AddDays(-days).Date.Month}월 {last.AddDays(-days).Date.Day}일만 보는 중".Replace("월 ", "월\u00a0").Replace("는 중", "는\u00a0중");

        // 강화한 날만 고를 수 있고, 좁은 칸은 사이를 눌러도 가까운 날이다.
        Assert.Equal(new object?[] { last.AddDays(-20), last.AddDays(-3), last }, Bars().Select(bar => bar.Tag));
        Assert.Null(model.Day);
        var (stacks, heights) = (model.GuaranteeRows, model.DayBars.Select(bar => bar.StarforceHeight).ToList());
        Assert.Single(stacks);
        Press(Bars()[1], -0.3);
        await Until(() => model.DayText == Text(3));
        Assert.Equal((last.AddDays(-20), last), (model.EarlierDay, model.LaterDay));
        Assert.Equal(["스타포스 시도", "파괴", "큐브·재설정"], model.Tiles.Select(tile => tile.Label));
        Assert.Equal(["3", "0", "1"], model.Tiles.Select(tile => tile.Value));
        Assert.Equal(["가", "나"], model.CharacterRows.Select(row => row.Name));
        // 가의 장갑은 이어지지 않아 둘일 수 있다.
        Assert.Equal([("장갑", "나", "5성 → 6성"), ("장갑", "가", "-")], model.StarforceGearRows.Select(row => (row.Item, row.Character, row.LastTry)));
        Assert.Equal(("별", 0, 1), (model.LastTryTitle, model.GuaranteeRows.Count, model.GearRows.Count));
        Assert.Equal(heights, model.DayBars.Select(bar => bar.StarforceHeight));
        Assert.Equal(last.AddDays(-3), Assert.Single(model.DayBars, bar => bar.IsPicked).Date);
        Assert.EndsWith(", 선택됨", AutomationProperties.GetName(Bars()[1]));
        if (Environment.GetEnvironmentVariable("MAPLEDOCK_SHOTS") is { Length: > 0 } root) ScreenCaptures.Save(window, root, "enhancement-day");

        // 앞뒤로 강화한 날로 옮긴다. 더 없으면 꺼진다.
        Click("다음에 강화한 날");
        await Until(() => model.DayText == Text(0));
        Assert.Equal(["17성 → 12성"], model.StarforceGearRows.Select(row => row.LastTry));
        Dispatcher.UIThread.RunJobs();
        Assert.False(Named("다음에 강화한 날").IsEffectivelyEnabled);

        // 고른 날이 기간에 남고 고른 캐릭터가 강화한 날이면 그대로고, 아니면 전체로 돌아간다.
        await model.SelectPeriodCommand.ExecuteAsync(EnhancementPeriod.Week);
        Assert.Equal(last, model.Day);
        model.SelectedCharacterChoice = model.CharacterChoices.Single(choice => choice.Name == "나");
        await Until(() => model.Day is null && model.Tiles.Count == 4);
        Assert.Equal(("마지막 시도", "1"), (model.LastTryTitle, model.Tiles[0].Value));
        await model.SelectPeriodCommand.ExecuteAsync(EnhancementPeriod.Month);
        await model.SelectDayCommand.ExecuteAsync(last.AddDays(-20));
        Assert.Equal(Text(20), model.DayText);
        await model.SelectPeriodCommand.ExecuteAsync(EnhancementPeriod.Week);
        Assert.Equal((null, "", 4), (model.Day, model.DayText, model.Tiles.Count));
        model.SelectedCharacterChoice = model.CharacterChoices[0];
        await Until(() => model.Tiles[0].Value == "5");

        // 다시 누르거나 버튼을 누르면 전체로 돌아간다.
        await model.SelectDayCommand.ExecuteAsync(last);
        Press(Bars()[^1], 0.5);
        await Until(() => model.Day is null && model.Tiles.Count == 4);
        await model.SelectDayCommand.ExecuteAsync(last);
        Click("기간 전체로");
        await Until(() => model.Day is null && model.Tiles.Count == 4);

        // 키보드는 막대의 줄에 한 번 들르고 화살표로 강화한 날만 오간다.
        Bars()[^1].Focus(NavigationMethod.Tab);
        window.KeyPressQwerty(PhysicalKey.ArrowLeft, RawInputModifiers.None);
        window.KeyPressQwerty(PhysicalKey.ArrowLeft, RawInputModifiers.None);
        Assert.Equal(last.AddDays(-3), Focused()?.Tag);
        // 막대가 새로 놓이고 누른 버튼이 사라져도 초점은 그날의 막대에 남는다.
        window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        await Until(() => model.DayText == Text(3));
        await Until(() => { Dispatcher.UIThread.RunJobs(); return Equals(Focused()?.Tag, last.AddDays(-3)); });
        Named("기간 전체로").Focus(NavigationMethod.Tab);
        window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        await Until(() => model.Day is null && model.Tiles.Count == 4);
        await Until(() => { Dispatcher.UIThread.RunJobs(); return Equals(Focused()?.Tag, last.AddDays(-3)); });
        Assert.Equal(asked, server.Requests.Count);
        window.Close();

        Button? Focused() => window.FocusManager!.GetFocusedElement() as Button;

        void Click(string name)
        {
            Dispatcher.UIThread.RunJobs();
            Press(Named(name), 0.5);
        }

        void Press(Button bar, double at)
        {
            var place = bar.TranslatePoint(new Point(bar.Bounds.Width * at, bar.Bounds.Height / 2), window)!.Value;
            window.MouseDown(place, MouseButton.Left);
            window.MouseUp(place, MouseButton.Left);
        }
    }

    [Fact]
    public async Task 받은_날에_강화가_없고_남은_날이_있으면_받은_날의_수를_적는다()
    {
        var model = await Model(Server.Fixtures());
        Assert.Equal("받아 둔 강화 이력이 없습니다", model.EmptyGuide?.Title);
        model.FetchCommand.Execute(null);
        await Until(() => !model.IsFetching && model.Plan?.CallCount == 0);
        Assert.Equal("이 기간에는 강화하지 않았습니다", model.EmptyGuide?.Title);
        await model.SelectPeriodCommand.ExecuteAsync(EnhancementPeriod.Month);
        Assert.Equal("받은 7일에는 강화하지 않았습니다", model.EmptyGuide?.Title);
    }

    [AvaloniaFact]
    public async Task 앞_기간의_표가_늦게_와도_고른_기간의_것을_보인다()
    {
        using var answer = new ManualResetEventSlim();
        var isFirst = true;
        var last = GameDate.LatestRecorded(DateTimeOffset.UtcNow);
        var store = Open();
        var seed = new StubTransport(address => (200, address.Resource() is not "starforce" and var kind
            ? $$"""{"count":0,"{{kind}}_history":[]}"""
            : $$"""{"count":1,"starforce_history":[{"id":"{{address.Query("date")}}","item_upgrade_result":"성공","before_starforce_count":10,"after_starforce_count":11,"character_name":"가","date_create":"{{address.Query("date")}}T12:00:00.000+09:00"}]}"""));
        await Loader(seed, store).LoadEnhancementsAsync(await store.EnhancementPlanAsync(AccountId.Parse("account")!, last, last), cancellation: Cancellation);
        // 계정을 모르면 먼저 묻는다. 앞 기간의 답만 붙잡아 두어 늦게 오게 한다.
        var app = new TestApp(store, new MemoryKeyStore("dummy"), new StubTransport(address =>
        {
            if (isFirst)
            {
                isFirst = false;
                Assert.True(answer.Wait(Limit, Cancellation));
            }
            return Server.Answer(address);
        }));
        await app.Access.LoadAsync();
        var model = new EnhancementModel(app.Access, store, new AppSettings());
        var view = new EnhancementView { DataContext = model };
        var window = new Window { Width = 1000, Height = 700, Content = view };
        window.Show();
        Pick("90일");
        await Until(() => !isFirst);
        Pick("30일");
        await Until(() => model.DayBars.Count == 30);
        answer.Set();
        // 늦게 온 것이 화면에 닿을 만큼 기다린다.
        for (var i = 0; i < 20; i++) await Task.Delay(10, Cancellation);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(("30일", 30), (Buttons().Single(button => button.Classes.Contains("selected")).Content, model.DayBars.Count));
        Assert.Contains("30일 중 1일 받음", view.GetVisualDescendants().OfType<TextBlock>().Select(text => text.Text));
        window.Close();

        IEnumerable<Button> Buttons() => view.GetVisualDescendants().OfType<Button>().Where(button => button.Classes.Contains("choice"));

        void Pick(string title)
        {
            Dispatcher.UIThread.RunJobs();
            Buttons().Single(button => button.Content is string text && text == title).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }
    }

    [Fact]
    public async Task 장비가_많으면_끊어_보이고_기간을_바꾸면_처음부터_보인다()
    {
        var store = Open();
        var last = GameDate.LatestRecorded(DateTimeOffset.UtcNow);
        var seed = new StubTransport(address =>
        {
            var (kind, date) = (address.Resource(), address.Query("date"));
            var items = kind == "cube" && date == last.ToString()
                ? string.Join(",", Enumerable.Range(0, 200).Select(n =>
                    $$"""{"id":"{{n}}","cube_type":"큐브","target_item":"장비 {{n}}","upgrade_guarantee_count":{{n}},"character_name":"가","date_create":"{{date}}T12:00:00.000+09:00","after_additional_potential_option":[{"value":"a","grade":"에픽"}]}"""))
                : "";
            return (200, $$"""{"count":0,"next_cursor":null,"{{kind}}_history":[{{items}}]}""");
        });
        var account = AccountId.Parse("account")!;
        await Loader(seed, store).LoadEnhancementsAsync(await store.EnhancementPlanAsync(account, last, last), cancellation: Cancellation);
        var app = new TestApp(store, new MemoryKeyStore("dummy"), Server.Fixtures(), new AppSettings { Account = "account" });
        await app.Access.LoadAsync();
        var model = new EnhancementModel(app.Access, store, new AppSettings());
        var loading = model.LoadAsync();
        Assert.Equal("강화 이력을 불러오는 중", model.EmptyGuide?.Title);
        await loading;
        Assert.Null(model.EmptyGuide);
        Assert.Equal(EnhancementModel.GearPageSize, model.GearRows.Count);
        Assert.Equal(new GearStatRow("장비 1", "가 · 에디셔널", "에픽", null, 1, last.ShortText()), model.GearRows[1]);
        Assert.Equal("장비 더 보기 (140개 남음)", model.MoreGearText);
        model.ShowMoreGearCommand.Execute(null);
        Assert.Equal((180, "장비 더 보기 (20개 남음)"), (model.GearRows.Count, model.MoreGearText));
        model.ShowMoreGearCommand.Execute(null);
        Assert.Equal((200, null), (model.GearRows.Count, model.MoreGearText));

        await model.SelectPeriodCommand.ExecuteAsync(EnhancementPeriod.Month);
        Assert.Equal(EnhancementModel.GearPageSize, model.GearRows.Count);
    }

    [Fact]
    public async Task 보통_범위와_장비별_스타포스와_쌓은_횟수를_적고_강화가_없으면_비운다()
    {
        var store = Open();
        var last = GameDate.LatestRecorded(DateTimeOffset.UtcNow);
        var day = last.AddDays(-15);
        // 보름 전에 17성을 100번, 유니크에서 블랙 큐브를 100번, 레전드리에서 다른 큐브를 했고 그날 장비가 예순둘이다.
        var seed = new StubTransport(address =>
        {
            var kind = address.Resource();
            var items = address.Query("date") != day.ToString() ? [] : kind switch
            {
                "starforce" => Enumerable.Range(0, 100).Select(n =>
                    $$"""{"id":"{{n}}","target_item":"장비 {{n % 62}}","item_upgrade_result":"{{(n == 0 ? "파괴" : "실패(유지)")}}","before_starforce_count":17,"after_starforce_count":{{(n == 0 ? 12 : 17)}},"character_name":"가","date_create":"{{day}}T12:00:00.000+09:00"}"""),
                "cube" => Enumerable.Range(0, 102).Select(n =>
                {
                    var (name, grade) = n < 100 ? ("블랙 큐브", "유니크") : ("큐브", "레전드리");
                    return $$"""{"id":"{{n}}","cube_type":"{{name}}","target_item":"모자","upgrade_guarantee_count":{{(n < 100 ? 100 - n : 0)}},"character_name":"가","date_create":"{{day}}T12:00:00.000+09:00","before_potential_option":[{"grade":"{{grade}}"}],"after_potential_option":[{"grade":"{{grade}}"}]}""";
                }),
                _ => Enumerable.Empty<string>(),
            };
            return (200, $$"""{"count":0,"next_cursor":null,"{{kind}}_history":[{{string.Join(",", items)}}]}""");
        });
        await Loader(seed, store).LoadEnhancementsAsync(await store.EnhancementPlanAsync(AccountId.Parse("account")!, day, day), cancellation: Cancellation);
        var app = new TestApp(store, new MemoryKeyStore("dummy"), Server.Fixtures(), new AppSettings { Account = "account" });
        await app.Access.LoadAsync();
        var model = new EnhancementModel(app.Access, store, new AppSettings());
        await model.SelectPeriodCommand.ExecuteAsync(EnhancementPeriod.Month);
        await model.LoadAsync();

        var stage = Assert.Single(model.StarforceRows);
        Assert.Equal((0, "보통 9~23", 1, "보통 2~12"), (stage.Successes, stage.UsualSuccesses, stage.Destroyed, stage.UsualDestroyed));
        Assert.Equal(
            [new PotentialStatRow("블랙 큐브", "유니크", "유니크에서", 100, "0", "보통 0~4", "0.0%", true, 0), new PotentialStatRow("큐브", "레전드리", "레전드리", 2, "-", null, "-", false, 0)],
            model.PotentialRows);
        Assert.Equal(OfficialOdds.Current.UsualNote, model.UsualNote);
        Assert.Equal([new GuaranteeRow("블랙 큐브", "가 ·", "유니크", "유니크에서", 100, "107", day.ShortText())], model.GuaranteeRows);
        var gear = model.StarforceGearRows[0];
        Assert.Equal(("장비 0", "가", 2, 1, $"12성 · {day.ShortText()}"), (gear.Item, gear.Character, gear.Tries, gear.Destroyed, gear.LastTry));
        Assert.Equal((EnhancementModel.GearPageSize, "장비 더 보기 (2개 남음)"), (model.StarforceGearRows.Count, model.MoreStarforceGearText));
        model.ShowMoreStarforceGearCommand.Execute(null);
        Assert.Equal((62, null), (model.StarforceGearRows.Count, model.MoreStarforceGearText));

        await model.SelectPeriodCommand.ExecuteAsync(EnhancementPeriod.Week);
        Assert.Empty(model.StarforceGearRows);
        Assert.Empty(model.GuaranteeRows);
        Assert.Null(model.UsualNote);
    }

    [Fact]
    public async Task 받다가_멈추면_다시_센_뒤에도_안내가_남고_기간을_바꾸면_사라진다()
    {
        using var asked = new ManualResetEventSlim();
        using var answer = new ManualResetEventSlim();
        var model = await Model(new StubTransport(address =>
        {
            asked.Set();
            Assert.True(answer.Wait(Limit, Cancellation));
            return Server.Answer(address);
        }));
        model.FetchCommand.Execute(null);
        Assert.True(asked.Wait(Limit, Cancellation));
        model.StopCommand.Execute(null);
        answer.Set();
        // 받기 버튼은 다시 센 뒤에 돌아온다.
        await Until(() => model is { ShowsFetchButton: true, Notice: not null });
        Assert.Equal("멈췄습니다. 다시 누르면 남은 날부터 이어집니다.", model.Notice);
        // 다른 화면에 다녀와도 남는다.
        await model.LoadAsync();
        Assert.NotNull(model.Notice);
        await model.SelectPeriodCommand.ExecuteAsync(EnhancementPeriod.Month);
        Assert.Null(model.Notice);
    }

    /// <param name="answered">점검이 시작되기 전에 답한 건수. 하루에 세 건이다.</param>
    [Theory]
    [InlineData(0, "넥슨 점검 중입니다.")]
    [InlineData(2, "넥슨 점검 중입니다.")]
    [InlineData(3, "넥슨 점검 중입니다. 받은 날까지는 저장했습니다.")]
    public async Task 받다가_점검을_만나면_다시_센_뒤에도_까닭이_남는다(int answered, string notice)
    {
        var count = 0;
        var model = await Model(new StubTransport(address => count++ < answered ? Server.Answer(address) : (400, Stub.Error("OPENAPI00010"))));
        model.FetchCommand.Execute(null);
        await Until(() => model is { ShowsFetchButton: true, Notice: not null });
        Assert.Equal(notice, model.Notice);
    }

    [Fact]
    public async Task 키가_없으면_키를_넣으라고_한다()
    {
        var app = new TestApp(Open(), new MemoryKeyStore(), Server.Fixtures());
        await app.Main.OpenAsync();
        app.Main.Selected = app.PageRow(Destination.Enhancement);
        var model = Assert.IsType<EnhancementModel>(app.Main.Detail);
        await Until(() => model.EmptyGuide is not null);
        Assert.Equal("내 API 키가 필요합니다", model.EmptyGuide!.Title);
        Assert.False(model.ShowsFetchButton);
    }

    [Fact]
    public async Task 받다가_실패한_뒤에_키를_지우면_다시_받으라고_하지_않는다()
    {
        var app = new TestApp(Open(), new MemoryKeyStore("dummy"), new StubTransport(400, Stub.Error("OPENAPI00010")), new AppSettings { Account = "account" });
        await app.Main.OpenAsync();
        app.Main.Selected = app.PageRow(Destination.Enhancement);
        var model = Assert.IsType<EnhancementModel>(app.Main.Detail);
        await Until(() => model.ShowsFetchButton);
        Assert.Equal("받아 둔 강화 이력이 없습니다", model.EmptyGuide!.Title);
        model.FetchCommand.Execute(null);
        await Until(() => model is { ShowsFetchButton: true, Notice: not null });

        await app.Access.DeleteKeyAsync();
        await model.LoadAsync();
        Assert.Null(model.Notice);
        // 받기 버튼을 누를 수 없으니 그것을 누르라고 하지 않는다.
        Assert.False(model.CanFetch);
        Assert.Equal("내 API 키가 필요합니다", model.EmptyGuide!.Title);
    }

    [Theory]
    [InlineData(null, "연결하지 못했습니다", "네트워크를 확인하고 다시 받아 주세요.")]
    [InlineData("OPENAPI00010", "강화 이력을 불러오지 못했습니다", "넥슨 점검 중입니다.")]
    public async Task 계정을_알아내지_못하면_다시_받는_버튼을_보인다(string? code, string title, string text)
    {
        var isDown = true;
        var store = Open();
        var app = new TestApp(store, new MemoryKeyStore("dummy"), new StubTransport(address =>
            !isDown ? Server.Answer(address) : code is null ? throw new HttpRequestException() : (400, Stub.Error(code))));
        await app.Access.LoadAsync();
        var model = new EnhancementModel(app.Access, store, new AppSettings());
        await model.LoadAsync();
        Assert.Equal((title, text), (model.EmptyGuide!.Title, model.EmptyGuide.Text));

        isDown = false;
        Assert.NotNull(model.EmptyGuide.Action);
        model.EmptyGuide.Action.Command.Execute(null);
        await Until(() => model.ShowsFetchButton);
        Assert.Equal("받아 둔 강화 이력이 없습니다", model.EmptyGuide!.Title);
    }

    [Fact]
    public async Task 소울_잠재능력은_켠_때만_받고_끄거나_키를_지워도_받은_것은_남는다()
    {
        var settings = new AppSettings { Account = "account" };
        var server = new StubTransport(address => (200, address.Resource() is not "soul-potential" and var kind
            ? $$"""{"count":0,"{{kind}}_history":[]}"""
            : $$"""{"count":1,"soul_potential_history":[{"id":"{{address.Query("date")}}","item_upgrade_result":"모르는 결과","target_item":"시험 무기","character_name":"가","date_create":"{{address.Query("date")}}T12:00:00.000+09:00"}]}"""));
        var app = new TestApp(Open(), new MemoryKeyStore("dummy"), server, settings);
        await app.Main.OpenAsync();
        app.Main.Selected = app.PageRow(Destination.Enhancement);
        var model = Assert.IsType<EnhancementModel>(app.Main.Detail);
        await Until(() => model.CanFetch);
        Assert.Equal((false, true, "호출 21건 이상"), (model.IncludesSoulPotential, model.ShowsSoulChoice, model.StatusText));
        await Fetch();
        Assert.Equal("이 기간의 이력이 모두 있습니다.", model.StatusText);

        // 이미 받은 날에는 그것만 더 든다.
        model.IncludesSoulPotential = true;
        Assert.True(settings.IncludesSoulPotential);
        await Until(() => model.CanFetch);
        Assert.Equal("호출 7건 이상", model.StatusText);
        var before = server.Requests.Count;
        await Fetch();
        Assert.All(server.Requests.Skip(before), request => Assert.Equal("soul-potential", request.Address.Resource()));
        Assert.Equal(7, server.Requests.Count - before);
        Assert.Equal([new PotentialStatRow("소울 잠재능력 재설정", "", "", 7, "-", null, "-", false, 0)], model.PotentialRows);
        Assert.EndsWith("모르는 결과 7회", model.UnknownNotice);
        Assert.Equal("가 · 소울", Assert.Single(model.GearRows).Owner);

        model.IncludesSoulPotential = false;
        await model.SelectPeriodCommand.ExecuteAsync(EnhancementPeriod.Month);
        Assert.Equal(("호출 69건 이상", 7), (model.StatusText, model.PotentialRows[0].Tries));

        model.IncludesSoulPotential = true;
        await app.Access.DeleteKeyAsync();
        await model.LoadAsync();
        Assert.Equal((false, false, false), (settings.IncludesSoulPotential, model.IncludesSoulPotential, model.ShowsSoulChoice));
        Assert.Equal(7, model.PotentialRows[0].Tries);

        async Task Fetch()
        {
            model.FetchCommand.Execute(null);
            Assert.True(model.IsFetching);
            await Until(() => !model.IsFetching && model.Plan?.CallCount == 0);
        }
    }

    [Fact]
    public async Task 켜_둔_채_날이_바뀌면_부르지_않고_새_날을_더해_다시_센다()
    {
        var server = new StubTransport(address => (200, address.Resource() is not "cube" and var kind
            ? $$"""{"count":0,"{{kind}}_history":[]}"""
            : $$"""{"count":70,"cube_history":[{{string.Join(",", Enumerable.Range(0, 70).Select(n => $$"""{"id":"{{address.Query("date")}} {{n}}","cube_type":"큐브","target_item":"장비 {{n}}","character_name":"가","date_create":"{{address.Query("date")}}T12:00:00.000+09:00"}"""))}}]}"""));
        var app = new TestApp(Open(), new MemoryKeyStore("dummy"), server, new AppSettings { Account = "account" });
        await app.Main.OpenAsync();
        app.Main.Selected = app.PageRow(Destination.Enhancement);
        var model = Assert.IsType<EnhancementModel>(app.Main.Detail);
        await Until(() => model.CanFetch);
        model.FetchCommand.Execute(null);
        await Until(() => !model.IsFetching && model.Plan?.CallCount == 0);
        model.ShowMoreGearCommand.Execute(null);
        Assert.Equal(("이 기간의 이력이 모두 있습니다.", 70), (model.StatusText, model.GearRows.Count));

        var (before, plan, choices) = (server.Requests.Count, model.Plan, model.CharacterChoices);
        var newDay = GameDate.LatestRecorded(DateTimeOffset.UtcNow).AddDays(2).Start.AddHours(2);
        // 전날 이력은 02:00 부터 받을 수 있다.
        await model.RecountAsync(newDay.AddMinutes(-1));
        Assert.Same(plan, model.Plan);
        await model.RecountAsync(newDay);
        Assert.Equal(("호출 3건 이상", true), (model.StatusText, model.ShowsFetchButton));
        // 펼쳐 둔 장비와 고르는 칸은 그대로다.
        Assert.Equal(70, model.GearRows.Count);
        Assert.Same(choices, model.CharacterChoices);

        // 창으로 돌아올 때와 10분마다의 확인에서 부른다.
        await app.Main.RefreshOldScheduleAsync();
        await Until(() => model.StatusText == "이 기간의 이력이 모두 있습니다.");
        await app.Main.RefreshIfDayChangedAsync(newDay);
        await Until(() => model.StatusText == "호출 3건 이상");
        Assert.All(server.Requests.Skip(before), request => Assert.DoesNotContain("history", request.Address.AbsolutePath, StringComparison.Ordinal));
    }

    [Fact]
    public async Task 받는_동안과_계정을_모를_때는_날이_바뀌어도_다시_세지_않는다()
    {
        using var asked = new ManualResetEventSlim();
        using var answer = new ManualResetEventSlim();
        var tomorrow = DateTimeOffset.UtcNow.AddDays(1);
        var model = await Model(new StubTransport(address =>
        {
            asked.Set();
            Assert.True(answer.Wait(Limit, Cancellation));
            return Server.Answer(address);
        }));
        var plan = model.Plan;
        model.FetchCommand.Execute(null);
        Assert.True(asked.Wait(Limit, Cancellation));
        await model.RecountAsync(tomorrow);
        Assert.Same(plan, model.Plan);
        model.StopCommand.Execute(null);
        answer.Set();
        await Until(() => model is { ShowsFetchButton: true, Notice: not null });
        // 다 센 뒤에는 어제의 안내를 거둔다.
        await model.RecountAsync(tomorrow);
        Assert.Null(model.Notice);

        var server = Server.Fixtures();
        var app = new TestApp(Open(), new MemoryKeyStore("dummy"), server);
        await app.Access.LoadAsync();
        await new EnhancementModel(app.Access, Open(), new AppSettings()).RecountAsync(tomorrow);
        Assert.Empty(server.Requests);
    }

    /// <summary>계정은 이미 알고, 이력을 받기 전의 화면.</summary>
    private async Task<EnhancementModel> Model(StubTransport server)
    {
        var store = Open();
        var app = new TestApp(store, new MemoryKeyStore("dummy"), server, new AppSettings { Account = "account" });
        await app.Access.LoadAsync();
        var model = new EnhancementModel(app.Access, store, new AppSettings());
        await model.LoadAsync();
        return model;
    }


    [Fact]
    public async Task 키도_받은_것도_없으면_고르는_줄을_숨긴다()
    {
        var store = Open();
        var app = new TestApp(store, new MemoryKeyStore(), Server.Fixtures());
        await app.Access.LoadAsync();
        var model = new EnhancementModel(app.Access, store, new AppSettings());
        await model.LoadAsync();
        Assert.False(model.ShowsControls);
        await app.Access.SaveAsync(MapleDock.Core.OpenApi.ApiKey.Parse("dummy")!);
        await model.LoadAsync();
        Assert.True(model.ShowsControls);
    }
}
