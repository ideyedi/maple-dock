using System.Runtime.Versioning;

namespace MapleDock.App.Auction.WebKit;

/// <summary>로그인이 사라지지 않게 넥슨 세션 쿠키를 키체인에 보관한다.</summary>
[SupportedOSPlatform("macos")]
internal sealed class WebKitSource : IAuctionBrowserSource
{
    private readonly Lazy<WebKitLibrary> library;

    public WebKitSource(string appId) => library = new(() =>
    {
        var created = new WebKitLibrary($"{appId}.auction-session");
        created.LeftoverChanged += value => LeftoverChanged?.Invoke(value);
        return created;
    });

    public event Action<bool>? LeftoverChanged;

    public bool CanKeepLogin => true;

    public bool KeepsLogin
    {
        get => library.Value.KeepsLogin;
        set => library.Value.KeepsLogin = value;
    }

    public IAuctionBrowser Create() => new WebKitHost(library.Value);

    public Task ClearDataAsync() => library.Value.ClearAsync();
}
