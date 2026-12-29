using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using MapleDock.App;
using MapleDock.App.Auction;
using MapleDock.App.Characters;
using MapleDock.App.Settings;

namespace MapleDock.Tests.App;

public class AuctionTests : StoreTests
{
    private const string Home = "https://auction.maplestory.nexon.com/";

    [Fact]
    public async Task 지금_열린_서버를_보이고_처음으로_돌아간다()
    {
        var browser = new FakeBrowser();
        var model = new AuctionModel(new FakeBrowsers());
        model.Attach(browser);
        browser.Move("https://nid.naver.com/login?id=1");
        Assert.Equal("nid.naver.com", model.CurrentHost);
        model.GoHomeCommand.Execute(null);
        Assert.Equal([Home, Home], browser.Opened);

        model.AskClearCommand.Execute(null);
        Assert.Equal((true, false), (model.IsConfirmingClear, browser.IsCleared));
        model.CancelClearCommand.Execute(null);
        Assert.False(model.IsConfirmingClear);
        model.AskClearCommand.Execute(null);
        await model.ClearCommand.ExecuteAsync(null);
        Assert.False(model.IsConfirmingClear);
        Assert.Equal((true, 3, "지웠습니다"), (browser.IsCleared, browser.Opened.Count, model.ClearResult));
    }

    /// <summary>옥션은 넥슨 API 를 쓰지 않아 키를 넣지 않고도 연다. 키는 설정에서 넣을 수 있다.</summary>
    [Fact]
    public async Task 키가_없어도_옥션을_열고_설정에서_키를_넣는다()
    {
        var server = Server.Fixtures();
        var app = new TestApp(Open(), new MemoryKeyStore(), server);
        await app.Main.OpenAsync();
        app.Main.Selected = app.PageRow(Destination.Auction);
        Assert.True(app.Main.IsAuctionOpen);
        Assert.NotNull(app.Main.Auction);
        Assert.False(app.Main.Auction.HasCharacter);
        Assert.Empty(server.Requests);

        app.Main.Selected = app.PageRow(Destination.Settings);
        var form = Assert.IsType<SettingsModel>(app.Main.Detail).Key;
        form.Text = "dummy";
        await form.SaveCommand.ExecuteAsync(null);
        await Until(() => app.Names.Any());
        Assert.Equal(3, app.Names.Count());
    }

    [Fact]
    public void 로그인_화면에서는_로그인_유지를_안내하고_캐릭터_선택_화면을_연다()
    {
        var browser = new FakeBrowser();
        var model = new AuctionModel(new FakeBrowsers());
        model.Attach(browser);
        Assert.False(model.NeedsSignInTip);
        browser.Move("https://nxlogin.nexon.com/auth/login?accesscode=1");
        Assert.True(model.NeedsSignInTip);
        browser.Move(Home + "buy");
        Assert.False(model.NeedsSignInTip);
        model.GoCharacterSelectCommand.Execute(null);
        Assert.Equal(Home + "character-select", browser.Opened[^1]);
    }

    [Fact]
    public void 로그인을_앱이_보관하면_로그인_유지를_안내하지_않는다()
    {
        var browser = new FakeBrowser();
        var model = new AuctionModel(new FakeBrowsers { KeepsLogin = true });
        model.Attach(browser);
        browser.Move("https://nxlogin.nexon.com/auth/login");
        Assert.False(model.NeedsSignInTip);
    }

    [Fact]
    public void 자물쇠는_https_에서만_보이고_http_면_알린다()
    {
        var browser = new FakeBrowser();
        var model = new AuctionModel(new FakeBrowsers());
        model.Attach(browser);
        Assert.Equal((false, false), (model.IsSecure, model.IsInsecure));
        browser.Move("https://auction.maplestory.nexon.com/");
        Assert.Equal((true, false), (model.IsSecure, model.IsInsecure));
        browser.Move("http://nxlogin.nexon.com/");
        Assert.Equal((false, true), (model.IsSecure, model.IsInsecure));
        browser.Move("about:blank");
        Assert.Equal((false, false), (model.IsSecure, model.IsInsecure));
    }

    [Fact]
    public void 로그인_유지를_끄면_체크하는_법을_알린다()
    {
        var browsers = new FakeBrowsers { CanKeepLogin = true, KeepsLogin = true };
        var browser = new FakeBrowser();
        var model = new AuctionModel(browsers);
        model.Attach(browser);
        browser.Move("https://nxlogin.nexon.com/auth/login");
        model.KeepsLogin = false;
        Assert.False(browsers.KeepsLogin);
        Assert.True(model.NeedsSignInTip);
    }

    [Fact]
    public void 보고_있는_캐릭터가_옥션을_쓸_수_있는지_알린다()
    {
        var model = new AuctionModel(new FakeBrowsers());
        Assert.False(model.HasCharacter);
        model.Character = new AuctionCharacter("시험하나", "크로아", 251);
        Assert.Equal(("시험하나 · 크로아 · Lv.251", false), (model.Character.Text, model.IsCharacterBlocked));
        model.Character = new AuctionCharacter("시험넷", "크로아", 199);
        Assert.True(model.IsCharacterBlocked);
        Assert.Equal("웹 옥션은 200레벨부터 쓸 수 있습니다", model.CharacterHint);
    }

    [Theory]
    [InlineData("https://nexon.com.example.org/a", "nexon.com.example.org"), InlineData("http://nexon.com/", "http://nexon.com")]
    [InlineData("https://nexon.com@example.org/", "example.org"), InlineData("https://nex\u043En.com/", "xn--nexn-75d.com")]
    public void 속이기_쉬운_주소도_실제_서버를_보인다(string address, string expected) => Assert.Equal(expected, AuctionModel.HostText(new Uri(address)));

    [Fact]
    public async Task 옥션을_열지_않았으면_저장된_폴더를_지운다()
    {
        var folder = Path.Combine(Path.GetDirectoryName(File)!, "WebView2");
        Directory.CreateDirectory(folder);
        await System.IO.File.WriteAllTextAsync(Path.Combine(folder, "Cookies"), "", Cancellation);
        var model = new AuctionModel(new WebView2Source(folder));
        await model.ClearCommand.ExecuteAsync(null);
        Assert.False(Directory.Exists(folder));
        await model.ClearCommand.ExecuteAsync(null);
        Assert.Equal("지웠습니다", model.ClearResult);
    }

    [AvaloniaFact]
    public void 화면이_브라우저를_붙여_옥션을_열고_띄우지_못하면_안내한다()
    {
        var browser = new FakeBrowser();
        var view = new AuctionView { DataContext = new AuctionModel(new FakeBrowsers(browser)) };
        var (place, failure) = (view.FindControl<Panel>("Browser")!, view.FindControl<StackPanel>("Failure")!);
        Assert.Equal([browser.View], place.Children);
        Assert.Equal([Home], browser.Opened);
        Assert.Equal((true, false), (place.IsVisible, failure.IsVisible));

        browser.Fail();
        Assert.Equal((false, true), (place.IsVisible, failure.IsVisible));
    }

    [AvaloniaFact]
    public void 연결하지_못하면_빈_웹뷰_대신_안내하고_다시_열리면_거둔다()
    {
        var browser = new FakeBrowser();
        var app = new TestApp(Open(), new MemoryKeyStore(), Server.Fixtures());
        var window = new MainWindow { DataContext = app.Main, Content = new AuctionModel(new FakeBrowsers(browser)) };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        Assert.True(browser.View.IsEffectivelyVisible);
        Assert.Null(Retry());

        browser.Reach(false);
        Dispatcher.UIThread.RunJobs();
        Assert.False(browser.View.IsEffectivelyVisible);
        Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(), text => text is { Text: "연결하지 못했습니다", IsEffectivelyVisible: true });
        Retry()!.Command!.Execute(null);
        Assert.Equal(1, browser.Reloads);

        browser.Reach(true);
        Dispatcher.UIThread.RunJobs();
        Assert.True(browser.View.IsEffectivelyVisible);
        Assert.Null(Retry());
        window.Close();

        Button? Retry() => window.GetVisualDescendants().OfType<Button>().SingleOrDefault(button => button is { Content: "다시 받기", IsEffectivelyVisible: true });
    }

    [AvaloniaFact]
    public void 로그인_유지를_껐는데_지우지_못했으면_설정에서_알린다()
    {
        var browsers = new FakeBrowsers { CanKeepLogin = true };
        var access = new ApiAccess(new MemoryKeyStore(), new MemoryUsageStore(), new AppSettings());
        var view = new SettingsView { DataContext = new SettingsModel(access, new AuctionModel(browsers), TestApp.NoUpdate()) };
        var window = new Window { Content = view };
        window.Show();
        var notice = view.FindControl<TextBlock>("LoginLeftover")!;
        Assert.False(notice.IsEffectivelyVisible);
        browsers.Leave(true);
        Assert.True(notice.IsEffectivelyVisible);
        browsers.Leave(false);
        Assert.False(notice.IsEffectivelyVisible);
        window.Close();
    }

    [Fact]
    public async Task 지우지_못하면_알린다()
    {
        var model = new AuctionModel(new FakeBrowsers());
        model.Attach(new FakeBrowser { IsBroken = true });
        await model.ClearCommand.ExecuteAsync(null);
        Assert.Equal("지우지 못했습니다", model.ClearResult);
    }
}
