using MapleDock.App.Characters;
using MapleDock.App.Overview;
using MapleDock.App.Settings;
using MapleDock.App.Shared;

namespace MapleDock.Tests.App;

public class MainModelTests : StoreTests
{
    [Fact]
    public async Task 키를_처음_넣으면_계정_캐릭터를_불러온다()
    {
        var app = new TestApp(Open(), new MemoryKeyStore(), Server.Fixtures());
        await app.Main.OpenAsync();
        Assert.Equal("API 키를 넣어 주세요", Assert.IsType<Guide>(app.Main.Detail).Title);
        Assert.False(app.Main.SyncCommand.CanExecute(null));

        await app.Access.SaveAsync(Core.OpenApi.ApiKey.Parse("dummy")!);
        await Until(() => app.Names.Any());
        Assert.Equal(["시험하나", "시험둘", "시험셋"], app.Names);
    }

    [Fact]
    public async Task 첫_캐릭터를_열고_저장된_값이_없으면_받는다()
    {
        var (app, server) = await Ready();
        var model = Assert.IsType<CharacterModel>(app.Main.Detail);
        await Until(() => model.Overview is OverviewModel);
        Assert.Equal("1234만 5678", ((OverviewModel)model.Overview).CombatPower);
        var calls = server.Requests.Count;

        await model.RefreshCommand.ExecuteAsync(null);
        Assert.StartsWith("받은 지 15분이 안 돼", model.Notice);
        Assert.Equal(calls, server.Requests.Count);
    }

    [Fact]
    public async Task 숨긴_캐릭터는_접어_두고_월드로_거를_수_있다()
    {
        var (app, _) = await Ready();
        await app.Main.ToggleListedCommand.ExecuteAsync(app.Row("시험하나"));
        Assert.Equal(["시험둘", "시험셋"], app.Names);
        Assert.IsType<Guide>(app.Main.Detail);

        app.Main.ToggleHiddenCommand.Execute(null);
        Assert.Equal(["시험둘", "시험셋", "시험하나"], app.Names);
        Assert.Null(app.Main.Selected);
        await app.Main.ToggleListedCommand.ExecuteAsync(app.Row("시험하나"));

        app.Main.World = app.Main.Worlds.Single(world => world.Name == "스카니아");
        Assert.Equal(["시험둘", "시험셋"], app.Names);
        Assert.Equal("스카니아 (2)", app.Main.World?.Label);
    }

    [Fact]
    public async Task 닉네임으로_추가한_캐릭터는_열고_뺄_수_있다()
    {
        var (app, _) = await Ready();
        Assert.False(app.Main.AddCommand.CanExecute(null));
        app.Main.NewName = " 시험캐릭터 ";
        await app.Main.AddCommand.ExecuteAsync(null);
        Assert.Equal("시험캐릭터", Assert.IsType<CharacterItem>(app.Main.Selected).Character.Name);
        Assert.Null(app.Main.NewName);
        await app.Main.ToggleListedCommand.ExecuteAsync(app.Row("시험캐릭터"));
        Assert.DoesNotContain("시험캐릭터", app.Names);
    }

    [Fact]
    public async Task 옥션은_다른_화면에_다녀와도_그대로_둔다()
    {
        var (app, _) = await Ready();
        Assert.Null(app.Main.Auction);
        app.Main.Selected = app.PageRow(Destination.Auction);
        var auction = app.Main.Auction;
        Assert.NotNull(auction);
        Assert.True(app.Main.IsAuctionOpen);

        app.Main.Selected = app.PageRow(Destination.Settings);
        Assert.False(app.Main.IsAuctionOpen);
        Assert.IsType<SettingsModel>(app.Main.Detail);
        Assert.Same(auction, app.Main.Auction);
    }

    [Fact]
    public async Task 받지_못하면_이유를_알리고_저장된_값은_남는다()
    {
        var store = Open();
        var first = new TestApp(store, new MemoryKeyStore("dummy"), Server.Fixtures());
        await first.Main.OpenAsync();

        var app = new TestApp(store, new MemoryKeyStore("dummy"), new StubTransport(429, ""));
        await app.Main.OpenAsync();
        await app.Main.SyncCommand.ExecuteAsync(null);
        Assert.Equal("넥슨 API 호출량을 넘었습니다. 잠시 뒤 다시 시도해 주세요.", app.Library.Error);
        Assert.Equal(3, app.Names.Count());
    }

    [Fact]
    public async Task 키를_바꾸면_그_계정의_캐릭터로_다시_불러온다()
    {
        var name = "시험하나";
        var server = new StubTransport(address => (200, address.Resource() == "list"
            ? $$"""{"account_list":[{"account_id":"-","character_list":[{"ocid":"{{name}}","character_name":"{{name}}","world_name":"-","character_class":"-","character_level":1}]}]}"""
            : Stub.FixtureText(address.Resource())));
        var app = new TestApp(Open(), new MemoryKeyStore("dummy"), server);
        await app.Main.OpenAsync();
        Assert.IsType<CharacterModel>(app.Main.Detail);

        name = "시험둘";
        await app.Access.SaveAsync(Core.OpenApi.ApiKey.Parse("other")!);
        await Until(() => app.Names.SequenceEqual(["시험둘"]));
        Assert.Null(app.Main.Selected);
        Assert.IsType<Guide>(app.Main.Detail);
    }

    [Fact]
    public async Task 저장된_목록이_있으면_켤_때_다시_받지_않는다()
    {
        var store = Open();
        await new TestApp(store, new MemoryKeyStore("dummy"), Server.Fixtures()).Main.OpenAsync();
        var server = Server.Fixtures();
        var app = new TestApp(store, new MemoryKeyStore("dummy"), server);
        await app.Main.OpenAsync();
        Assert.Equal(3, app.Names.Count());
        Assert.DoesNotContain(server.Requests, request => request.Address.Resource() == "list");
    }

    [Fact]
    public async Task 키를_바꾸거나_지우면_앞의_키로는_부르지_않는다()
    {
        var (app, server) = await Ready();
        var first = app.Access.Client!;
        await app.Access.SaveAsync(Core.OpenApi.ApiKey.Parse("other")!);
        var second = app.Access.Client!;
        await app.Access.DeleteKeyAsync();
        var calls = server.Requests.Count;
        foreach (var client in new[] { first, second })
        {
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.GetAsync(Core.OpenApi.Endpoint.CharacterList, cancellation: Cancellation));
        }
        Assert.Equal(calls, server.Requests.Count);
    }

    private async Task<(TestApp App, StubTransport Server)> Ready()
    {
        var server = Server.Fixtures();
        var app = new TestApp(Open(), new MemoryKeyStore("dummy"), server);
        await app.Main.OpenAsync();
        return (app, server);
    }

    private static async Task Until(Func<bool> condition)
    {
        for (var i = 0; i < 200 && !condition(); i++) await Task.Delay(10, Cancellation);
        Assert.True(condition());
    }
}
