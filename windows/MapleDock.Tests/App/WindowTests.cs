using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using MapleDock.App;
using MapleDock.App.Characters;
using MapleDock.App.Overview;
using MapleDock.App.Settings;
using MapleDock.App.Update;
using MapleDock.Core.Models;
using MapleDock.Core.Storage;
using MapleDock.Core.Update;

namespace MapleDock.Tests.App;

public class WindowTests : StoreTests
{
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
        Assert.Equal(app.Main.Selected, Find<ListBox>(window, "List")?.SelectedItem);

        Assert.Equal("시험하나", app.Main.SwitcherName);
        Assert.NotNull(Find<Button>(window, "SwitcherButton"));

        // 머리글을 눌러도, 목록을 새로 받아도 선택 표시는 그대로다.
        Find<ListBox>(window, "List")!.SelectedIndex = 0;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(app.Row("시험하나"), Find<ListBox>(window, "List")!.SelectedItem);
        await app.Library.SyncAccountAsync();
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(app.Row("시험하나"), Find<ListBox>(window, "List")!.SelectedItem);

        app.Main.Selected = app.PageRow(Destination.Settings);
        Dispatcher.UIThread.RunJobs();
        Assert.Single(window.GetVisualDescendants().OfType<SettingsView>());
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
            Assert.True(shown.Wait(TimeSpan.FromSeconds(5), Cancellation));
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
        Assert.Equal(["basic", "stat"], Resources(server).Order());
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
        Assert.Equal("1000", ((OverviewModel)model.Overview).CombatPower);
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
        Assert.Equal(2, server.Requests.Count);

        await app.Main.RefreshIfDayChangedAsync();
        Assert.Equal(2, server.Requests.Count);
        var tomorrow = GameDate.Containing(DateTimeOffset.UtcNow).AddDays(1);
        await app.Main.RefreshIfDayChangedAsync(tomorrow);
        Assert.Equal(["basic", "basic", "stat", "stat"], Resources(server).Order());
        await app.Main.RefreshIfDayChangedAsync(tomorrow);
        Assert.Equal(4, server.Requests.Count);
    }

    [AvaloniaFact]
    public async Task 목록에_초점이_있어도_F5_로_보고_있는_캐릭터를_새로_받는다()
    {
        var store = Open();
        await store.SaveCharacterAsync(new SavedCharacter("ocid-1", "시험하나", "크로아", "비숍", 251, CharacterOrigin.Account));
        await store.SaveLatestAsync(Stub.Fixture("basic"), CharacterResource.Basic, "ocid-1", DateTimeOffset.UtcNow);
        await store.SaveLatestAsync(Stub.Fixture("stat"), CharacterResource.Stat, "ocid-1", DateTimeOffset.UtcNow);
        var server = Server.Fixtures();
        var app = new TestApp(store, new MemoryKeyStore("dummy"), server);
        var window = new MainWindow { DataContext = app.Main };
        window.Show();
        await Until(() => app.Main.Detail is CharacterModel { Overview: OverviewModel });
        Assert.Empty(server.Requests);

        window.GetVisualDescendants().OfType<ListBox>().First().Focus();
        window.KeyPressQwerty(PhysicalKey.F5, RawInputModifiers.None);
        await Until(() => server.Requests.Count > 0 && app.Main.Detail is CharacterModel { IsRefreshing: false });
        // 방금 받은 기본 정보는 두고, 아직 없는 것만 받는다.
        Assert.NotEmpty(server.Requests);

        // 옥션을 넓게 연 동안에는 가려진 캐릭터를 받지 않는다.
        var count = server.Requests.Count;
        app.Main.Selected = app.PageRow(Destination.Auction);
        Assert.False(app.Main.RefreshShown());
        Assert.Equal(count, server.Requests.Count);
        window.Close();
    }

    [Theory]
    [InlineData(null, null), InlineData("", null), InlineData("data", null), InlineData(@"C:\somewhere\data\", @"C:\somewhere\data\")]
    public void 자료_폴더는_절대_경로로_줄_때만_바꾼다(string? value, string? expected)
    {
        Assert.Equal(expected, AppServices.ReadOverride(value));
        Assert.Equal("MapleDock", AppServices.InstanceNameFor(null));
        // 같은 폴더면 적는 방법이 달라도 하나만 뜬다.
        Assert.Equal(AppServices.InstanceNameFor(@"C:\Data\"), AppServices.InstanceNameFor(@"c:\data"));
        Assert.NotEqual(AppServices.InstanceNameFor(@"C:\data"), AppServices.InstanceNameFor(@"C:\other"));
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

    private static async Task SaveYesterday(SnapshotStore store)
    {
        await store.SaveCharacterAsync(new SavedCharacter("ocid-1", "시험하나", "크로아", "비숍", 251, CharacterOrigin.Account));
        var yesterday = DateTimeOffset.UtcNow.AddDays(-1);
        await store.SaveLatestAsync(Stub.Fixture("basic"), CharacterResource.Basic, "ocid-1", yesterday);
        await store.SaveLatestAsync(Stub.Utf8(Stub.FixtureText("stat").Replace("12345678", "1000")), CharacterResource.Stat, "ocid-1", yesterday);
    }

    private static IEnumerable<string> Resources(StubTransport server) => server.Requests.Select(request => request.Address.Resource());

    private static T? Find<T>(Window window, string name) where T : Control =>
        window.GetVisualDescendants().OfType<T>().FirstOrDefault(control => control.Name == name);

    private static async Task Until(Func<bool> condition)
    {
        for (var i = 0; i < 300 && !condition(); i++)
        {
            await Task.Delay(10, Cancellation);
            Dispatcher.UIThread.RunJobs();
        }
        Assert.True(condition());
    }
}
