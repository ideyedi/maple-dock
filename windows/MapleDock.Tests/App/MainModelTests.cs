using Avalonia.Headless.XUnit;
using MapleDock.App.Characters;
using MapleDock.App.Compare;
using MapleDock.App.Dummy;
using MapleDock.App.Enhancement;
using MapleDock.App.Equipment;
using MapleDock.App.Hexa;
using MapleDock.App.History;
using MapleDock.App.Listing;
using MapleDock.App.Overview;
using MapleDock.App.Potions;
using MapleDock.App.Settings;
using MapleDock.App.Shared;
using MapleDock.App.Skills;
using MapleDock.App.WeeklyBoss;
using MapleDock.Core.Bosses;
using MapleDock.Core.Models;
using MapleDock.Core.OpenApi;
using MapleDock.Core.Storage;

namespace MapleDock.Tests.App;

public class MainModelTests : StoreTests
{
    [Fact]
    public async Task 키를_처음_넣으면_계정_캐릭터를_불러온다()
    {
        var app = new TestApp(Open(), new MemoryKeyStore(), Server.Fixtures());
        await app.Main.OpenAsync();
        var form = Assert.IsType<KeyForm>(app.Main.Detail);
        Assert.False(app.Main.SyncCommand.CanExecute(null));

        form.Text = "dummy";
        await form.SaveCommand.ExecuteAsync(null);
        await Until(() => app.Names.Any());
        Assert.Equal(["시험하나", "시험둘", "시험셋"], app.Names);
    }

    [Fact]
    public async Task 거절된_키는_첫_화면에서_다시_넣는다()
    {
        var isValid = false;
        var app = new TestApp(Open(), new MemoryKeyStore(), new StubTransport(address => isValid ? Server.Answer(address) : (400, Stub.Error("OPENAPI00005"))));
        await app.Main.OpenAsync();
        await Save("dummy");
        await Until(() => app.Main.Detail is KeyForm { Error: KeyForm.Rejected });
        await Save("dummy2");
        await Until(() => app.Main.Detail is KeyForm { Error: KeyForm.Rejected, Text: null });

        isValid = true;
        await Save("dummy3");
        await Until(() => app.Names.Any());
        Assert.IsType<Guide>(app.Main.Detail);

        Task Save(string key)
        {
            var form = Assert.IsType<KeyForm>(app.Main.Detail);
            form.Text = key;
            return form.SaveCommand.ExecuteAsync(null);
        }
    }

    [Fact]
    public async Task 저장에_실패하면_첫_화면에_쓰던_키와_까닭을_남긴다()
    {
        var keys = new MemoryKeyStore();
        var app = new TestApp(Open(), keys, Server.Fixtures());
        await app.Main.OpenAsync();
        var form = Assert.IsType<KeyForm>(app.Main.Detail);
        form.Text = "dummy";
        keys.IsBroken = true;
        await form.SaveCommand.ExecuteAsync(null);
        await app.Library.LoadAsync();
        Assert.Same(form, app.Main.Detail);
        Assert.Equal(("dummy", "키를 저장하지 못했습니다."), (form.Text, form.Error));
    }

    [Fact]
    public async Task 키를_지우면_캐릭터가_없을_때만_첫_화면으로_간다()
    {
        var empty = new TestApp(Open(), new MemoryKeyStore("dummy"), new StubTransport(200, """{"account_list":[]}"""));
        await empty.Main.OpenAsync();
        await Delete(empty);
        Assert.IsType<KeyForm>(empty.Main.Detail);
        Assert.Null(empty.Main.Selected);

        var (app, _) = await Ready();
        await Delete(app);
        Assert.IsType<SettingsModel>(app.Main.Detail);
        await app.Main.ToggleListedCommand.ExecuteAsync(app.Row("시험하나"));
        app.Main.Selected = app.Row("시험둘");
        await app.Main.ToggleListedCommand.ExecuteAsync(app.Row("시험둘"));
        Assert.Equal("내 API 키가 필요합니다", Assert.IsType<Guide>(app.Main.Detail).Title);

        static async Task Delete(TestApp app)
        {
            app.Main.Selected = app.PageRow(Destination.Settings);
            await ((SettingsModel)app.Main.Detail!).Key.DeleteCommand.ExecuteAsync(null);
        }
    }

    [AvaloniaFact]
    public async Task 키를_지우면_심볼에_적은_수도_지운다()
    {
        var store = Open();
        await store.SaveSymbolDailyAsync("ocid-1", new SymbolDaily("20", "10"));
        var app = new TestApp(store, new MemoryKeyStore("dummy"), Server.Fixtures());
        await app.Access.LoadAsync();
        await new KeyForm(app.Access).DeleteCommand.ExecuteAsync(null);
        Assert.Equal(KeyState.Missing, app.Access.KeyState);
        Assert.Equal(SymbolDaily.Empty, await store.ReadLatestAsync("ocid-1", saved => saved.SymbolDaily()));
    }

    /// <summary>닉네임으로 더하고 빼는 일의 성패는 계정이 비었는지와 관계가 없다.</summary>
    [AvaloniaFact]
    public async Task 빈_계정과_목록을_받지_못한_것을_가려_알린다()
    {
        const string empty = """{"account_list":[]}""";
        (int, string) list = (400, Stub.Error("OPENAPI00010"));
        var isKnown = true;
        var app = new TestApp(Open(), new MemoryKeyStore("dummy"), new StubTransport(address => address.Resource() switch
        {
            "list" => list,
            "id" when !isKnown => (400, Stub.Error("OPENAPI00003")),
            _ => Server.Answer(address),
        }));
        await app.Main.OpenAsync();
        AssertFailed();

        // 목록을 받지 못한 뒤에 닉네임으로 더하고 빼도 계정이 비었다고 하지 않는다.
        await Add();
        var added = Assert.IsType<CharacterModel>(app.Main.Detail);
        await Until(() => !added.IsRefreshing);
        await app.Library.RemoveAsync(app.Library.Characters.Single());
        Assert.Null(app.Library.Error);
        AssertFailed();

        list = (200, empty);
        await app.Main.SyncCommand.ExecuteAsync(null);
        AssertEmpty();
        // 닉네임 추가가 실패해도 까닭은 남는다.
        isKnown = false;
        await Add();
        Assert.NotNull(app.Library.Error);
        AssertEmpty();

        // 다시 받다가 실패하면 앞의 결과를 믿지 않는다.
        list = (400, Stub.Error("OPENAPI00010"));
        await app.Main.SyncCommand.ExecuteAsync(null);
        AssertFailed();

        async Task Add()
        {
            app.Main.NewName = "시험캐릭터";
            await app.Main.AddCommand.ExecuteAsync(null);
        }

        void AssertFailed()
        {
            var guide = Assert.IsType<Guide>(app.Main.Detail);
            Assert.Equal(("캐릭터를 불러오지 못했습니다", "다시 받기"), (guide.Title, guide.Action?.Text));
        }

        void AssertEmpty()
        {
            var guide = Assert.IsType<Guide>(app.Main.Detail);
            Assert.Equal("캐릭터가 없습니다", guide.Title);
            Assert.Contains("다른 계정에 있으면", guide.Text);
        }
    }

    /// <summary>02:00 이나 자정을 넘기면 조회할 수 있는 날이 늘고, 어제가 가리키는 날도 바뀐다.</summary>
    [AvaloniaFact]
    public async Task 기록_탭을_연_채_날이_넘어가면_빠진_날을_다시_센다()
    {
        var last = GameDate.LatestRecorded(DateTimeOffset.UtcNow);
        var store = Open();
        await store.SaveRecordAsync(Stub.Fixture("basic"), CharacterResource.Basic, "ocid-1", last);
        await store.SaveRecordAsync(Stub.Fixture("stat"), CharacterResource.Stat, "ocid-1", last);
        await store.SaveRecordAsync(Stub.Fixture("item-equipment"), CharacterResource.ItemEquipment, "ocid-1", last);
        var app = new TestApp(store, new MemoryKeyStore("dummy"), Server.Fixtures());
        await app.Main.OpenAsync();
        app.Main.Selected = app.Row("시험하나");
        var model = Assert.IsType<CharacterModel>(app.Main.Detail);
        await model.SelectPageCommand.ExecuteAsync(CharacterPage.History);
        var history = Assert.IsType<HistoryModel>(model.PageContent);
        Assert.Null(history.LackingText);

        // 이틀 뒤의 02:00 에 하루 앞의 기록을 조회할 수 있게 된다.
        var two = last.AddDays(2).Start.AddHours(2);
        await app.Main.RefreshIfDayChangedAsync(two.AddMinutes(-1));
        await Until(() => !model.IsRefreshing);
        Assert.Null(history.LackingText);
        await app.Main.RefreshIfDayChangedAsync(two);
        await Until(() => history.LackingText == "어제 기록이 없습니다");

        // 다음 날 0시부터 02:00 까지는 그날이 어제가 아니다.
        await app.Main.RefreshIfDayChangedAsync(last.AddDays(3).Start);
        await Until(() => history.LackingText == $"{last.AddDays(1).LongText()} 기록이 없습니다");
    }

    /// <summary>연결 실패 그림은 저장된 값이 하나도 없을 때만 보인다.</summary>
    [Fact]
    public async Task 연결하지_못했고_저장된_값이_없으면_다시_받는_버튼을_보인다()
    {
        var isOnline = false;
        var app = new TestApp(Open(), new MemoryKeyStore("dummy"), new StubTransport(address => isOnline ? Server.Answer(address) : throw new HttpRequestException()));
        await app.Main.OpenAsync();
        await Until(() => app.Main.Detail is Guide { Art: GuideArt.Offline });
        isOnline = true;
        ((Guide)app.Main.Detail!).Action!.Command.Execute(null);
        await Until(() => app.Main.Detail is Guide { Title: "캐릭터를 골라 주세요" });
        // 월드 목록은 고르는 동안에만 보여, 안내에서 바로 고르러 간다.
        ((Guide)app.Main.Detail!).Action!.Command.Execute(null);
        Assert.True(app.Main.ShowsWorlds);

        isOnline = false;
        app.Main.PickCharacterCommand.Execute("ocid-2");
        var model = Assert.IsType<CharacterModel>(app.Main.Detail);
        await Until(() => model.PageContent is Guide { Art: GuideArt.Offline });
        isOnline = true;
        ((Guide)model.PageContent).Action!.Command.Execute(null);
        await Until(() => model.PageContent is OverviewModel && !model.IsRefreshing);

        // 스킬은 받은 적이 없지만 저장된 기본 정보가 있어 글자로만 알린다.
        isOnline = false;
        await model.SelectPageCommand.ExecuteAsync(CharacterPage.Skills);
        Assert.Equal(GuideArt.None, Assert.IsType<Guide>(model.PageContent).Art);
        Assert.NotNull(model.Notice);
    }

    [Fact]
    public async Task 첫_캐릭터를_열고_저장된_값이_없으면_받는다()
    {
        var (app, server) = await Ready();
        var model = Assert.IsType<CharacterModel>(app.Main.Detail);
        // 처음 받기가 끝나기 전에 다시 부르면 아무 일도 하지 않으므로 끝날 때까지 기다린다.
        await Until(() => model.Overview is OverviewModel && !model.IsRefreshing);
        Assert.Equal("1234만 5678", ((OverviewModel)model.Overview).Banner.CombatPower);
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

        // 캐릭터가 많은 월드가 앞이다.
        Assert.Equal([("", 3), ("스카니아", 2), ("크로아", 1)], app.Main.Worlds.Select(world => (world.Name, world.Count)));
        app.Main.Selected = app.Main.Worlds.Single(world => world.Name == "스카니아");
        Assert.Equal(["시험둘", "시험셋"], app.Names);
        Assert.Equal("스카니아, 캐릭터 2명", app.Main.Selected?.AccessibleName);
    }

    [Fact]
    public async Task 월드를_고르면_카드가_놓이고_카드를_고르면_그_캐릭터가_열린다()
    {
        var (app, server) = await Ready();
        app.Main.Selected = app.Row("시험하나");
        await Until(() => app.Main.Detail is CharacterModel { IsRefreshing: false, Overview: OverviewModel });
        var calls = server.Requests.Count;

        app.Main.Selected = app.Main.Worlds.Single(world => world.Name == "스카니아");
        var picker = Assert.IsType<CharacterPickerModel>(app.Main.Detail);
        Assert.Equal(["시험둘", "시험셋"], picker.Cards.Select(card => card.Item.Character.Name));
        // 열어 본 적 없는 캐릭터의 그림은 기본 정보 한 건씩만 받는다. 다시 열면 받지 않는다.
        await Until(() => picker.Cards.All(card => card.Image is not null));
        Assert.Equal(["basic", "basic"], server.Requests.Skip(calls).Select(request => request.Address.Resource()));

        app.Main.PickCharacterCommand.Execute("ocid-2");
        Assert.Equal(app.Row("시험둘"), app.Main.Selected);
        await Until(() => app.Main.Detail is CharacterModel { Ocid: "ocid-2", IsRefreshing: false, Overview: OverviewModel });
        calls = server.Requests.Count;
        app.Main.ShowPickerCommand.Execute(null);
        Assert.Equal("스카니아", Assert.IsType<WorldItem>(app.Main.Selected).Name);
        Assert.Equal(["시험둘"], picker.Cards.Where(card => card.IsActive).Select(card => card.Item.Character.Name));
        Assert.All(picker.Cards, card => Assert.NotNull(card.Image));
        Assert.Equal(calls, server.Requests.Count);

        // 다른 월드를 펼쳐 두었어도 위의 캐릭터를 누르면 그 캐릭터의 월드로 간다.
        app.Main.Selected = app.Main.Worlds.Single(world => world.Name == "크로아");
        app.Main.ShowPickerCommand.Execute(null);
        Assert.Equal(["시험둘", "시험셋"], app.Names);
    }

    [Theory]
    [InlineData("OPENAPI00003"), InlineData("OPENAPI00004"), InlineData("OPENAPI00009")]
    public async Task 그림을_받지_못한_캐릭터가_있어도_나머지는_받고_되풀이해_부르지_않는다(string code)
    {
        var server = new StubTransport(address => address.Resource() == "basic" && address.Query("ocid") == "ocid-2" ? (400, Stub.Error(code)) : Server.Answer(address));
        var app = new TestApp(Open(), new MemoryKeyStore("dummy"), server);
        await app.Main.OpenAsync();
        await Until(() => app.Main.Detail is CharacterModel { IsRefreshing: false });
        app.Main.Selected = app.Main.Worlds.Single(world => world.Name == "스카니아");
        var picker = Assert.IsType<CharacterPickerModel>(app.Main.Detail);
        await Until(() => picker.Cards.Any(card => card.Image is not null));
        Assert.Equal(["시험둘"], picker.Cards.Where(card => card.Image is null).Select(card => card.Item.Character.Name));
        var calls = server.Requests.Count;
        app.Main.Selected = app.PageRow(Destination.Settings);
        app.Main.Selected = app.Main.Worlds.Single(world => world.Name == "스카니아");
        await Task.Delay(100, Cancellation);
        Assert.Equal(calls, server.Requests.Count);
        Assert.Null(app.Library.Error);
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
        Assert.True(Assert.IsType<CharacterModel>(app.Main.Detail).IsManual);
        await app.Main.ToggleListedCommand.ExecuteAsync(app.Row("시험캐릭터"));
        Assert.DoesNotContain("시험캐릭터", app.Names);
        app.Main.Selected = app.Row("시험하나");
        Assert.False(Assert.IsType<CharacterModel>(app.Main.Detail).IsManual);
    }

    [Fact]
    public async Task 즐겨찾기는_앞에_모으고_켤_때_마지막에_본_것을_연다()
    {
        var (store, settings) = (Open(), new AppSettings { World = "크로아" });
        var app = await Start();
        // 즐겨찾기가 없으면 고른 월드의 첫 캐릭터를 연다.
        Assert.Equal("ocid-1", Opened(app));
        app.Main.Selected = app.Main.Worlds[0];
        app.Main.ToggleFavoriteCommand.Execute("ocid-3");
        app.Main.ToggleFavoriteCommand.Execute("ocid-2");
        Assert.Equal([("시험둘", true), ("시험셋", true), ("시험하나", false)], app.Main.Items.Select(item => (item.Character.Name, item.IsFavorite)));
        // 즐겨찾기를 아직 본 적이 없으면 맨 앞의 것이다.
        Assert.Equal("ocid-2", Opened(await Start()));

        app.Main.PickCharacterCommand.Execute("ocid-3");
        Assert.True(app.Main.SwitcherIsFavorite);
        app.Main.PickCharacterCommand.Execute("ocid-1");
        Assert.False(app.Main.SwitcherIsFavorite);
        Assert.Equal("ocid-3", Opened(await Start()));

        // 보던 캐릭터에 별을 켜면 그것이 마지막에 본 즐겨찾기다. 끄면 남은 것을 연다.
        app.Main.ToggleFavoriteCommand.Execute("ocid-1");
        Assert.Equal("ocid-1", Opened(await Start()));
        app.Main.ToggleFavoriteCommand.Execute("ocid-1");
        Assert.Equal("ocid-2", Opened(await Start()));

        // 숨기면 즐겨찾기에서도 빠지고, 다시 보여도 돌아오지 않는다.
        app.Main.Selected = app.Main.Worlds[0];
        await app.Main.ToggleListedCommand.ExecuteAsync(app.Row("시험둘"));
        app.Main.ToggleHiddenCommand.Execute(null);
        await app.Main.ToggleListedCommand.ExecuteAsync(app.Row("시험둘"));
        Assert.Equal(["시험셋"], app.Main.Items.Where(item => item.IsFavorite).Select(item => item.Character.Name));

        async Task<TestApp> Start()
        {
            var next = new TestApp(store, new MemoryKeyStore("dummy"), Server.Fixtures(), settings);
            await next.Main.OpenAsync();
            await Until(() => next.Main.Detail is CharacterModel { IsRefreshing: false });
            return next;
        }

        static string Opened(TestApp app) => Assert.IsType<CharacterModel>(app.Main.Detail).Ocid;
    }

    [Fact]
    public async Task 레벨이_바뀌어_숨거나_나타나도_보던_화면은_닫지_않는다()
    {
        var store = Open();
        await Save("low", 249);
        await Save("high", 249);
        var app = new TestApp(store, new MemoryKeyStore(), Server.Fixtures());
        await app.Library.LoadAsync();
        app.Main.PickCharacterCommand.Execute("low");
        var shown = app.Main.Detail;

        await Save("high", 250);
        await app.Library.ReloadQuietlyAsync();
        Assert.Equal(["high"], app.Names);
        AssertKept(isHidden: true);
        await Save("low", 250);
        await app.Library.ReloadQuietlyAsync();
        Assert.Equal(["high", "low"], app.Names);
        AssertKept(isHidden: false);

        Task Save(string ocid, int level) => store.SaveCharacterAsync(new SavedCharacter(ocid, ocid, "스카니아", "비숍", level, CharacterOrigin.Account));

        void AssertKept(bool isHidden)
        {
            Assert.Same(shown, app.Main.Detail);
            Assert.Equal(isHidden, Assert.IsType<CharacterItem>(app.Main.Selected).Character.IsHidden);
            Assert.Equal("low", app.Main.SwitcherName);
        }
    }

    [Fact]
    public async Task 목록이_새로_오면_열려_있는_강화_통계도_다시_읽는다()
    {
        var (app, server) = await Ready();
        var enhancement = Tool<EnhancementModel>(app, Destination.Enhancement);
        await Until(() => enhancement.Plan is not null);
        var (plan, calls) = (enhancement.Plan, server.Requests.Count);
        await app.Main.SyncCommand.ExecuteAsync(null);
        await Until(() => !ReferenceEquals(plan, enhancement.Plan));
        Assert.Equal(["list"], server.Requests.Skip(calls).Select(request => request.Address.Resource()));
    }

    [Fact]
    public async Task 다른_키에서_숨긴_캐릭터는_키를_되돌려도_다시_보일_수_있다()
    {
        const string hers = """{"account_list":[{"account_id":"other","character_list":[{"ocid":"ocid-9","character_name":"시험캐릭터","world_name":"스카니아","character_class":"아란","character_level":280}]}]}""";
        var isHers = false;
        var app = new TestApp(Open(), new MemoryKeyStore("dummy"), new StubTransport(address => isHers && address.Resource() == "list" ? (200, hers) : Server.Answer(address)));
        await app.Main.OpenAsync();
        await Until(() => app.Names.Any());
        app.Main.NewName = "시험캐릭터";
        await app.Main.AddCommand.ExecuteAsync(null);
        isHers = true;
        await app.Library.SyncAccountAsync();
        Assert.Equal("숨기기", app.Row("시험캐릭터").MenuText);
        await app.Main.ToggleListedCommand.ExecuteAsync(app.Row("시험캐릭터"));
        isHers = false;
        await app.Library.SyncAccountAsync();
        app.Main.ToggleHiddenCommand.Execute(null);
        Assert.Equal((CharacterOrigin.Manual, "다시 보이기"), (app.Row("시험캐릭터").Character.Origin, app.Row("시험캐릭터").MenuText));
        await app.Main.ToggleListedCommand.ExecuteAsync(app.Row("시험캐릭터"));
        Assert.Equal((false, "목록에서 빼기"), (app.Row("시험캐릭터").Character.IsHidden, app.Row("시험캐릭터").MenuText));
    }

    [Fact]
    public async Task 저장된_것을_읽는_사이_다른_캐릭터를_고르면_그_캐릭터만_보인다()
    {
        var store = Open();
        foreach (var (ocid, level) in new[] { ("ocid-1", 271), ("ocid-2", 272) })
        {
            await store.SaveLatestAsync(Stub.Utf8($$"""{"character_name":"시험","world_name":"스카니아","character_class":"아란","character_level":{{level}}}"""), CharacterResource.Basic, ocid, DateTimeOffset.UtcNow);
            await store.SaveLatestAsync(Stub.Fixture("stat"), CharacterResource.Stat, ocid, DateTimeOffset.UtcNow);
            await store.SaveLatestAsync(Stub.Utf8("""{"item_equipment":[]}"""), CharacterResource.ItemEquipment, ocid, DateTimeOffset.UtcNow);
        }
        var app = new TestApp(store, new MemoryKeyStore("dummy"), Server.Fixtures());
        await app.Main.OpenAsync();
        await Until(() => app.Names.Any());
        app.Main.Selected = app.Row("시험하나");
        app.Main.Selected = app.Row("시험둘");
        await Until(() => app.Main.Detail is CharacterModel { Basic: not null });
        await Task.Delay(100, Cancellation);
        Assert.Equal(272, Assert.IsType<CharacterModel>(app.Main.Detail).Basic!.Value.Level);
        app.Main.Selected = app.Row("시험하나");
        await Until(() => app.Main.Detail is CharacterModel { Basic: not null });
        Assert.Equal(271, Assert.IsType<CharacterModel>(app.Main.Detail).Basic!.Value.Level);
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

    [Fact]
    public async Task 옥션은_보던_캐릭터를_이어_가고_캐릭터_옆에_나란히_연다()
    {
        var (app, _) = await Ready();
        app.Main.Selected = app.Row("시험둘");
        app.Main.Selected = app.PageRow(Destination.Auction);
        Assert.Equal("시험둘", app.Main.SwitcherName);
        Assert.Equal("시험둘 · 스카니아 · Lv.250", app.Main.Auction?.Character?.Text);

        app.Main.ToggleAuctionSplitCommand.Execute(null);
        Assert.Equal((false, true), (app.Main.IsAuctionOpen, app.Main.IsSplitActive));
        Assert.Equal(app.Row("시험둘"), app.Main.Selected);
        app.Main.Selected = app.Row("시험셋");
        Assert.Equal("시험셋 · 스카니아 · Lv.250", app.Main.Auction?.Character?.Text);
    }

    /// <summary>고르기에서는 숨긴 캐릭터를 빼고, 그 밖의 화면에서는 열었던 캐릭터를 이어 간다.</summary>
    [Fact]
    public async Task 숨은_캐릭터를_열었으면_옥션과_설정에서도_이어_간다()
    {
        var store = Open();
        foreach (var (ocid, level) in new[] { ("high", 280), ("low", 210) }) await store.SaveCharacterAsync(new SavedCharacter(ocid, ocid, "스카니아", "비숍", level, CharacterOrigin.Account));
        var app = new TestApp(store, new MemoryKeyStore(), Server.Fixtures());
        await app.Library.LoadAsync();
        app.Main.PickCharacterCommand.Execute("low");
        app.Main.Selected = app.PageRow(Destination.Settings);
        Assert.Equal("low", app.Main.SwitcherName);
        app.Main.Selected = app.PageRow(Destination.Auction);
        Assert.Equal(("low", "low · 스카니아 · Lv.210"), (app.Main.SwitcherName, app.Main.Auction?.Character?.Text));
        app.Main.ToggleAuctionSplitCommand.Execute(null);
        Assert.Equal("low", Assert.IsType<CharacterModel>(app.Main.Detail).Ocid);

        app.Main.ShowPickerCommand.Execute(null);
        Assert.Equal("high", app.Main.SwitcherName);
    }

    [Fact]
    public async Task 값이_그대로면_탭_화면을_다시_만들지_않아_고른_것이_남는다()
    {
        var store = Open();
        var app = new TestApp(store, new MemoryKeyStore("dummy"), Server.Fixtures());
        await app.Main.OpenAsync();
        var model = Assert.IsType<CharacterModel>(app.Main.Detail);
        await Until(() => model.Overview is OverviewModel && !model.IsRefreshing);
        await model.SelectPageCommand.ExecuteAsync(CharacterPage.Equipment);
        var page = Assert.IsType<EquipmentModel>(model.PageContent);

        // 15분 안이라 다시 받지 않는다. 뒤에서 다시 읽거나 다른 탭에 다녀와도 같은 화면이다.
        await model.RefreshCommand.ExecuteAsync(null);
        await model.ReloadAsync();
        await model.SelectPageCommand.ExecuteAsync(CharacterPage.Overview);
        await model.SelectPageCommand.ExecuteAsync(CharacterPage.Equipment);
        Assert.Same(page, model.PageContent);

        // 새로 받은 값이 오면 같은 화면이 그 값을 보인다.
        await store.SaveLatestAsync(Stub.Utf8("""{"preset_no":3,"item_equipment":[]}"""), Core.Models.CharacterResource.ItemEquipment, model.Ocid, DateTimeOffset.UtcNow.AddMinutes(1));
        await model.ReloadAsync();
        Assert.Same(page, model.PageContent);
        Assert.Equal((3, 0), (page.Preset, page.Slots.Count(slot => slot.HasItem)));
    }

    [Fact]
    public async Task 일정에서_고른_필터는_캐릭터를_옮기거나_다시_켜도_남는다()
    {
        const string bosses = """{"boss_contents":[{"content_name":"진 힐라","content_difficulty":"hard","is_registered":true}]}""";
        var server = new StubTransport(address => address.Resource() == "character-state" ? (200, bosses) : Server.Answer(address));
        var path = File + ".json";
        var app = new TestApp(Open(), new MemoryKeyStore("dummy"), server, AppSettings.Load(path));
        await app.Main.OpenAsync();
        var first = await Schedule(app, "시험하나");
        first.RegisteredOnly = true;
        first.SelectBossFilterCommand.Execute(BossFilter.WorthTrying);
        Assert.Equal((true, BossFilter.WorthTrying), Picked(await Schedule(app, "시험둘")));

        app = new TestApp(Open(), new MemoryKeyStore("dummy"), server, AppSettings.Load(path));
        await app.Main.OpenAsync();
        Assert.Equal((true, BossFilter.WorthTrying), Picked(await Schedule(app, "시험하나")));

        static (bool, BossFilter) Picked(SchedulerModel schedule) => (schedule.RegisteredOnly, schedule.BossFilter);

        static async Task<SchedulerModel> Schedule(TestApp app, string name)
        {
            app.Main.Selected = app.Row(name);
            var model = Assert.IsType<CharacterModel>(app.Main.Detail);
            await Until(() => model.Overview is OverviewModel && !model.IsRefreshing);
            await model.SelectPageCommand.ExecuteAsync(CharacterPage.Scheduler);
            return Assert.IsType<SchedulerModel>(model.PageContent);
        }
    }

    [Fact]
    public async Task 일정을_보다_다른_캐릭터를_열면_일정으로_연다()
    {
        var (app, server) = await Ready();
        await Open("ocid-1");
        await Shown().SelectPageCommand.ExecuteAsync(CharacterPage.Scheduler);
        // 고르기와 다른 화면을 거쳐도 이어진다.
        app.Main.ShowPickerCommand.Execute(null);
        app.Main.Selected = app.PageRow(Destination.Settings);
        var calls = server.Requests.Count;
        await Open("ocid-2");
        Assert.Equal(CharacterPage.Scheduler, Shown().ActivePage);
        // 개요를 거쳐 일정을 누를 때와 같은 것만 부른다.
        Assert.Equal(["basic", "character-state", "item-equipment", "stat"], server.Requests.Skip(calls).Where(request => request.Address.Query("ocid") == "ocid-2").Select(request => request.Address.Resource()).Order());

        // 다른 탭에서는 개요로 연다.
        await Shown().SelectPageCommand.ExecuteAsync(CharacterPage.Equipment);
        app.Main.ShowPickerCommand.Execute(null);
        await Open("ocid-3");
        Assert.Equal(CharacterPage.Overview, Shown().ActivePage);

        // 닉네임으로 추가한 캐릭터의 일정에는 보스컷이 나온다.
        await Shown().SelectPageCommand.ExecuteAsync(CharacterPage.Scheduler);
        app.Main.NewName = "시험캐릭터";
        await app.Main.AddCommand.ExecuteAsync(null);
        Assert.Equal((true, CharacterPage.Scheduler), (Shown().IsManual, Shown().ActivePage));

        CharacterModel Shown() => Assert.IsType<CharacterModel>(app.Main.Detail);

        async Task Open(string ocid)
        {
            app.Main.PickCharacterCommand.Execute(ocid);
            await Until(() => Shown() is { IsRefreshing: false, Overview: OverviewModel, PageContent: not Guide } || Shown() is { IsRefreshing: false, Overview: OverviewModel, ActivePage: CharacterPage.Scheduler });
        }
    }

    [Fact]
    public async Task 기본_정보를_새로_받으면_목록의_레벨과_직업도_따라간다()
    {
        var store = Open();
        await store.SaveCharacterAsync(new Core.Storage.SavedCharacter("ocid-2", "옛이름", "스카니아", "은월", 199, Core.Storage.CharacterOrigin.Account));
        var app = new TestApp(store, new MemoryKeyStore("dummy"), Server.Fixtures());
        await app.Main.OpenAsync();
        // 목록을 먼저 바꾸고 고른 줄을 뒤에 바꾸므로 둘 다 기다린다.
        await Until(() => app.Names.SequenceEqual(["시험둘"]) && app.Main.Selected is CharacterItem { Character.Name: "시험둘" });
        var row = Assert.IsType<CharacterItem>(app.Main.Selected);
        Assert.Equal(("시험둘", 250), (row.Character.Name, row.Character.Level));
        Assert.IsType<CharacterModel>(app.Main.Detail);
        Assert.Equal("스카니아 · Lv.250", app.Main.SwitcherSubtitle);
    }

    [Fact]
    public async Task 나란히_열어_둔_옥션과_창_자리를_다음에_켤_때_되살린다()
    {
        var (store, settings) = (Open(), new AppSettings());
        var app = new TestApp(store, new MemoryKeyStore("dummy"), Server.Fixtures(), settings);
        await app.Main.OpenAsync();
        Assert.False(app.Main.IsSplitActive);
        app.Main.ToggleAuctionSplitCommand.Execute(null);
        app.Main.Placement = new WindowPlacement(100, 80, 1300, 900, IsMaximized: true);
        Assert.True(settings.IsAuctionSplit);

        var next = new TestApp(store, new MemoryKeyStore("dummy"), Server.Fixtures(), settings);
        Assert.True(next.Main.IsSplitActive);
        Assert.NotNull(next.Main.Auction);
        Assert.Equal(new WindowPlacement(100, 80, 1300, 900, true), next.Main.Placement);
        next.Main.ToggleAuctionSplitCommand.Execute(null);
        Assert.False(settings.IsAuctionSplit);
    }

    [AvaloniaFact]
    public async Task 키가_없어도_매물의_급을_세고_넥슨을_부르지_않는다()
    {
        var server = Server.Fixtures();
        var app = new TestApp(Open(), new MemoryKeyStore(), server);
        await app.Main.OpenAsync();
        var listing = Tool<ListingModel>(app, Destination.Listing);
        listing.Fields[0].Text = "60";
        Assert.NotNull(listing.Grade);

        app.Main.Selected = app.PageRow(Destination.Settings);
        Assert.Equal("60", Tool<ListingModel>(app, Destination.Listing).Fields[0].Text);
        Assert.Empty(server.Requests);
    }

    [AvaloniaFact]
    public async Task 도구는_숨겨_둔_캐릭터라도_보던_캐릭터를_따라간다()
    {
        var (app, _) = await Ready();
        await app.Main.ToggleListedCommand.ExecuteAsync(app.Row("시험둘"));
        app.Main.ToggleHiddenCommand.Execute(null);
        await OpenCharacter(app, "시험둘");
        // 은월은 STR, 먼저 열렸던 비숍은 INT 다.
        Assert.Equal(ItemOption.Str, MainStat(Tool<ListingModel>(app, Destination.Listing)));
        var dummy = await OpenDummy(app);
        Assert.Equal("ocid-2", dummy.SelectedChoice?.Ocid);
        Assert.Equal(["ocid-1", "ocid-3", "ocid-2"], dummy.Choices.Select(choice => choice.Ocid));
    }

    [AvaloniaFact]
    public async Task 도구를_연_뒤에_목록이_와도_따라가고_고른_것은_남는다()
    {
        var app = new TestApp(Open(), new MemoryKeyStore("dummy"), Server.Fixtures());
        var listing = Tool<ListingModel>(app, Destination.Listing);
        var before = MainStat(listing);
        await app.Main.OpenAsync();
        Assert.Equal((ItemOption.Str, ItemOption.Int), (before, MainStat(listing)));

        listing.SelectMainCommand.Execute(ItemOption.Dex);
        var dummy = await OpenDummy(app);
        dummy.SelectedChoice = dummy.Choices.Single(choice => choice.Ocid == "ocid-3");
        await Until(() => dummy.SaveCommand.CanExecute(null));
        await app.Main.SyncCommand.ExecuteAsync(null);
        await Until(() => dummy.SaveCommand.CanExecute(null));
        Assert.Equal("ocid-3", dummy.SelectedChoice?.Ocid);
        Assert.Equal(ItemOption.Dex, MainStat(Tool<ListingModel>(app, Destination.Listing)));
    }

    [AvaloniaFact]
    public async Task 허수딜을_저장하고_개요를_열면_내_허수딜이고_지우면_예상으로_돌아간다()
    {
        var (app, _) = await Ready();
        var model = await OpenCharacter(app, "시험하나");
        Assert.StartsWith("실전 예상 DPS", Dps(model));
        // 일정을 보다 떠났어도 개요 보기는 개요다.
        await model.SelectPageCommand.ExecuteAsync(CharacterPage.Scheduler);
        var dummy = await OpenDummy(app);
        (dummy.Damage, dummy.Time) = ("12조", "2분");
        await dummy.SaveCommand.ExecuteAsync(null);
        dummy.ShowOverviewCommand.Execute(null);
        model = Assert.IsType<CharacterModel>(app.Main.Detail);
        await Until(() => Dps(model)?.StartsWith("내 허수딜", StringComparison.Ordinal) == true);
        Assert.Equal(("ocid-1", CharacterPage.Overview), (model.Ocid, model.ActivePage));

        dummy = await OpenDummy(app);
        await dummy.RemoveCommand.ExecuteAsync(null);
        model = await OpenCharacter(app, "시험하나");
        await Until(() => Dps(model)?.StartsWith("실전 예상 DPS", StringComparison.Ordinal) == true);
    }

    [AvaloniaFact]
    public async Task 허수딜을_저장하는_사이에_연_캐릭터도_저장이_끝나면_다시_읽는다()
    {
        using var gate = new ManualResetEventSlim();
        var store = Open();
        var app = new TestApp(store, new MemoryKeyStore("dummy"), new StubTransport(address =>
        {
            if (address.Resource() == "item-equipment" && address.Query("ocid") == "ocid-2") gate.Wait(Cancellation);
            return Server.Answer(address);
        }));
        await app.Main.OpenAsync();
        // 받은 지 15분이 지난 것이라 저장하며 다시 받는다. 화면은 받는 동안 이것으로 열린다.
        var yesterday = DateTimeOffset.UtcNow.AddDays(-1);
        await store.SaveLatestAsync(Stub.Fixture("basic"), CharacterResource.Basic, "ocid-2", yesterday);
        await store.SaveLatestAsync(Stub.Fixture("stat"), CharacterResource.Stat, "ocid-2", yesterday);
        await store.SaveLatestAsync(Stub.Fixture("item-equipment"), CharacterResource.ItemEquipment, "ocid-2", yesterday);
        var dummy = await OpenDummy(app);
        dummy.SelectedChoice = dummy.Choices.Single(choice => choice.Ocid == "ocid-2");
        await Until(() => dummy.SaveCommand.CanExecute(null));
        (dummy.Damage, dummy.Time) = ("12조", "2분");
        var saving = dummy.SaveCommand.ExecuteAsync(null);
        app.Main.PickCharacterCommand.Execute("ocid-2");
        var model = Assert.IsType<CharacterModel>(app.Main.Detail);
        await Until(() => Dps(model) is not null);
        Assert.StartsWith("실전 예상 DPS", Dps(model));
        Assert.False(saving.IsCompleted);

        gate.Set();
        await saving;
        await Until(() => Dps(model)?.StartsWith("내 허수딜", StringComparison.Ordinal) == true);
    }

    [AvaloniaFact]
    public async Task 켠_물약은_일정과_허수딜과_개요가_함께_쓴다()
    {
        const string boss = """{"boss_contents":[{"content_name":"스우","difficulty":"hard","cycle":"bossWeekly","registration_flag":"true"}]}""";
        var app = new TestApp(Open(), new MemoryKeyStore("dummy"), new StubTransport(address => address.Resource() == "character-state" ? (200, boss) : Server.Answer(address)));
        await app.Main.OpenAsync();
        var dummy = await OpenDummy(app);
        (dummy.Damage, dummy.Time) = ("12조", "2분");
        await dummy.SaveCommand.ExecuteAsync(null);
        var before = Help(await OpenCharacter(app, "시험하나"));

        dummy = await OpenDummy(app);
        dummy.Picker.PickNoneCommand.Execute(null);
        var model = await OpenCharacter(app, "시험하나");
        Assert.NotEqual(before, Help(model));
        await model.SelectPageCommand.ExecuteAsync(CharacterPage.Scheduler);
        await Until(() => InSchedule(model) is not null);
        Assert.DoesNotContain(InSchedule(model)!.Potions, potion => potion.IsOn);

        InSchedule(model)!.PickCheapCommand.Execute(null);
        await model.SelectPageCommand.ExecuteAsync(CharacterPage.Overview);
        Assert.Equal(before, Help(model));
        dummy = await OpenDummy(app);
        await Until(() => dummy.Picker.Potions.Count(potion => potion.IsOn) == Potion.Cheap.Count);

        static string? Help(CharacterModel model) => (model.Overview as OverviewModel)?.Banner.Dps?.Help;
        static PotionPickerModel? InSchedule(CharacterModel model) =>
            (model.PageContent as SchedulerModel)?.Sections.Select(section => section.Picker).FirstOrDefault(picker => picker is not null);
    }

    [Theory]
    [InlineData(100, 80, true), InlineData(1800, 1000, true)]
    // 뗀 모니터에 있던 창, 제목 표시줄이 화면 위나 아래로 벗어난 창은 가운데에 다시 띄운다.
    [InlineData(2500, 80, false), InlineData(-1250, 80, false), InlineData(100, -200, false), InlineData(100, 1060, false)]
    public void 저장한_창_자리가_화면_안에_걸쳐_있는지_본다(int x, int y, bool expected)
    {
        var placement = new WindowPlacement(x, y, 1200, 800, false);
        Assert.Equal(expected, placement.IsReachable([(0, 0, 1920, 1080)]));
    }

    [Fact]
    public async Task 도구는_정해_둔_차례로_놓고_월드는_캐릭터를_고를_때만_보인다()
    {
        var (app, _) = await Ready();
        Assert.Equal(["소식", "주간 보스", "강화 통계", "캐릭터 비교", "허수딜 기록", "매물 추옵 계산", "웹 옥션", "설정"], app.Main.Pages.Select(page => page.Title));
        Assert.False(app.Main.ShowsWorlds);
        var names = new List<string?>();
        app.Main.PropertyChanged += (_, change) => names.Add(change.PropertyName);
        app.Main.ShowPickerCommand.Execute(null);
        Assert.True(app.Main.ShowsWorlds);
        Assert.Contains(nameof(app.Main.ShowsWorlds), names);
        foreach (var page in app.Main.Pages)
        {
            app.Main.Selected = page;
            Assert.False(app.Main.ShowsWorlds);
        }
        app.Main.ShowPickerCommand.Execute(null);
        app.Main.PickCharacterCommand.Execute("ocid-1");
        Assert.False(app.Main.ShowsWorlds);
    }

    /// <summary>두 캐릭터를 번갈아 보며 견줄 수 있게, 상대를 보다 돌아오면 자리만 바꾼다.</summary>
    [Fact]
    public async Task 비교는_보던_캐릭터를_왼쪽에_두고_상대를_보다_와도_둘을_이어_견준다()
    {
        var (app, server) = await Ready();
        await Show(app, "ocid-1");
        var compare = Tool<CompareModel>(app, Destination.Compare);
        Assert.Equal(("ocid-1", null), (compare.LeftChoice?.Ocid, compare.RightChoice?.Ocid));
        compare.RightChoice = compare.Choices.Single(choice => choice.Ocid == "ocid-2");
        await Until(() => compare.HasMissing);
        Assert.Equal("비교하기 · 호출 5건", compare.FetchText);

        // 개요를 보며 셋을 받아 HEXA 둘만 남는다.
        await Show(app, "ocid-2");
        var calls = server.Requests.Count;
        Tool<CompareModel>(app, Destination.Compare);
        Assert.Equal(("ocid-2", "ocid-1"), (compare.LeftChoice?.Ocid, compare.RightChoice?.Ocid));
        await Until(() => compare.MissingCount == 2);
        Assert.Equal(calls, server.Requests.Count);

        // 도구만 오갔으면 고른 것을 둔다.
        compare.LeftChoice = compare.Choices.Single(choice => choice.Ocid == "ocid-3");
        app.Main.Selected = app.PageRow(Destination.Settings);
        Tool<CompareModel>(app, Destination.Compare);
        Assert.Equal(("ocid-3", "ocid-1"), (compare.LeftChoice?.Ocid, compare.RightChoice?.Ocid));
    }

    /// <summary>시험친구 는 계정에 없는 캐릭터다.</summary>
    private static StubTransport WithFriend(Func<Uri, (int, string)?>? reply = null) => new(address => reply?.Invoke(address) ?? (address.Resource(), address.Query("ocid")) switch
    {
        ("id", _) => address.Query("character_name") == "시험친구" ? (200, """{"ocid":"friend"}""") : (400, Stub.Error("OPENAPI00004")),
        ("basic", "friend") => (200, Stub.FixtureText("basic").Replace("시험캐릭터", "시험친구")),
        _ => Server.Answer(address),
    });

    [Fact]
    public async Task 비교에서_닉네임으로_찾으면_화면을_열지_않고_오른쪽에_둔다()
    {
        var (app, server) = await Ready(WithFriend());
        await Show(app, "ocid-1");
        var compare = Tool<CompareModel>(app, Destination.Compare);
        Assert.False(compare.FindCommand.CanExecute(null));
        var calls = server.Requests.Count;
        compare.NewName = " 시험친구 ";
        await compare.FindCommand.ExecuteAsync(null);
        Assert.Equal(CharacterComparison.FindText, $"찾기 · 호출 {server.Requests.Count - calls}건");
        Assert.Same(compare, app.Main.Detail);
        Assert.Equal(("ocid-1", "friend", null, null), (compare.LeftChoice?.Ocid, compare.RightChoice?.Ocid, compare.NewName, compare.FindError));
        // 찾으며 받은 기본 정보는 다시 세지 않는다.
        Assert.Equal("비교하기 · 호출 4건", compare.FetchText);

        // 이미 목록에 있으면 숨긴 것도 부르지 않고 고른다.
        await app.Library.SetHiddenAsync(true, app.Library.Characters.Single(character => character.Ocid == "ocid-3"));
        calls = server.Requests.Count;
        compare.NewName = "시험셋";
        await compare.FindCommand.ExecuteAsync(null);
        Assert.Equal((calls, "ocid-1", "ocid-3"), (server.Requests.Count, compare.LeftChoice?.Ocid, compare.RightChoice?.Ocid));
        Assert.DoesNotContain(app.Library.Characters, character => character.IsHidden);
        compare.NewName = "시험하나";
        await compare.FindCommand.ExecuteAsync(null);
        Assert.Equal((calls, CharacterComparison.Same), (server.Requests.Count, compare.PickText));
    }

    [Fact]
    public async Task 비교에서_찾지_못하면_칸_아래에만_까닭을_적고_고른_둘은_그대로다()
    {
        var (app, _) = await Ready(WithFriend());
        await Show(app, "ocid-1");
        var compare = Tool<CompareModel>(app, Destination.Compare);
        compare.RightChoice = compare.Choices.Single(choice => choice.Ocid == "ocid-2");
        compare.NewName = "없는이름";
        await compare.FindCommand.ExecuteAsync(null);
        Assert.Equal(("캐릭터를 찾지 못했습니다.", "없는이름", false), (compare.FindError, compare.NewName, app.Main.ShowsListError));
        Assert.Equal(("ocid-1", "ocid-2"), (compare.LeftChoice?.Ocid, compare.RightChoice?.Ocid));
        compare.NewName = "시험친구";
        await compare.FindCommand.ExecuteAsync(null);
        Assert.Null(compare.FindError);
    }

    [Fact]
    public async Task 비교에서_찾는_사이_다른_화면으로_가면_그대로_두고_돌아오면_오른쪽에_있다()
    {
        TestApp app = null!;
        var isLeaving = false;
        (app, _) = await Ready(WithFriend(address =>
        {
            if (isLeaving && address.Resource() == "id") app.Main.Selected = app.PageRow(Destination.Settings);
            return null;
        }));
        await Show(app, "ocid-1");
        var compare = Tool<CompareModel>(app, Destination.Compare);
        isLeaving = true;
        compare.NewName = "시험친구";
        await compare.FindCommand.ExecuteAsync(null);
        Assert.IsType<SettingsModel>(app.Main.Detail);
        Tool<CompareModel>(app, Destination.Compare);
        Assert.Equal(("ocid-1", "friend"), (compare.LeftChoice?.Ocid, compare.RightChoice?.Ocid));
    }

    [Fact]
    public async Task 비교에서_나가_추가하고_돌아오면_새_캐릭터가_오른쪽이고_왼쪽이_남는다()
    {
        var (app, _) = await Ready(WithFriend());
        await Show(app, "ocid-1");
        var compare = Tool<CompareModel>(app, Destination.Compare);
        compare.RightChoice = compare.Choices.Single(choice => choice.Ocid == "ocid-2");
        app.Main.NewName = "시험친구";
        await app.Main.AddCommand.ExecuteAsync(null);
        Assert.Equal("friend", app.Main.ActiveCharacter?.Ocid);
        // 다시 오가도 그대로다.
        for (var i = 0; i < 2; i++)
        {
            Tool<CompareModel>(app, Destination.Compare);
            Assert.Equal(("ocid-1", "friend"), (compare.LeftChoice?.Ocid, compare.RightChoice?.Ocid));
            app.Main.Selected = app.PageRow(Destination.Settings);
        }
        // 그다음부터는 목록에 있던 캐릭터와 같다.
        await Show(app, "ocid-3");
        Tool<CompareModel>(app, Destination.Compare);
        Assert.Equal(("ocid-3", "friend"), (compare.LeftChoice?.Ocid, compare.RightChoice?.Ocid));
    }

    [Fact]
    public async Task 비교에서_나가_둘을_추가해도_보던_것이_오른쪽이고_왼쪽이_남는다()
    {
        var (app, _) = await Ready(WithFriend(address => (address.Resource(), address.Query("ocid"), address.Query("character_name")) switch
        {
            ("id", _, "시험동료") => (200, """{"ocid":"mate"}"""),
            ("basic", "mate", _) => (200, Stub.FixtureText("basic").Replace("시험캐릭터", "시험동료")),
            _ => null,
        }));
        await Show(app, "ocid-1");
        var compare = Tool<CompareModel>(app, Destination.Compare);
        foreach (var name in new[] { "시험동료", "시험친구" })
        {
            app.Main.NewName = name;
            await app.Main.AddCommand.ExecuteAsync(null);
        }
        Assert.Equal("friend", app.Main.ActiveCharacter?.Ocid);
        Tool<CompareModel>(app, Destination.Compare);
        Assert.Equal(("ocid-1", "friend"), (compare.LeftChoice?.Ocid, compare.RightChoice?.Ocid));
        await Show(app, "mate");
        Tool<CompareModel>(app, Destination.Compare);
        Assert.Equal(("ocid-1", "mate"), (compare.LeftChoice?.Ocid, compare.RightChoice?.Ocid));
    }

    private static T Tool<T>(TestApp app, Destination destination) where T : class
    {
        app.Main.Selected = app.PageRow(destination);
        return Assert.IsType<T>(app.Main.Detail);
    }

    private static async Task<DummyModel> OpenDummy(TestApp app)
    {
        var dummy = Tool<DummyModel>(app, Destination.DummyDamage);
        await Until(() => dummy.SaveCommand.CanExecute(null));
        return dummy;
    }

    private static async Task<CharacterModel> OpenCharacter(TestApp app, string name)
    {
        app.Main.Selected = app.Row(name);
        var model = Assert.IsType<CharacterModel>(app.Main.Detail);
        await Until(() => model.Overview is OverviewModel && !model.IsRefreshing);
        await model.SelectPageCommand.ExecuteAsync(CharacterPage.Overview);
        return model;
    }

    private static ItemOption MainStat(ListingModel listing) => listing.MainStats.Single(tab => tab.IsSelected).Stat;

    private static string? Dps(CharacterModel model) => (model.Overview as OverviewModel)?.Banner.Dps?.Text;

    private async Task<(TestApp App, StubTransport Server)> Ready(StubTransport? server = null)
    {
        server ??= Server.Fixtures();
        var app = new TestApp(Open(), new MemoryKeyStore("dummy"), server);
        await app.Main.OpenAsync();
        return (app, server);
    }

    [Fact]
    public async Task 목록을_받지_못한_까닭은_안내에만_적는다()
    {
        var app = new TestApp(Open(), new MemoryKeyStore("dummy"), new StubTransport(400, Stub.Error("OPENAPI00010")));
        await app.Main.OpenAsync();
        await Until(() => !app.Library.IsLoading && app.Main.Detail is Guide { Action: not null });
        Assert.Equal(("넥슨 점검 중입니다.", false), (Assert.IsType<Guide>(app.Main.Detail).Text, app.Main.ShowsListError));
        app.Main.Selected = app.PageRow(Destination.WeeklyBoss);
        Assert.Equal("넥슨 점검 중입니다.", Assert.IsType<WeeklyBossModel>(app.Main.Detail).EmptyGuide?.Text);
    }

    /// <summary>다시 만들면 보던 탭과 고른 것, 굴린 자리를 잃는다.</summary>
    [Fact]
    public async Task 떠났던_캐릭터로_돌아오면_보던_탭과_고른_것이_남아_있다()
    {
        var server = new StubTransport(Server.AnswerAll);
        var app = new TestApp(Open(), new MemoryKeyStore("dummy"), server);
        await app.Main.OpenAsync();
        var first = await Show(app, "ocid-1");
        await first.SelectPageCommand.ExecuteAsync(CharacterPage.Skills);
        var skills = Assert.IsType<SkillsModel>(first.PageContent);
        skills.Query = "시험";
        await Show(app, "ocid-2");
        var calls = server.Requests.Count;

        Assert.Same(first, await Show(app, "ocid-1"));
        await Until(() => first.PageContent is SkillsModel);
        Assert.Equal((CharacterPage.Skills, "시험"), (first.ActivePage, Assert.IsType<SkillsModel>(first.PageContent).Query));
        // 받은 지 얼마 안 된 것은 다시 부르지 않는다.
        Assert.Equal(calls, server.Requests.Count);

        // 일정을 보다 옮기면 보던 탭보다 일정이 먼저다.
        await (await Show(app, "ocid-2")).SelectPageCommand.ExecuteAsync(CharacterPage.Scheduler);
        Assert.Equal(CharacterPage.Scheduler, (await Show(app, "ocid-1")).ActivePage);
    }

    [Fact]
    public async Task 떠나며_끊긴_받기는_돌아온_화면을_건드리지_않는다()
    {
        using var gate = new ManualResetEventSlim();
        var isHeld = false;
        var server = new StubTransport(address =>
        {
            if (isHeld && address.Resource() == "symbol-equipment") gate.Wait(Cancellation);
            return Server.AnswerAll(address);
        });
        var app = new TestApp(Open(), new MemoryKeyStore("dummy"), server);
        await app.Main.OpenAsync();
        var first = await Show(app, "ocid-1");
        isHeld = true;
        _ = first.SelectPageCommand.ExecuteAsync(CharacterPage.Symbols);
        await Until(() => server.Requests.Any(request => request.Address.Resource() == "symbol-equipment"));
        await Show(app, "ocid-2");
        app.Main.PickCharacterCommand.Execute("ocid-1");
        Assert.Same(first, app.Main.Detail);
        isHeld = false;
        gate.Set();
        await Until(() => first is { IsRefreshing: false, ActivePage: CharacterPage.Symbols, PageContent: not (null or Guide) });
        Assert.Null(first.Notice);
    }

    [Fact]
    public async Task 키가_바뀌거나_레벨이_달라진_캐릭터는_새로_연다()
    {
        var store = Open();
        var app = new TestApp(store, new MemoryKeyStore("dummy"), Server.Fixtures());
        await app.Main.OpenAsync();
        var first = await Show(app, "ocid-1");
        var second = await Show(app, "ocid-2");
        await store.SaveCharacterAsync(new SavedCharacter("ocid-1", "시험하나", "크로아", "비숍", 252, CharacterOrigin.Account));
        await app.Library.ReloadQuietlyAsync();
        Assert.NotSame(first, await Show(app, "ocid-1"));

        await app.Access.SaveAsync(ApiKey.Parse("other")!);
        await Until(() => !app.Library.IsLoading);
        Assert.NotSame(second, await Show(app, "ocid-2"));
    }

    [Fact]
    public async Task 보던_캐릭터까지_다섯만_남긴다()
    {
        var store = Open();
        for (var i = 1; i <= 6; i++) await store.SaveCharacterAsync(new SavedCharacter($"kept-{i}", "", "", "", 0, CharacterOrigin.Manual));
        var app = new TestApp(store, new MemoryKeyStore("dummy"), new StubTransport(400, Stub.Error("OPENAPI00010")));
        await app.Main.OpenAsync();
        var opened = new List<CharacterModel>();
        for (var i = 1; i <= 6; i++) opened.Add(Pick(i));
        Assert.Same(opened[1], Pick(2));
        Assert.NotSame(opened[0], Pick(1));

        CharacterModel Pick(int index)
        {
            app.Main.PickCharacterCommand.Execute($"kept-{index}");
            return Assert.IsType<CharacterModel>(app.Main.Detail);
        }
    }

    private static async Task<CharacterModel> Show(TestApp app, string ocid)
    {
        app.Main.PickCharacterCommand.Execute(ocid);
        var model = Assert.IsType<CharacterModel>(app.Main.Detail);
        await Until(() => model is { IsRefreshing: false, Overview: OverviewModel });
        return model;
    }
}
