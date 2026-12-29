using System.Runtime.Versioning;
using Avalonia.Controls;
using Avalonia.Platform;

namespace MapleDock.App.Auction.WebKit;

/// <summary>웹페이지를 띄우기만 한다. 스크립트 주입, 자동 입력, UA 변경, 응답 수집은 하지 않는다.</summary>
[SupportedOSPlatform("macos")]
internal sealed class WebKitHost(WebKitLibrary library) : NativeControlHost, IAuctionBrowser
{
    public Control View => this;

    public event Action<Uri>? Moved
    {
        add => library.Moved += value;
        remove => library.Moved -= value;
    }

    public event Action<bool>? UnreachableChanged
    {
        add => library.UnreachableChanged += value;
        remove => library.UnreachableChanged -= value;
    }

    /// <summary>웹킷은 운영체제에 들어 있어 띄우지 못하는 일이 없다.</summary>
    public event Action<Exception>? Failed { add { } remove { } }

    public void Open(Uri address) => WebKitLibrary.Open(address.AbsoluteUri);

    public void Back() => WebKitLibrary.Back();

    public void Reload() => WebKitLibrary.Reload();

    public Task ClearDataAsync() => library.ClearAsync();

    protected override IPlatformHandle CreateNativeControlCore(IPlatformHandle parent) => new PlatformHandle(WebKitLibrary.View(), "NSView");

    // 라이브러리가 갖고 있는 뷰라 떼어 내기만 한다. 다시 붙이면 보던 페이지가 그대로다.
    protected override void DestroyNativeControlCore(IPlatformHandle control) { }
}
