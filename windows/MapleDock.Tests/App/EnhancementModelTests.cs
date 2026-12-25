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
        var model = new EnhancementModel(app.Access, store);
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
        var model = new EnhancementModel(app.Access, store);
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
        var model = new EnhancementModel(app.Access, store);
        await model.LoadAsync();
        Assert.Equal((title, text), (model.EmptyGuide!.Title, model.EmptyGuide.Text));

        isDown = false;
        Assert.NotNull(model.EmptyGuide.Action);
        model.EmptyGuide.Action.Command.Execute(null);
        await Until(() => model.ShowsFetchButton);
        Assert.Equal("받아 둔 강화 이력이 없습니다", model.EmptyGuide!.Title);
    }

    /// <summary>계정은 이미 알고, 이력을 받기 전의 화면.</summary>
    private async Task<EnhancementModel> Model(StubTransport server)
    {
        var store = Open();
        var app = new TestApp(store, new MemoryKeyStore("dummy"), server, new AppSettings { Account = "account" });
        await app.Access.LoadAsync();
        var model = new EnhancementModel(app.Access, store);
        await model.LoadAsync();
        return model;
    }

    private static async Task Until(Func<bool> condition)
    {
        for (var i = 0; i < 300 && !condition(); i++) await Task.Delay(10, Cancellation);
        Assert.True(condition());
    }
}
