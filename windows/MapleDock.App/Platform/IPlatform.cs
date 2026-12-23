using MapleDock.App.Auction;
using MapleDock.Core.OpenApi;

namespace MapleDock.App.Platform;

/// <summary>운영체제마다 다른 것을 만든다. 어느 운영체제인지는 `AppPlatform` 만 가린다.</summary>
internal interface IPlatform
{
    /// <summary>릴리스에 붙은 파일 가운데 이 운영체제용의 이름 앞부분.</summary>
    string ReleaseAssetPrefix { get; }

    /// <summary>사용자별 앱 자료 자리에 만드는 폴더의 이름.</summary>
    string FolderName { get; }

    /// <param name="name">자료 폴더마다 다른 이름. 같은 것끼리 하나만 뜬다.</param>
    /// <param name="folder">앱의 자료 폴더.</param>
    ISingleInstance ClaimInstance(string name, string folder);

    /// <param name="folder">앱의 자료 폴더.</param>
    IApiKeyStore CreateKeyStore(string folder);

    /// <param name="folder">앱의 자료 폴더.</param>
    IAuctionBrowserSource CreateBrowserSource(string folder);
}

internal static class AppPlatform
{
    /// <summary>지원하지 않는 운영체제면 null.</summary>
    public static IPlatform? Current { get; } = 
        OperatingSystem.IsWindows() ? new WindowsPlatform()
        : OperatingSystem.IsMacOS() ? new MacPlatform()
        : null;
}
