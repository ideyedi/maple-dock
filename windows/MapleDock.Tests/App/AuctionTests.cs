using MapleDock.App.Auction;

namespace MapleDock.Tests.App;

public class AuctionTests : StoreTests
{
    private const string Home = "https://auction.maplestory.nexon.com/";

    [Fact]
    public async Task 지금_열린_서버를_보이고_처음으로_돌아간다()
    {
        var browser = new FakeBrowser();
        var model = new AuctionModel("unused");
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
        var model = new AuctionModel(folder);
        await model.ClearCommand.ExecuteAsync(null);
        Assert.False(Directory.Exists(folder));
        await model.ClearCommand.ExecuteAsync(null);
        Assert.Equal("지웠습니다", model.ClearResult);
    }

    [Fact]
    public async Task 지우지_못하면_알린다()
    {
        var model = new AuctionModel("unused");
        model.Attach(new FakeBrowser { IsBroken = true });
        await model.ClearCommand.ExecuteAsync(null);
        Assert.Equal("지우지 못했습니다", model.ClearResult);
    }

    private sealed class FakeBrowser : IAuctionBrowser
    {
        public event Action<Uri>? Moved;
        public List<string> Opened { get; } = [];
        public bool IsCleared { get; private set; }
        public bool IsBroken { get; init; }

        public void Move(string address) => Moved?.Invoke(new Uri(address));
        public void Open(Uri address) => Opened.Add(address.AbsoluteUri);
        public Task ClearDataAsync()
        {
            IsCleared = !IsBroken;
            return IsBroken ? Task.FromException(new InvalidOperationException()) : Task.CompletedTask;
        }
    }
}
