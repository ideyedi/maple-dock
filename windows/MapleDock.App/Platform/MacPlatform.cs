using System.Runtime.Versioning;
using MapleDock.App.Auction;
using MapleDock.App.Auction.WebKit;
using MapleDock.App.KeyStore;
using MapleDock.Core.OpenApi;

namespace MapleDock.App.Platform;

[SupportedOSPlatform("macos")]
internal sealed class MacPlatform : IPlatform
{
    public string ReleaseAssetPrefix => "MapleDock-mac";

    // SwiftUI 앱의 `MapleDock` 폴더와 겹치지 않게 한다. 번들 ID 가 같으면 두 앱의 샌드박스 폴더도 같다.
    public string FolderName => "MapleDock-avalonia";

    public ISingleInstance ClaimInstance(string name, string folder) => new MacSingleInstance(Path.Combine(folder, "instance.lock"));

    public IApiKeyStore CreateKeyStore(string folder) => new SecurityToolKeyStore(AppIdentity.Id);

    public IAuctionBrowserSource CreateBrowserSource(string folder) => new WebKitSource(AppIdentity.Id);
}
