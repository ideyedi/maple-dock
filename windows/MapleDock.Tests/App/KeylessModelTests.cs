using MapleDock.App.Characters;
using MapleDock.App.Compare;
using MapleDock.App.Growth;
using MapleDock.App.Hexa;
using MapleDock.App.History;
using MapleDock.App.News;
using MapleDock.App.Overview;
using MapleDock.App.Settings;
using MapleDock.App.Shared;
using MapleDock.App.WeeklyBoss;
using MapleDock.Core.Models;
using MapleDock.Core.Storage;

namespace MapleDock.Tests.App;

/// <summary>키 없이 닉네임으로 보는 앱.</summary>
public class KeylessModelTests : StoreTests
{
    private const string LockedTitle = "내 API 키가 필요합니다";

    private static async Task<CharacterModel> Look(TestApp app, string name = "시험하나")
    {
        app.Main.NewName = name;
        await app.Main.AddCommand.ExecuteAsync(null);
        var model = Assert.IsType<CharacterModel>(app.Main.Detail);
        await Until(() => model.Overview is OverviewModel && !model.IsRefreshing);
        return model;
    }

    private static void AssertLocked(object? content)
    {
        var guide = Assert.IsType<Guide>(content);
        Assert.Equal((LockedTitle, "API 키 넣기"), (guide.Title, guide.Action?.Text));
    }

    [Fact]
    public async Task 첫_화면에서_닉네임으로_찾아_열고_다시_켜도_남는다()
    {
        var (store, nexon, lookup) = (Open(), Server.Fixtures(), LookupServer.Fixtures());
        var app = new TestApp(store, new MemoryKeyStore(), nexon, lookup: lookup);
        await app.Main.OpenAsync();
        Assert.IsType<LookupForm>(app.Main.Detail);
        await Look(app);
        Assert.Equal(["시험하나"], app.Names);

        app = new TestApp(store, new MemoryKeyStore(), nexon, lookup: lookup);
        await app.Main.OpenAsync();
        Assert.Equal("시험하나", Assert.IsType<CharacterItem>(app.Main.Selected).Character.Name);
        Assert.Empty(nexon.Requests);
    }

    [Fact]
    public async Task 목록이_비었을_때_비교에서_찾으면_왼쪽에만_둔다()
    {
        var app = new TestApp(Open(), new MemoryKeyStore(), Server.Fixtures(), lookup: LookupServer.Fixtures());
        await app.Main.OpenAsync();
        app.Main.Selected = app.PageRow(Destination.Compare);
        var compare = Assert.IsType<CompareModel>(app.Main.Detail);
        compare.NewName = "시험하나";
        await compare.FindCommand.ExecuteAsync(null);
        Assert.Equal((Assert.Single(app.Library.Characters).Ocid, null, null), (compare.LeftChoice?.Ocid, compare.RightChoice, compare.FindError));
    }

    [Fact]
    public async Task 찾지_못한_까닭은_첫_화면에만_적는다()
    {
        var reply = (429, LookupServer.Error("VISITOR_LIMIT", "하루 몫을 다 썼습니다."));
        var app = new TestApp(Open(), new MemoryKeyStore(), Server.Fixtures(), lookup: new StubTransport(_ => reply));
        await app.Main.OpenAsync();
        app.Main.NewName = "시험하나";
        await app.Main.AddCommand.ExecuteAsync(null);
        Assert.IsType<LookupForm>(app.Main.Detail);
        Assert.Equal(("하루 몫을 다 썼습니다.", false), (app.Library.Error, app.Main.ShowsListError));
        app.Access.AskKeyCommand.Execute(null);
        Assert.False(app.Main.ShowsListError);
        app.Main.Selected = app.PageRow(Destination.Listing);
        Assert.True(app.Main.ShowsListError);

        reply = (400, Stub.Error("OPENAPI00004"));
        await app.Main.AddCommand.ExecuteAsync(null);
        Assert.Equal("캐릭터를 찾지 못했습니다.", app.Library.Error);
    }

    [Fact]
    public async Task 내_키로만_받는_탭과_도구는_부르지_않고_까닭을_보인다()
    {
        var (nexon, lookup) = (Server.Fixtures(), LookupServer.Fixtures());
        var app = new TestApp(Open(), new MemoryKeyStore(), nexon, lookup: lookup);
        await app.Main.OpenAsync();
        var model = await Look(app);
        var calls = lookup.Requests.Count;
        foreach (var page in new[] { CharacterPage.Skills, CharacterPage.Growth, CharacterPage.History })
        {
            await model.SelectPageCommand.ExecuteAsync(page);
            AssertLocked(model.PageContent);
            Assert.False(model.RefreshCommand.CanExecute(null));
        }
        foreach (var destination in new[] { Destination.WeeklyBoss, Destination.Enhancement })
        {
            app.Main.Selected = app.PageRow(destination);
            await Until(() => Guide() is not null);
            AssertLocked(Guide());
        }
        Assert.Equal(calls, lookup.Requests.Count);
        Assert.Empty(nexon.Requests);

        object? Guide() => app.Main.Detail switch
        {
            WeeklyBossModel weekly => weekly.EmptyGuide,
            MapleDock.App.Enhancement.EnhancementModel enhancement => enhancement.EmptyGuide,
            _ => null,
        };
    }

    [Fact]
    public async Task 나머지_탭과_소식은_서버를_거쳐_연다()
    {
        var (nexon, lookup) = (Server.Fixtures(), LookupServer.Fixtures());
        var app = new TestApp(Open(), new MemoryKeyStore(), nexon, lookup: lookup);
        await app.Main.OpenAsync();
        var model = await Look(app);
        foreach (var page in new[] { CharacterPage.Equipment, CharacterPage.Symbols, CharacterPage.Hexa, CharacterPage.Loadout, CharacterPage.Expiration, CharacterPage.Scheduler })
        {
            await model.SelectPageCommand.ExecuteAsync(page);
            Assert.Null(model.Notice);
            Assert.False(model.PageContent is Guide, $"{page}: {model.PageContent}");
        }
        // 한 명을 모두 여는 데 드는 것은 웹과 같은 열두 건이다.
        Assert.Equal(12, lookup.Requests.Count);

        app.Main.Selected = app.PageRow(Destination.News);
        var news = Assert.IsType<NewsModel>(app.Main.Detail);
        await Until(() => news.Events is not null && !news.IsRefreshing);
        Assert.Equal((15, null), (lookup.Requests.Count, news.EmptyGuide));
        Assert.Empty(nexon.Requests);
    }

    [Fact]
    public async Task 일정에는_보스컷만_보이고_저장한_거르기는_그대로_둔다()
    {
        var settings = new AppSettings { RegisteredOnly = true, BossFilter = BossFilter.Weekly };
        var app = new TestApp(Open(), new MemoryKeyStore(), Server.Fixtures(), settings, lookup: LookupServer.Fixtures());
        await app.Main.OpenAsync();
        var model = await Look(app);
        await model.SelectPageCommand.ExecuteAsync(CharacterPage.Scheduler);
        var schedule = Assert.IsType<SchedulerModel>(model.PageContent);
        var bosses = Assert.Single(schedule.Sections);
        Assert.Equal(("보스컷", true, false, false), (bosses.Title, schedule.IsCutOnly, schedule.HasBossCut, bosses.HasProgress));
        Assert.Equal(["전체", "해볼 만"], bosses.BossFilters.Select(tab => tab.Title));
        Assert.True(bosses.Entries.Count() > 20);
        Assert.All(bosses.Entries, row => Assert.False(row.IsUndone));
        Assert.Contains(bosses.Entries, row => row.Cut is not null);
        Assert.Equal((true, BossFilter.Weekly), (settings.RegisteredOnly, settings.BossFilter));
    }

    [Fact]
    public async Task 유니온에는_받기_대신_키_넣기를_둔다()
    {
        var app = new TestApp(Open(), new MemoryKeyStore(), Server.Fixtures(), lookup: LookupServer.Fixtures());
        await app.Main.OpenAsync();
        var model = await Look(app);
        await model.SelectPageCommand.ExecuteAsync(CharacterPage.Loadout);
        var loadout = Assert.IsType<LoadoutModel>(model.PageContent);
        Assert.Equal(("API 키 넣기", true), (loadout.FetchUnionText, loadout.NeedsKey));
        loadout.FetchUnionCommand.Execute(null);
        Assert.IsType<KeyForm>(app.Main.Detail);
    }

    [Fact]
    public async Task 키를_넣다가_돌아가면_보던_탭이_열린다()
    {
        var app = new TestApp(Open(), new MemoryKeyStore(), Server.Fixtures(), lookup: LookupServer.Fixtures());
        await app.Main.OpenAsync();
        app.Access.AskKeyCommand.Execute(null);
        Close(app);
        Assert.IsType<LookupForm>(app.Main.Detail);

        var model = await Look(app);
        await model.SelectPageCommand.ExecuteAsync(CharacterPage.Skills);
        ((Guide)model.PageContent).Action!.Command.Execute(null);
        Close(app);
        Assert.Equal(CharacterPage.Skills, Assert.IsType<CharacterModel>(app.Main.Detail).ActivePage);
        // 사이드바의 불러오기도 키를 넣는 화면을 연다.
        app.Main.SyncCommand.Execute(null);
        Assert.True(Assert.IsType<KeyForm>(app.Main.Detail).CanClose);
        // 다른 화면으로 가면 그만둔 것이다.
        app.Main.Selected = app.PageRow(Destination.Settings);
        app.Main.Selected = app.Row("시험하나");
        Assert.IsType<CharacterModel>(app.Main.Detail);

        static void Close(TestApp app) => Assert.IsType<KeyForm>(app.Main.Detail).CloseCommand!.Execute(null);
    }

    /// <summary>봉한 식별자는 우리 서버만 안다. 계정의 캐릭터면 넥슨에 다시 묻지 않고, 아니면 닉네임으로 찾는다.</summary>
    [Fact]
    public async Task 키를_넣으면_추가한_캐릭터를_내_키로_다시_찾고_보던_탭을_연다()
    {
        var settings = new AppSettings();
        var (store, lookup) = (Open(), LookupServer.Fixtures());
        var nexon = new StubTransport(address => address.Resource() == "skill" ? (200, ScreenCaptures.Sample(address)!) : Server.Answer(address));
        var app = new TestApp(store, new MemoryKeyStore(), nexon, settings, lookup: lookup);
        await app.Main.OpenAsync();
        await Look(app, "남의캐릭터");
        // 시험 서버의 월드가 목록과 같아야 계정의 캐릭터로 안다.
        await store.SaveCharacterAsync(new SavedCharacter(LookupServer.Sealed("시험하나"), "시험하나", "크로아", "비숍", 251, CharacterOrigin.Manual));
        await app.Library.LoadAsync();
        app.Main.PickCharacterCommand.Execute(LookupServer.Sealed("시험하나"));
        app.Main.ToggleFavoriteCommand.Execute(LookupServer.Sealed("시험하나"));
        var model = Assert.IsType<CharacterModel>(app.Main.Detail);
        await Until(() => !model.IsRefreshing);
        await model.SelectPageCommand.ExecuteAsync(CharacterPage.Skills);
        ((Guide)model.PageContent).Action!.Command.Execute(null);
        var asked = lookup.Requests.Count;

        await Save(app, "dummy");
        await Until(() => app.Main.Detail is CharacterModel { ActivePage: CharacterPage.Skills, IsRefreshing: false, Skills: not null });
        Assert.Equal("ocid-1", ((CharacterModel)app.Main.Detail!).Ocid);
        Assert.Equal(["ocid-1"], settings.FavoriteOcids);
        Assert.Equal("ocid-1", settings.MainCharacterOcid);
        Assert.Equal([("시험하나", "ocid-1"), ("시험둘", "ocid-2"), ("시험셋", "ocid-3"), ("남의캐릭터", "ocid-9")], app.Library.Characters.Select(character => (character.Name, character.Ocid)).OrderBy(item => item.Ocid));
        Assert.Equal(["id"], nexon.Requests.Where(request => request.Address.Resource() == "id").Select(request => request.Address.Resource()));
        Assert.Equal(asked, lookup.Requests.Count);
        Assert.DoesNotContain(nexon.Requests, request => request.Address.Query.Contains("sealed", StringComparison.Ordinal));
    }

    [Fact]
    public async Task 틀린_키는_지우고_까닭을_보인다()
    {
        var keys = new MemoryKeyStore();
        var store = Open();
        await store.SaveSymbolDailyAsync("a", new SymbolDaily("20", ""));
        var app = new TestApp(store, keys, new StubTransport(400, Stub.Error("OPENAPI00005")), lookup: LookupServer.Fixtures());
        await app.Main.OpenAsync();
        app.Access.AskKeyCommand.Execute(null);
        await Save(app, "wrong");
        await Until(() => app.Main.Detail is KeyForm { Error: KeyForm.Rejected });
        Assert.Null(await keys.LoadAsync());
        // 지우라고 한 것이 아니라서 키 없이 적은 것은 남긴다.
        Assert.Equal("20", (await store.ReadLatestAsync("a", saved => saved.SymbolDaily())).Arcane);
        // 돌아가면 키 없이 보던 것을 그대로 쓴다.
        ((KeyForm)app.Main.Detail!).CloseCommand!.Execute(null);
        await Look(app);
    }

    /// <summary>내 키로 받은 식별자에는 키의 일부가 들어 있을 수 있어 우리 서버로 보내지 않는다.</summary>
    [Fact]
    public async Task 키를_지우면_계정의_캐릭터는_닉네임으로_다시_찾고_받아_둔_기록은_보인다()
    {
        var store = Open();
        var day = GameDate.LatestRecorded(DateTimeOffset.UtcNow);
        await store.SaveRecordAsync(Stub.Fixture("basic"), CharacterResource.Basic, "ocid-2", day);
        await store.SaveRecordAsync(Stub.Fixture("stat"), CharacterResource.Stat, "ocid-2", day);
        await store.SaveRecordAsync(Stub.Fixture("item-equipment"), CharacterResource.ItemEquipment, "ocid-2", day);
        var lookup = LookupServer.Fixtures();
        var app = new TestApp(store, new MemoryKeyStore("dummy"), Server.Fixtures(), lookup: lookup);
        await app.Main.OpenAsync();
        await Until(() => app.Main.Detail is CharacterModel { IsRefreshing: false });
        Assert.Empty(lookup.Requests);

        await app.Access.DeleteKeyAsync();
        app.Main.Selected = app.Row("시험둘");
        var model = Assert.IsType<CharacterModel>(app.Main.Detail);
        await Until(() => model.Overview is OverviewModel && !model.IsRefreshing);
        Assert.Equal(["id", "basic", "stat", "item-equipment"], lookup.Requests.Select(request => request.Address.Resource()));
        Assert.DoesNotContain(lookup.Requests, request => request.Address.Query.Contains("ocid-", StringComparison.Ordinal));
        await model.SelectPageCommand.ExecuteAsync(CharacterPage.History);
        Assert.IsType<HistoryModel>(model.PageContent);
        await model.SelectPageCommand.ExecuteAsync(CharacterPage.Growth);
        Assert.IsType<GrowthModel>(model.PageContent);
        await model.SelectPageCommand.ExecuteAsync(CharacterPage.Skills);
        AssertLocked(model.PageContent);
    }

    [Fact]
    public async Task 한도를_다_쓰면_알림_옆에_키_넣기를_둔다()
    {
        var isOver = false;
        var app = new TestApp(Open(), new MemoryKeyStore(), Server.Fixtures(), lookup: new StubTransport(address => isOver ? (429, LookupServer.Error("SHARED_LIMIT", "한 시간 몫을 다 썼습니다.")) : LookupServer.Answer(address)));
        await app.Main.OpenAsync();
        var model = await Look(app);
        isOver = true;
        await model.SelectPageCommand.ExecuteAsync(CharacterPage.Symbols);
        Assert.Equal(("한 시간 몫을 다 썼습니다.", true), (model.Notice, model.NoticeAsksKey));
        await model.SelectPageCommand.ExecuteAsync(CharacterPage.Overview);
        Assert.Equal((null, false), (model.Notice, model.NoticeAsksKey));
    }

    private static Task Save(TestApp app, string key)
    {
        var form = Assert.IsType<KeyForm>(app.Main.Detail);
        form.Text = key;
        return form.SaveCommand.ExecuteAsync(null);
    }


    [Fact]
    public async Task 키가_없으면_10분_안에는_다시_부르지_않는다()
    {
        var app = new TestApp(Open(), new MemoryKeyStore(), Server.Fixtures(), lookup: LookupServer.Fixtures());
        await app.Main.OpenAsync();
        var model = await Look(app);
        await model.RefreshCommand.ExecuteAsync(null);
        Assert.Equal("받은 지 10분이 안 돼 다시 부르지 않았습니다. 서버 값도 평균 15분마다 바뀝니다.", model.Notice);
    }

    [Fact]
    public async Task 버튼은_키를_넣는_일과_기다리는_일을_글로_알린다()
    {
        using var gate = new ManualResetEventSlim();
        var app = new TestApp(Open(), new MemoryKeyStore(), Server.Fixtures(), lookup: new StubTransport(address =>
        {
            if (address.AbsolutePath.EndsWith("/id", StringComparison.Ordinal)) gate.Wait(Cancellation);
            return LookupServer.Answer(address);
        }));
        await app.Main.OpenAsync();
        Assert.Equal(("내 캐릭터 모두 보기", "추가", "보기"), (app.Main.SyncText, app.Main.AddText, app.Main.LookupText));
        app.Main.NewName = "시험하나";
        var finding = app.Main.AddCommand.ExecuteAsync(null);
        Assert.Equal(("찾는 중", "찾는 중"), (app.Main.AddText, app.Main.LookupText));
        gate.Set();
        await finding;
        Assert.Equal(("추가", "보기"), (app.Main.AddText, app.Main.LookupText));
    }

    [Fact]
    public async Task 키를_확인하는_동안_확인하는_중이라고_적는다()
    {
        using var gate = new ManualResetEventSlim();
        var app = new TestApp(Open(), new MemoryKeyStore(), new StubTransport(address =>
        {
            gate.Wait(Cancellation);
            return (400, Stub.Error("OPENAPI00005"));
        }), lookup: LookupServer.Fixtures());
        await app.Main.OpenAsync();
        app.Access.AskKeyCommand.Execute(null);
        var form = Assert.IsType<KeyForm>(app.Main.Detail);
        Assert.Equal("저장", form.SaveText);
        await Save(app, "test_key");
        await Until(() => form.SaveText == "확인하는 중");
        gate.Set();
        await Until(() => form.SaveText == "저장");
    }

    /// <summary>키 없이 볼 때만 카드의 끝에 키를 넣는 카드를 둔다.</summary>
    [Fact]
    public async Task 고르기의_끝에서_키를_넣을_수_있다()
    {
        var app = new TestApp(Open(), new MemoryKeyStore(), Server.Fixtures(), lookup: LookupServer.Fixtures());
        await app.Main.OpenAsync();
        await Look(app);
        app.Main.Selected = app.Main.Worlds[0];
        var picker = Assert.IsType<CharacterPickerModel>(app.Main.Detail);
        Assert.Equal(["CharacterCard", "KeyCard"], picker.Tiles.Select(tile => tile.GetType().Name));
        Assert.IsType<KeyCard>(picker.Tiles[^1]).AskKeyCommand.Execute(null);
        await Save(app, "test_key");
        await Until(() => app.Library.Characters.Count > 1 && !app.Library.IsLoading);
        Assert.DoesNotContain(picker.Tiles, tile => tile is KeyCard);
    }
}
