using System.Runtime.Versioning;

namespace MapleDock.App.Auction.WebKit;

/// <summary>로그인이 사라지지 않게 넥슨 세션 쿠키를 키체인에 보관한다.</summary>
[SupportedOSPlatform("macos")]
internal sealed class WebKitSource(string appId) : IAuctionBrowserSource
{
    private readonly Lazy<WebKitLibrary> library = new(() => new WebKitLibrary($"{appId}.auction-session"));

    public bool CanKeepLogin => true;

    public bool KeepsLogin
    {
        get => library.Value.KeepsLogin;
        set => library.Value.KeepsLogin = value;
    }

    public IAuctionBrowser Create() => new WebKitHost(library.Value);

    public Task ClearDataAsync() => library.Value.ClearAsync();
}
