using Avalonia.Controls;
using Avalonia.Headless.XUnit;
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

        await model.SelectPeriodCommand.ExecuteAsync(EnhancementPeriod.Week);
        Assert.NotNull(model.EmptyGuide);
        Assert.False(model.ShowsCharacterRows);
        Assert.Empty(model.CharacterRows);
        Assert.Empty(model.Tiles);
        Assert.Empty(model.DayBars);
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
                Assert.True(answer.Wait(TimeSpan.FromSeconds(5), Cancellation));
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
        Assert.Contains("30일 중", view.GetVisualDescendants().OfType<TextBlock>().Select(text => text.Text));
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
        Assert.Equal(new GearStatRow("장비 1", "가 · 에디셔널", "에픽", 1, 1, last.ShortText()), model.GearRows[1]);
        Assert.Equal("장비 더 보기 (140개 남음)", model.MoreGearText);
        model.ShowMoreGearCommand.Execute(null);
        Assert.Equal((180, "장비 더 보기 (20개 남음)"), (model.GearRows.Count, model.MoreGearText));
        model.ShowMoreGearCommand.Execute(null);
        Assert.Equal((200, null), (model.GearRows.Count, model.MoreGearText));

        await model.SelectPeriodCommand.ExecuteAsync(EnhancementPeriod.Month);
        Assert.Equal(EnhancementModel.GearPageSize, model.GearRows.Count);
    }

    [Fact]
    public async Task 받다가_멈추면_다시_센_뒤에도_안내가_남고_기간을_바꾸면_사라진다()
    {
        using var asked = new ManualResetEventSlim();
        using var answer = new ManualResetEventSlim();
        var model = await Model(new StubTransport(address =>
        {
            asked.Set();
            Assert.True(answer.Wait(TimeSpan.FromSeconds(5), Cancellation));
            return Server.Answer(address);
        }));
        model.FetchCommand.Execute(null);
        Assert.True(asked.Wait(TimeSpan.FromSeconds(5), Cancellation));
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

    [Fact]
    public async Task 받다가_점검을_만나면_다시_센_뒤에도_까닭이_남는다()
    {
        var model = await Model(new StubTransport(400, Stub.Error("OPENAPI00010")));
        model.FetchCommand.Execute(null);
        await Until(() => model is { ShowsFetchButton: true, Notice: not null });
        Assert.Equal("넥슨 점검 중입니다. 받은 날까지는 저장했습니다.", model.Notice);
    }

    [Fact]
    public async Task 키가_없으면_키를_넣으라고_한다()
    {
        var app = new TestApp(Open(), new MemoryKeyStore(), Server.Fixtures());
        await app.Main.OpenAsync();
        app.Main.Selected = app.PageRow(Destination.Enhancement);
        var model = Assert.IsType<EnhancementModel>(app.Main.Detail);
        await Until(() => model.EmptyGuide is not null);
        Assert.Equal("API 키를 넣어 주세요", model.EmptyGuide!.Title);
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
        Assert.Equal("API 키를 넣어 주세요", model.EmptyGuide!.Title);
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
        Assert.Equal([new PotentialStatRow("소울 잠재능력 재설정", 7, 0, "0.0%", 0)], model.PotentialRows);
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
            Assert.True(answer.Wait(TimeSpan.FromSeconds(5), Cancellation));
            return Server.Answer(address);
        }));
        var plan = model.Plan;
        model.FetchCommand.Execute(null);
        Assert.True(asked.Wait(TimeSpan.FromSeconds(5), Cancellation));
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

    private static async Task Until(Func<bool> condition)
    {
        for (var i = 0; i < 300 && !condition(); i++) await Task.Delay(10, Cancellation);
        Assert.True(condition());
    }
}
