using System.Runtime.Versioning;
using MapleDock.App.Auction;
using MapleDock.App.KeyStore;
using MapleDock.Core.OpenApi;

namespace MapleDock.App.Platform;

[SupportedOSPlatform("windows")]
internal sealed class WindowsPlatform : IPlatform
{
    public string ReleaseAssetPrefix => "MapleDock-win";

    public string FolderName => "MapleDock";

    public ISingleInstance ClaimInstance(string name, string folder) => new WindowsSingleInstance(name);

    public IApiKeyStore CreateKeyStore(string folder) => new DpapiKeyStore(Path.Combine(folder, "key.bin"));

    public IAuctionBrowserSource CreateBrowserSource(string folder) => new WebView2Source(Path.Combine(folder, "WebView2"));
}
