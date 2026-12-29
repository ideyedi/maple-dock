using System.Runtime.Versioning;

namespace MapleDock.App.Auction;

/// <param name="dataFolder">로그인 상태가 남는 폴더. 정하지 않으면 실행 파일 옆에 생긴다.</param>
internal sealed class WebView2Source(string dataFolder) : IAuctionBrowserSource
{
    /// <summary>넥슨 로그인 화면에서 "로그인 상태 유지"를 체크해야 남는다.</summary>
    public bool CanKeepLogin => false;

    public bool KeepsLogin { get => false; set { } }

    public event Action<bool>? LeftoverChanged { add { } remove { } }

    [SupportedOSPlatform("windows")]
    public IAuctionBrowser Create() => new WebViewHost(dataFolder);

    /// <summary>옥션을 열지 않았으면 폴더를 쓰는 프로그램이 없다.</summary>
    public async Task ClearDataAsync()
    {
        if (Directory.Exists(dataFolder)) await Task.Run(() => Directory.Delete(dataFolder, recursive: true));
    }
}
