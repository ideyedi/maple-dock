namespace MapleDock.WindowsTests;

public class WebViewHostTests(BrowserFixture browser) : IClassFixture<BrowserFixture>
{
    [Fact]
    public async Task 팝업이_원래_창에_결과를_돌려주고_스크립트를_넣지_않는다()
    {
        Assert.Equal("?message=from-popup&injected=undefined", await browser.Open("opener"));
        Assert.Equal(BrowserFixture.Root + "opener", browser.Address?.AbsoluteUri);
    }

    [Fact]
    public async Task 로그인을_지우면_쿠키와_저장된_값이_없어진다()
    {
        Assert.Equal("?saved", await browser.Open("login"));
        Assert.Equal("?cookie=login=yes&storage=yes", await browser.Open("state"));
        await browser.Clear();
        Assert.Equal("?cookie=&storage=undefined", await browser.Open("state"));
    }

    [Fact]
    public async Task 브라우저가_죽으면_보던_페이지로_되살아난다()
    {
        Assert.Equal("?saved", await browser.Open("login"));
        // 죽은 뒤에는 새로 만든 브라우저가 같은 페이지를 다시 연다.
        Assert.Equal("?saved", await browser.Crash());
        Assert.Equal("?cookie=login=yes&storage=yes", await browser.Open("state"));
        await browser.Clear();
    }
}
