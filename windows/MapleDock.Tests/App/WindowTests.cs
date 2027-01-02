using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CommunityToolkit.Mvvm.Input;
using MapleDock.App;
using MapleDock.App.Characters;
using MapleDock.App.Compare;
using MapleDock.App.Dummy;
using MapleDock.App.Enhancement;
using MapleDock.App.Hexa;
using MapleDock.App.Listing;
using MapleDock.App.News;
using MapleDock.App.Overview;
using MapleDock.App.Settings;
using MapleDock.App.Shared;
using MapleDock.App.Update;
using MapleDock.Core.Models;
using MapleDock.Core.OpenApi;
using MapleDock.Core.Storage;
using MapleDock.Core.Update;

namespace MapleDock.Tests.App;

public class WindowTests : StoreTests
{
    [AvaloniaFact]
    public async Task 카드의_긴_이름은_카드_밖으로_나가지_않는다()
    {
        var name = new string('W', 12);
        var list = $$"""{"account_list":[{"character_list":[{"ocid":"a","character_name":"{{name}}","world_name":"스카니아","character_class":"비숍","character_level":299}]}]}""";
        var app = new TestApp(Open(), new MemoryKeyStore("dummy"), new StubTransport(address => address.AbsolutePath.Split("v1/")[1] switch
        {
            "character/list" => (200, list),
            // 카드가 놓이면 뒤에서 기본 정보를 받아 이름을 맞춘다.
            "character/basic" => (200, Stub.FixtureText("basic").Replace("시험캐릭터", name)),
            _ => Server.Answer(address),
        }));
        var window = new MainWindow { DataContext = app.Main };
        window.Show();
        await Until(() => app.Names.Any() && !app.Library.IsLoading);
        Find<Button>(window, "SwitcherButton")!.Command!.Execute(null);
        // 목록을 받으면 카드를 새로 놓으므로, 자리를 잡은 카드를 찾은 그 자리에서 잰다.
        Button? card = null;
        TextBlock? label = null;
        await Until(() =>
        {
            card = window.GetVisualDescendants().OfType<Button>().SingleOrDefault(button => button.Classes.Contains("card"));
            label = card?.GetVisualDescendants().OfType<TextBlock>().SingleOrDefault(text => text.Text == name && text.Bounds.Width > 0);
            return label is not null;
        });
        Assert.InRange(card!.Bounds.Width, 148, 240);
        Assert.True(label!.TranslatePoint(new(label!.Bounds.Width, 0), card)!.Value.X <= card!.Bounds.Width - 10);
        window.Close();
    }

    [AvaloniaFact]
    public async Task 캐릭터와_설정_화면이_그려진다()
    {
        var app = new TestApp(Open(), new MemoryKeyStore("dummy"), Server.Fixtures());
        var window = new MainWindow { DataContext = app.Main };
        window.Show();
        await Until(() => app.Names.Any() && !app.Library.IsLoading);
        app.Main.Selected = app.Row("시험하나");
        await Until(() => Find<SelectableTextBlock>(window, "CombatPowerText")?.Text == "1234만 5678");
        Assert.True(window.GetVisualDescendants().OfType<ExperienceBar>().Single().IsEffectivelyVisible);
        // 캐릭터를 보는 동안에는 월드에 표시를 남기지 않아 그 월드를 다시 누를 수 있다.
        Assert.Null(Find<ListBox>(window, "List")!.SelectedItem);
        Assert.False(ShowsWorlds());

        Assert.Equal("시험하나", app.Main.SwitcherName);
        var tools = Find<ListBox>(window, "PageList")!.TranslatePoint(default, window);
        Find<Button>(window, "SwitcherButton")!.Command!.Execute(null);
        Dispatcher.UIThread.RunJobs();
        // 월드는 도구 아래에 나타나 도구의 자리가 그대로다.
        Assert.True(ShowsWorlds());
        Assert.Equal(tools, Find<ListBox>(window, "PageList")!.TranslatePoint(default, window));
        Assert.True(Find<ListBox>(window, "List")!.TranslatePoint(default, window)!.Value.Y > tools!.Value.Y);

        // 목록을 새로 받아도 고른 월드의 표시와 화면은 그대로다.
        Find<ListBox>(window, "List")!.SelectedIndex = 0;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(3, window.GetVisualDescendants().OfType<Button>().Count(button => button.Classes.Contains("card")));
        await app.Library.SyncAccountAsync();
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(app.Main.Worlds[0], Find<ListBox>(window, "List")!.SelectedItem);
        Assert.Single(window.GetVisualDescendants().OfType<CharacterPickerView>());

        app.Main.Selected = app.PageRow(Destination.Settings);
        Dispatcher.UIThread.RunJobs();
        Assert.Single(window.GetVisualDescendants().OfType<SettingsView>());
        Assert.False(ShowsWorlds());

        // 화면 줄은 월드 목록과 따로 있다. 고르면 월드 쪽 표시는 지워진다.
        var pages = Find<ListBox>(window, "PageList")!;
        Assert.Equal(8, pages.ItemCount);
        Assert.Equal(app.PageRow(Destination.Settings), pages.SelectedItem);
        Assert.Null(Find<ListBox>(window, "List")!.SelectedItem);

        pages.SelectedItem = app.PageRow(Destination.News);
        Dispatcher.UIThread.RunJobs();
        Assert.Single(window.GetVisualDescendants().OfType<NewsView>());

        pages.SelectedItem = app.PageRow(Destination.Enhancement);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(app.PageRow(Destination.Enhancement), app.Main.Selected);
        Assert.Single(window.GetVisualDescendants().OfType<EnhancementView>());

        pages.SelectedItem = app.PageRow(Destination.Compare);
        Dispatcher.UIThread.RunJobs();
        Assert.Single(window.GetVisualDescendants().OfType<CompareView>());

        pages.SelectedItem = app.PageRow(Destination.Listing);
        Dispatcher.UIThread.RunJobs();
        Assert.Single(window.GetVisualDescendants().OfType<ListingView>());

        // 개요의 도움말에서도 사이드바의 같은 줄로 간다.
        app.Main.ShowDummyCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(app.PageRow(Destination.DummyDamage), pages.SelectedItem);
        Assert.Single(window.GetVisualDescendants().OfType<DummyView>());

        Find<ListBox>(window, "List")!.SelectedItem = app.Main.Worlds.Single(world => world.Name == "크로아");
        Dispatcher.UIThread.RunJobs();
        var card = window.GetVisualDescendants().OfType<Button>().Single(button => button.Classes.Contains("card"));
        card.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(app.Row("시험하나"), app.Main.Selected);
        Assert.Null(pages.SelectedItem);
        Assert.StartsWith("시험하나, 크로아 비숍, 레벨 ", app.Row("시험하나").AccessibleName);
        window.Close();

        bool ShowsWorlds() => window.GetVisualDescendants().OfType<TextBlock>().Single(text => text.Text == "월드").IsEffectivelyVisible && Find<ListBox>(window, "List")!.IsEffectivelyVisible;
    }

    /// <summary>도구가 아래에서 자리를 다 차지하면 월드를 고를 수 없다. 넘치는 월드는 굴려서 본다.</summary>
    [AvaloniaFact]
    public async Task 가장_낮은_창에서_알림이_모두_떠도_월드_목록에_온전한_줄이_남는다()
    {
        var update = new UpdateModel(new Version(1, 0, 0), new AppSettings(), () => Task.FromResult(AppRelease.Parse("v1.1.0", "https://github.com/ideyedi/maple-dock/releases/tag/v1.1.0")));
        var log = new ErrorLog(Path.Combine(Path.GetDirectoryName(File)!, "error.log"));
        var app = new TestApp(Open(), new MemoryKeyStore("dummy"), Server.Fixtures(), update: update, errors: new ErrorNotice(log));
        var window = new MainWindow { DataContext = app.Main };
        window.Height = window.MinHeight;
        window.Show();
        await Until(() => app.Names.Any() && !app.Library.IsLoading);
        log.Write("화면", new InvalidOperationException());
        app.Main.ShowPickerCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.True(Find<HyperlinkButton>(window, "UpdateLink")!.IsEffectivelyVisible);
        Assert.True(Find<Button>(window, "ErrorNoticeButton")!.IsEffectivelyVisible);
        var list = Find<ListBox>(window, "List")!;
        var row = list.GetVisualDescendants().OfType<ListBoxItem>().First();
        Assert.True(row.TranslatePoint(new(0, row.Bounds.Height), list)!.Value.Y <= list.Bounds.Height, $"목록 높이 {list.Bounds.Height}");
        window.Close();
    }

    [AvaloniaFact]
    public void 새_버전이_있으면_사이드바에_릴리스_페이지로_가는_줄이_보인다()
    {
        const string page = "https://github.com/ideyedi/maple-dock/releases/tag/v1.1.0";
        var update = new UpdateModel(new Version(1, 0, 0), new AppSettings(), () => Task.FromResult(AppRelease.Parse("v1.1.0", page)));
        var window = new MainWindow { DataContext = new TestApp(Open(), new MemoryKeyStore(), Server.Fixtures(), update: update).Main };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var link = Find<HyperlinkButton>(window, "UpdateLink")!;
        Assert.Equal(("새 버전 1.1.0", new Uri(page)), (link.Content, link.NavigateUri));
        window.Close();
    }

    [AvaloniaFact]
    public async Task 켤_때_지난_값을_다시_받아_보고_있는_화면에_보인다()
    {
        var store = Open();
        await SaveYesterday(store);
        // 지난 값이 화면에 보인 뒤에 답한다.
        using var shown = new ManualResetEventSlim();
        var server = new StubTransport(address =>
        {
            Assert.True(shown.Wait(Limit, Cancellation));
            return (200, Stub.FixtureText(address.Resource()));
        });
        var app = new TestApp(store, new MemoryKeyStore("dummy"), server);
        var threads = new List<bool>();
        app.Main.PropertyChanged += (_, change) =>
        {
            if (change.PropertyName != nameof(MainModel.Detail) || app.Main.Detail is not CharacterModel model) return;
            model.PropertyChanged += (_, _) => threads.Add(Dispatcher.UIThread.CheckAccess());
        };
        var window = new MainWindow { DataContext = app.Main };
        window.Show();
        await Until(() => Find<SelectableTextBlock>(window, "CombatPowerText")?.Text == "1000");
        shown.Set();
        await Until(() => Find<SelectableTextBlock>(window, "CombatPowerText")?.Text == "1234만 5678");
        Assert.Equal(["basic", "item-equipment", "stat"], Resources(server).Order());
        Assert.Null(Assert.IsType<CharacterModel>(app.Main.Detail).Notice);
        Assert.NotEmpty(threads);
        Assert.DoesNotContain(false, threads);
        window.Close();
    }

    [AvaloniaFact]
    public async Task 켤_때_다시_받지_못해도_알리지_않고_보이던_값을_둔다()
    {
        var store = Open();
        await SaveYesterday(store);
        var server = new StubTransport(500, "");
        var app = new TestApp(store, new MemoryKeyStore("dummy"), server);
        await app.Main.OpenAsync();
        // 뒤에서 하는 갱신이라 두 번 더 불러 보고 그만둔다.
        Assert.Equal(3, server.Requests.Count);
        var model = Assert.IsType<CharacterModel>(app.Main.Detail);
        await Until(() => model.Overview is OverviewModel);
        Assert.Equal("1000", ((OverviewModel)model.Overview).Banner.CombatPower);
        Assert.Null(model.Notice);
    }

    [AvaloniaFact]
    public async Task 켜_둔_채_날짜가_바뀌면_다시_받는다()
    {
        var store = Open();
        await SaveYesterday(store);
        var server = Server.Fixtures();
        var app = new TestApp(store, new MemoryKeyStore("dummy"), server);
        await app.Main.RefreshIfDayChangedAsync();
        Assert.Empty(server.Requests);
        await app.Main.OpenAsync();
        Assert.Equal(3, server.Requests.Count);

        await app.Main.RefreshIfDayChangedAsync();
        Assert.Equal(3, server.Requests.Count);
        var tomorrow = DateTimeOffset.UtcNow.AddDays(1);
        await app.Main.RefreshIfDayChangedAsync(tomorrow);
        Assert.Equal(["basic", "basic", "item-equipment", "item-equipment", "stat", "stat"], Resources(server).Order());
        await app.Main.RefreshIfDayChangedAsync(tomorrow);
        Assert.Equal(6, server.Requests.Count);
    }

    [AvaloniaFact]
    public async Task 갱신이_실패한_날은_한_시간_뒤에_다시_해_보고_하루_네_번에서_그친다()
    {
        var store = Open();
        await SaveYesterday(store);
        var isDown = true;
        var server = new StubTransport(address => isDown ? (500, "") : (200, Stub.FixtureText(address.Resource())));
        var app = new TestApp(store, new MemoryKeyStore("dummy"), server);
        // 날짜가 넘어가지 않게 오늘 낮 12시(한국 시간)부터 센다.
        var korea = DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(9));
        var start = new DateTimeOffset(korea.Year, korea.Month, korea.Day, 12, 0, 0, korea.Offset);
        await app.Main.OpenAsync(start);
        // 뒤에서 하는 호출이라 한 번에 세 번 부르고 그만둔다.
        Assert.Equal(3, server.Requests.Count);

        await app.Main.RefreshIfDayChangedAsync(start.AddMinutes(10));
        Assert.Equal(3, server.Requests.Count);
        await app.Main.RefreshIfDayChangedAsync(start.AddMinutes(70));
        await app.Main.RefreshIfDayChangedAsync(start.AddMinutes(140));
        await app.Main.RefreshIfDayChangedAsync(start.AddMinutes(210));
        Assert.Equal(12, server.Requests.Count);
        await app.Main.RefreshIfDayChangedAsync(start.AddMinutes(280));
        Assert.Equal(12, server.Requests.Count);

        // 다음 날에는 다시 해 보고, 되면 그날은 더 부르지 않는다.
        isDown = false;
        await app.Main.RefreshIfDayChangedAsync(start.AddDays(1));
        Assert.Equal(15, server.Requests.Count);
        await app.Main.RefreshIfDayChangedAsync(start.AddDays(1).AddMinutes(1));
        Assert.Equal(15, server.Requests.Count);
    }

    [AvaloniaTheory]
    [InlineData(false), InlineData(true)]
    public async Task 켜_둔_채_날이_바뀌면_새로_받지_못해도_만료까지_남은_날을_다시_센다(bool hasKey)
    {
        var store = Open();
        await store.SaveCharacterAsync(new SavedCharacter("ocid-1", "시험하나", "크로아", "비숍", 251, CharacterOrigin.Account));
        var now = DateTimeOffset.UtcNow;
        var today = GameDate.Containing(now);
        await store.SaveLatestAsync(Stub.Fixture("basic"), CharacterResource.Basic, "ocid-1", now);
        await store.SaveLatestAsync(Stub.Fixture("stat"), CharacterResource.Stat, "ocid-1", now);
        await store.SaveLatestAsync(Stub.Utf8("""{"item_equipment":[]}"""), CharacterResource.ItemEquipment, "ocid-1", now);
        await store.SaveLatestAsync(Stub.Utf8($$"""{"pet_1_name":"가","pet_1_date_expire":"{{today}}T23:59+09:00","pet_2_name":"나","pet_2_date_expire":"{{today.AddDays(8)}}T23:59+09:00"}"""), CharacterResource.PetEquipment, "ocid-1", now);
        await store.SaveLatestAsync(Stub.Utf8("{}"), CharacterResource.CashItemEquipment, "ocid-1", now);
        var server = new StubTransport(500, "");
        var app = new TestApp(store, new MemoryKeyStore(hasKey ? "dummy" : null), server);
        await app.Main.OpenAsync();
        var model = Assert.IsType<CharacterModel>(app.Main.Detail);
        await Until(() => model.PageTabs.Any(tab => tab.HasBadge));

        // 날이 그대로면 화면도 탭도 새로 놓지 않는다.
        await model.SelectPageCommand.ExecuteAsync(CharacterPage.Expiration);
        Assert.Equal("오늘 만료, D-8 / 1", Badges());
        var (page, tabs) = (model.PageContent, model.PageTabs);
        await app.Main.RefreshIfDayChangedAsync(now);
        await app.Main.RefreshOldScheduleAsync();
        await model.ReloadAsync();
        Assert.Same(page, model.PageContent);
        Assert.Same(tabs, model.PageTabs);
        Assert.Empty(server.Requests);

        var names = new List<string?>();
        model.PropertyChanged += (_, change) => names.Add(change.PropertyName);
        await app.Main.RefreshIfDayChangedAsync(now.AddDays(1));
        Assert.Equal("만료됨, D-7 / 2", Badges());
        Assert.Contains(nameof(CharacterModel.PageContent), names);
        // 배지가 그대로면 남은 날만 바뀌고 탭 줄은 새로 놓지 않는다.
        tabs = model.PageTabs;
        await app.Main.RefreshIfDayChangedAsync(now.AddDays(2));
        Assert.Equal("만료됨, D-6 / 2", Badges());
        Assert.Same(tabs, model.PageTabs);
        // 창으로 돌아올 때와 다른 탭을 열 때도 지금에 맞춰 다시 센다.
        await app.Main.RefreshOldScheduleAsync();
        Assert.Equal("오늘 만료, D-8 / 1", Badges());

        await model.SelectPageCommand.ExecuteAsync(CharacterPage.Overview);
        Assert.DoesNotContain("만료된 아이템 1개", Diagnostics());
        await app.Main.RefreshIfDayChangedAsync(now.AddDays(1));
        Assert.Contains("만료된 아이템 1개", Diagnostics());
        await model.SelectPageCommand.ExecuteAsync(CharacterPage.Expiration);
        Assert.Equal("오늘 만료, D-8 / 1", Badges());
        Assert.Equal(hasKey, server.Requests.Count > 0);

        // 줄마다의 남은 날과 탭의 배지.
        string Badges() => $"{string.Join(", ", Assert.IsType<ExpirationModel>(model.PageContent).Rows.Select(row => row.BadgeText))} / {model.PageTabs.Single(tab => tab.Page == CharacterPage.Equipment).Badge}";
        IEnumerable<string> Diagnostics() => Assert.IsType<OverviewModel>(model.PageContent).Diagnostics.Select(item => item.Title);
    }

    [AvaloniaFact]
    public async Task 만료_시각이_지난_뒤_창으로_돌아오면_날이_그대로여도_다시_센다()
    {
        var store = Open();
        await store.SaveCharacterAsync(new SavedCharacter("ocid-1", "시험하나", "크로아", "비숍", 251, CharacterOrigin.Account));
        var now = DateTimeOffset.UtcNow;
        var end = now.AddMinutes(2);
        await store.SaveLatestAsync(Stub.Fixture("basic"), CharacterResource.Basic, "ocid-1", now);
        await store.SaveLatestAsync(Stub.Fixture("stat"), CharacterResource.Stat, "ocid-1", now);
        await store.SaveLatestAsync(Stub.Utf8($$"""{"pet_1_name":"가","pet_1_date_expire":"{{end.ToOffset(TimeSpan.FromHours(9)):yyyy-MM-ddTHH:mm:sszzz}}"}"""), CharacterResource.PetEquipment, "ocid-1", now);
        var app = new TestApp(store, new MemoryKeyStore(), new StubTransport(500, ""));
        await app.Main.OpenAsync();
        var model = Assert.IsType<CharacterModel>(app.Main.Detail);
        await Until(() => model.PageTabs.Any(tab => tab.HasBadge));
        Assert.Contains("7일 이내 만료 예정 1개", Diagnostics());
        await model.SelectPageCommand.ExecuteAsync(CharacterPage.Expiration);
        Assert.Equal("오늘 만료", Badge());

        var page = model.PageContent;
        var draws = 0;
        model.PropertyChanged += (_, change) => draws += change.PropertyName == nameof(CharacterModel.PageContent) ? 1 : 0;
        await app.Main.RefreshIfDayChangedAsync(now.AddMinutes(1));
        Assert.Equal((0, "오늘 만료"), (draws, Badge()));
        await app.Main.RefreshIfDayChangedAsync(now.AddMinutes(3));
        await app.Main.RefreshIfDayChangedAsync(now.AddMinutes(4));
        Assert.Equal((1, "만료됨"), (draws, Badge()));
        Assert.Same(page, model.PageContent);

        await model.SelectPageCommand.ExecuteAsync(CharacterPage.Overview);
        await app.Main.RefreshIfDayChangedAsync(now.AddMinutes(3));
        Assert.Contains("만료된 아이템 1개", Diagnostics());

        string Badge() => Assert.Single(Assert.IsType<ExpirationModel>(model.PageContent).Rows).BadgeText;
        IEnumerable<string> Diagnostics() => Assert.IsType<OverviewModel>(model.PageContent).Diagnostics.Select(item => item.Title);
    }

    [AvaloniaFact]
    public async Task 키를_나중에_넣으면_다음_확인에서_받는다()
    {
        var store = Open();
        await SaveYesterday(store);
        var server = Server.Fixtures();
        var keys = new MemoryKeyStore();
        var app = new TestApp(store, keys, server);
        await app.Main.OpenAsync();
        await app.Main.RefreshIfDayChangedAsync();
        Assert.Empty(server.Requests);

        await app.Access.SaveAsync(ApiKey.Parse("dummy")!);
        await app.Main.RefreshIfDayChangedAsync();
        Assert.Contains("basic", Resources(server));
        Assert.Contains("stat", Resources(server));
    }

    [AvaloniaFact]
    public async Task 목록에_초점이_있어도_F5_로_보고_있는_캐릭터를_새로_받는다()
    {
        var store = Open();
        await store.SaveCharacterAsync(new SavedCharacter("ocid-1", "시험하나", "크로아", "비숍", 251, CharacterOrigin.Account));
        await store.SaveLatestAsync(Stub.Fixture("basic"), CharacterResource.Basic, "ocid-1", DateTimeOffset.UtcNow);
        await store.SaveLatestAsync(Stub.Fixture("stat"), CharacterResource.Stat, "ocid-1", DateTimeOffset.UtcNow);
        await store.SaveLatestAsync(Stub.Fixture("item-equipment"), CharacterResource.ItemEquipment, "ocid-1", DateTimeOffset.UtcNow);
        var server = Server.Fixtures();
        var app = new TestApp(store, new MemoryKeyStore("dummy"), server);
        var window = new MainWindow { DataContext = app.Main };
        window.Show();
        await Until(() => app.Main.Detail is CharacterModel { Overview: OverviewModel });
        Assert.Empty(server.Requests);

        window.GetVisualDescendants().OfType<ListBox>().First().Focus();
        window.KeyPressQwerty(PhysicalKey.F5, RawInputModifiers.None);
        // 모두 방금 받은 것이라 부르지 않고 알리기만 한다.
        await Until(() => app.Main.Detail is CharacterModel { Notice: { } notice } && notice.StartsWith("받은 지 15분이 안 돼", StringComparison.Ordinal));
        Assert.Empty(server.Requests);

        // 옥션을 넓게 연 동안에는 가려진 캐릭터를 받지 않는다.
        var count = server.Requests.Count;
        app.Main.Selected = app.PageRow(Destination.Auction);
        Assert.False(app.Main.RefreshShown());
        Assert.Equal(count, server.Requests.Count);
        window.Close();
    }

    [Fact]
    public void 자료_폴더는_절대_경로로_줄_때만_바꾼다()
    {
        // 절대 경로의 모양과 구분자는 운영체제마다 다르다.
        var root = OperatingSystem.IsWindows() ? @"C:\" : "/";
        string Folder(string name) => Path.Combine(root, name) + Path.DirectorySeparatorChar;
        foreach (var value in new[] { null, "", "data" }) Assert.Null(AppServices.ReadOverride(value));
        Assert.Equal(Folder("data"), AppServices.ReadOverride(Folder("data")));
        Assert.Equal("MapleDock", AppServices.InstanceNameFor(null));
        // 같은 폴더면 적는 방법이 달라도 하나만 뜬다.
        Assert.Equal(AppServices.InstanceNameFor(Folder("Data")), AppServices.InstanceNameFor(Path.Combine(root, "data")));
        Assert.NotEqual(AppServices.InstanceNameFor(Folder("data")), AppServices.InstanceNameFor(Folder("other")));
    }

    [Fact]
    public void 기록_파일이_깨져_열리지_않으면_그렇다고_알리고_위치를_보인다()
    {
        Open().Dispose();
        var bytes = System.IO.File.ReadAllBytes(File);
        bytes.AsSpan(0, 4096).Clear();
        System.IO.File.WriteAllBytes(File, bytes);
        var broken = AppServices.CannotOpen(Assert.ThrowsAny<Microsoft.Data.Sqlite.SqliteException>(() => Open()), File);
        Assert.Equal("기록 파일이 깨져 열지 못했습니다", broken.Title);
        Assert.Contains(File, broken.Text);
        Assert.Equal(bytes, System.IO.File.ReadAllBytes(File));

        Assert.Equal("저장소를 열지 못했습니다", AppServices.CannotOpen(new IOException(), File).Title);
        Assert.Equal("저장소를 열지 못했습니다", AppServices.CannotOpen(new Microsoft.Data.Sqlite.SqliteException("", 13), File).Title);
    }

    [AvaloniaFact]
    public async Task 키가_없으면_켤_때_아무것도_부르지_않는다()
    {
        var store = Open();
        await SaveYesterday(store);
        var server = Server.Fixtures();
        await new TestApp(store, new MemoryKeyStore(), server).Main.OpenAsync();
        Assert.Empty(server.Requests);
    }

    /// <summary>옥션을 나란히 연 가장 좁은 창에서도 발급부터 저장까지 옆으로 밀리지 않고 끝난다.</summary>
    [AvaloniaTheory]
    [InlineData(false), InlineData(true)]
    public async Task 키가_없을_때의_첫_화면에서_키를_저장한다(bool isSplit)
    {
        var app = new TestApp(Open(), new MemoryKeyStore(), Server.Fixtures(), new AppSettings { IsAuctionSplit = isSplit });
        var window = new MainWindow { DataContext = app.Main, Width = 1040, Height = 680 };
        window.Show();
        await Until(() => window.GetVisualDescendants().OfType<KeySetupView>().Any());
        var view = window.GetVisualDescendants().OfType<KeySetupView>().Single();
        foreach (var control in view.GetVisualDescendants().OfType<Control>().Where(control => control is TextBlock or Button or TextBox && control.IsEffectivelyVisible))
        {
            var corner = control.TranslatePoint(new Point(control.Bounds.Width, control.Bounds.Height), view)!.Value;
            Assert.True(corner.X <= view.Bounds.Width && corner.Y <= view.Bounds.Height, $"{control} 이 {corner} 까지 나온다");
        }
        Assert.Equal("https://openapi.nexon.com/ko/my-application/create-app/", Find<HyperlinkButton>(window, "IssueButton")!.NavigateUri!.AbsoluteUri);

        var box = Find<TextBox>(window, "KeyBox")!;
        Assert.NotEqual(default, box.PasswordChar);
        box.Focus();
        window.KeyTextInput("dummy");
        window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        await Until(() => app.Names.Any());
        window.Close();
    }

    private static async Task SaveYesterday(SnapshotStore store)
    {
        await store.SaveCharacterAsync(new SavedCharacter("ocid-1", "시험하나", "크로아", "비숍", 251, CharacterOrigin.Account));
        var yesterday = DateTimeOffset.UtcNow.AddDays(-1);
        await store.SaveLatestAsync(Stub.Fixture("basic"), CharacterResource.Basic, "ocid-1", yesterday);
        await store.SaveLatestAsync(Stub.Utf8(Stub.FixtureText("stat").Replace("12345678", "1000")), CharacterResource.Stat, "ocid-1", yesterday);
        await store.SaveLatestAsync(Stub.Fixture("item-equipment"), CharacterResource.ItemEquipment, "ocid-1", yesterday);
    }

    private static IEnumerable<string> Resources(StubTransport server) => server.Requests.Select(request => request.Address.Resource());

    [AvaloniaTheory]
    [InlineData(false, 1000, 1, 0)]
    [InlineData(false, 460, 0, 1)]
    [InlineData(true, 1000, 1, 0)]
    [InlineData(true, 460, 0, 1)]
    public void 장비와_스킬_화면은_좁으면_상세를_아래로_내린다(bool skills, double width, int column, int row)
    {
        UserControl view = skills ? new MapleDock.App.Skills.SkillsView() : new MapleDock.App.Equipment.EquipmentView();
        var window = new Window { Width = width, Height = 700, Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        var detail = view.FindControl<ScrollViewer>("DetailPane")!;
        Assert.Equal((column, row), (Grid.GetColumn(detail), Grid.GetRow(detail)));
        // 옆으로 밀려 폭이 0 이 되면 고른 장비가 보이지 않는다.
        Assert.True(detail.Bounds.Width > 300, $"상세 폭 {detail.Bounds.Width}");
        window.Close();
    }

    /// <summary>처음 켠 창과 가장 작은 창, 그 창에서 옥션을 나란히 연 폭. 탭과 오른쪽 버튼이 겹치거나 밀려나지 않는다.</summary>
    [AvaloniaTheory]
    [InlineData(1200, false), InlineData(1040, false), InlineData(1200, true), InlineData(1040, true)]
    public async Task 탭_줄은_만료_배지가_있어도_넘치지_않는다(double width, bool isSplit)
    {
        var gear = Stub.FixtureText("item-equipment").Replace("\"date_option_expire\":null", $"\"date_option_expire\":\"{DateTimeOffset.UtcNow.AddDays(3):yyyy-MM-ddTHH:mm}+00:00\"");
        var app = new TestApp(Open(), new MemoryKeyStore("dummy"), new StubTransport(address => address.Resource() == "item-equipment" ? (200, gear) : Server.Answer(address)),
            new AppSettings { IsAuctionSplit = isSplit });
        var window = new MainWindow { DataContext = app.Main, Width = width, Height = 680 };
        window.Show();
        await Until(() => app.Names.Any() && !app.Library.IsLoading);
        app.Main.Selected = app.Row("시험하나");
        await Until(() => app.Main.Detail is CharacterModel model && model.PageTabs.Any(tab => tab.HasBadge) && !model.IsRefreshing);
        var bar = Find<Grid>(window, "Bar")!;
        var tabs = bar.GetVisualDescendants().OfType<Button>().Where(button => button.Classes.Contains("tab")).ToList();
        Assert.Equal(CharacterTabs.All.Count, tabs.Count);
        Assert.True(Right(tabs[^1]) <= Find<ItemsControl>(window, "Tabs")!.Bounds.Right);
        Assert.True(Right(Find<Button>(window, "RefreshButton")!) <= bar.Bounds.Width);
        window.Close();

        double Right(Button button) => button.TranslatePoint(new(button.Bounds.Width, 0), bar)!.Value.X;
    }

    [AvaloniaTheory]
    [InlineData(1000, 1, 0)]
    [InlineData(460, 0, 1)]
    public void 강화_통계는_좁으면_표를_위아래로_쌓는다(double width, int column, int row)
    {
        var view = new EnhancementView();
        var window = new Window { Width = width, Height = 700, Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        var potential = view.FindControl<Border>("PotentialPanel")!;
        Assert.Equal((column, row), (Grid.GetColumn(potential), Grid.GetRow(potential)));
        window.Close();
    }

    [AvaloniaTheory]
    [InlineData(1000), InlineData(400)]
    public void 유니온은_좁아도_글이_잘리지_않고_적용_중인_프리셋을_가린다(double width)
    {
        const string longName = "이름이 아주 길어서 카드 한 줄에 다 들어가지 않는 시험 효과가 늘어납니다";
        var at = DateTimeOffset.UnixEpoch;
        UnionPreset Preset(int number, bool isActive) => new(number, isActive, [new UnionEffect(longName, "12.50%"), new UnionEffect("시험 효과", isActive ? "150 · Lv.10" : "-")]);
        var union = new UnionCheck(
            new(new Union(8500, "시험 그랜드 마스터 유니온"), at),
            new(new UnionRaider(new UnionPresets([Preset(1, false), Preset(2, true)], "비어 온 프리셋: 3번"), [longName]), at),
            new(new UnionArtifact(new UnionPresets([], null), 3), at), null);
        var view = new LoadoutView { DataContext = new LoadoutModel(new Loadout(null, null, null), union, new RelayCommand(() => { }), new RelayCommand(() => { })) };
        var window = new Window { Width = width, Height = 700, Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        var texts = view.GetVisualDescendants().OfType<TextBlock>().Where(text => text.IsEffectivelyVisible).ToList();
        Assert.All(texts, text => Assert.True(text.TranslatePoint(new(text.Bounds.Width, 0), view)!.Value.X <= width - 16, text.Text));
        string[] expected =
        [
            "아직 불러온 세팅이 없습니다", "레벨 8,500 · 시험 그랜드 마스터 유니온", "받지 못한 자료: 유니온 챔피언", "비어 온 프리셋: 3번",
            "프리셋 2 적용 중", "아티팩트 AP 3 남음", "응답에 아티팩트 효과가 없습니다", longName, "150 · Lv.10",
        ];
        Assert.All(expected, text => Assert.Contains(text, texts.Select(shown => shown.Text)));
        Assert.DoesNotContain("챔피언 휘장 효과 합계", texts.Select(text => text.Text));
        Assert.Equal([false, true], view.GetVisualDescendants().OfType<Border>().Where(border => border.Classes.Contains("union")).Select(border => border.Classes.Contains("active")));
        window.Close();
    }

    [AvaloniaTheory]
    [InlineData(false), InlineData(true)]
    public async Task 유니온을_키보드로_받아도_초점이_버튼에_남는다(bool isMoving)
    {
        var received = new TaskCompletionSource();
        var command = new AsyncRelayCommand(() => received.Task);
        var view = new LoadoutView { DataContext = new LoadoutModel(new Loadout(null, null, null), new UnionCheck(null, null, null, null), command, command) };
        var other = new Button();
        var window = new Window { Width = 1000, Height = 700, Content = new StackPanel { Children = { other, view } } };
        FocusKeeper.Attach(window);
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var button = Find<Button>(window, "FetchButton")!;
        button.Focus();
        window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal((true, false), (command.IsRunning, button.IsEffectivelyEnabled));
        // 받는 동안 다른 곳으로 옮겨 갔으면 빼앗지 않는다.
        if (isMoving) other.Focus();
        received.SetResult();
        await Until(() => button.IsEffectivelyEnabled);
        Assert.Same(isMoving ? other : button, window.FocusManager?.GetFocusedElement());
        window.Close();
    }

    [AvaloniaTheory]
    [InlineData(1000, 2, 0)]
    [InlineData(400, 0, 1)]
    public void 세팅의_상승량은_좁으면_스탯_이름_아래에_쓴다(double width, int column, int row)
    {
        var stats = new HyperStatPreset(1, true, [new HyperStatLevel("보스 몬스터 데미지", 10, "보스 몬스터 데미지 35% 증가")], 5);
        var view = new LoadoutView { DataContext = new LoadoutModel(new Loadout(new HyperStat(1, [stats]), null, null), new UnionCheck(null, null, null, null), new RelayCommand(() => { }), new RelayCommand(() => { })) };
        var window = new Window { Width = width, Height = 700, Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        var texts = view.GetVisualDescendants().OfType<TextBlock>().Where(text => text.IsEffectivelyVisible).ToList();
        var increase = texts.Single(text => text.Text == "보스 몬스터 데미지 35% 증가");
        Assert.Equal((column, row), (Grid.GetColumn(increase), Grid.GetRow(increase)));
        Assert.All(texts, text => Assert.True(text.TranslatePoint(new(text.Bounds.Width, 0), view)!.Value.X <= width - 16));
        // 받지 못한 것은 이름만 알리고 구역을 두지 않는다.
        Assert.Contains("받지 못한 자료: 어빌리티, 세트 효과", texts.Select(text => text.Text));
        Assert.DoesNotContain("세트 효과", texts.Select(text => text.Text));
        window.Close();
    }

    [AvaloniaFact]
    public void 세팅에서_프리셋_카드를_누르면_그_상승량을_보인다()
    {
        static HyperStatPreset Preset(int number, bool isActive, params HyperStatLevel[] stats) => new(number, isActive, stats, 5);
        static Loadout With(params HyperStatPreset[] presets) => new(new HyperStat(2, presets), null, null);
        var union = new UnionCheck(null, null, null, null);
        var loadout = With(Preset(1, false, new HyperStatLevel("STR", 3, "힘 90 증가"), new HyperStatLevel("DEX", 1, "")), Preset(2, true, new HyperStatLevel("STR", 1, "힘 30 증가")), Preset(3, false));
        var model = new LoadoutModel(loadout, union, new RelayCommand(() => { }), new RelayCommand(() => { }));
        var window = new Window { Width = 1000, Height = 700, Content = new LoadoutView { DataContext = model } };
        window.Show();
        Assert.Equal(("프리셋 2 상승량", "힘 30 증가|", "프리셋 2 적용 중, 남은 포인트 5, 선택됨"), Shown());

        window.GetVisualDescendants().OfType<Button>().Single(button => button.Classes.Contains("preset") && button.Tag is 1).RaiseEvent(new(Button.ClickEvent));
        Assert.Equal(("프리셋 1 상승량", "힘 90 증가|-", "프리셋 1, 남은 포인트 5, 선택됨"), Shown());
        // 새로 받아도 고른 것이 남는다.
        model.Update(With(Preset(1, false, new HyperStatLevel("STR", 4, "힘 120 증가")), Preset(2, true), Preset(3, false)), union, isFetchingUnion: false);
        Assert.Equal(("프리셋 1 상승량", "힘 120 증가", "프리셋 1, 남은 포인트 5, 선택됨"), Shown());
        window.Close();

        (string?, string, string?) Shown()
        {
            Dispatcher.UIThread.RunJobs();
            var selected = window.GetVisualDescendants().OfType<Button>().Single(button => button.Classes.Contains("preset") && button.Classes.Contains("selected"));
            return (model.Hyper!.IncreaseTitle, string.Join('|', model.Hyper.Rows.Select(row => row.Increase)), Avalonia.Automation.AutomationProperties.GetName(selected));
        }
    }

    private static T? Find<T>(Window window, string name) where T : Control =>
        window.GetVisualDescendants().OfType<T>().FirstOrDefault(control => control.Name == name);


    /// <summary>탭을 바꾸면 화면을 새로 만들어 굴린 자리를 잃는다.</summary>
    [AvaloniaFact]
    public async Task 탭과_캐릭터를_오가도_굴려_둔_자리로_돌아온다()
    {
        var app = new TestApp(Open(), new MemoryKeyStore("dummy"), new StubTransport(Server.AnswerAll));
        var window = new MainWindow { DataContext = app.Main, Width = 1040, Height = 600 };
        window.Show();
        await Until(() => app.Main.Detail is CharacterModel { IsRefreshing: false, Overview: OverviewModel });
        var model = (CharacterModel)app.Main.Detail!;
        await model.SelectPageCommand.ExecuteAsync(CharacterPage.Loadout);
        await Until(() => Scroller() is { } viewer && viewer.Extent.Height > viewer.Viewport.Height + 200 && !model.IsRefreshing);
        var old = Scroller()!;
        old.Offset = new Vector(0, 150);
        Dispatcher.UIThread.RunJobs();

        await model.SelectPageCommand.ExecuteAsync(CharacterPage.Scheduler);
        await Until(() => Scroller()?.Name == "Scroller");
        Assert.Equal(0, Scroller()!.Offset.Y);
        await model.SelectPageCommand.ExecuteAsync(CharacterPage.Loadout);
        await Until(() => Scroller()?.Offset.Y == 150);
        Assert.NotSame(old, Scroller());

        app.Main.PickCharacterCommand.Execute(app.Main.Items.First(item => item.Character.Ocid != model.Ocid).Character.Ocid);
        Dispatcher.UIThread.RunJobs();
        app.Main.PickCharacterCommand.Execute(model.Ocid);
        await Until(() => model is { ActivePage: CharacterPage.Loadout, IsRefreshing: false } && Scroller()?.Offset.Y == 150);
        // 주간 보스에서 열면 보던 자리 대신 보스로 내려간다.
        await model.SelectPageCommand.ExecuteAsync(CharacterPage.Scheduler);
        await Until(() => Scroller()?.Name == "Scroller");
        Scroller()!.Offset = new Vector(0, 5);
        Dispatcher.UIThread.RunJobs();
        app.Main.Selected = app.PageRow(Destination.WeeklyBoss);
        Dispatcher.UIThread.RunJobs();
        app.Main.ShowScheduleCommand.Execute(model.Ocid);
        await Until(() => Scroller()?.Offset.Y > 5);
        window.Close();

        ScrollViewer? Scroller() => window.GetVisualDescendants().OfType<ContentControl>().FirstOrDefault(control => control.Name == "PageHost")?
            .GetVisualDescendants().OfType<ScrollViewer>().FirstOrDefault(viewer => viewer is { TemplatedParent: null, IsEffectivelyVisible: true });
    }
}
