using System.Runtime.Versioning;
using MapleDock.App.Auction;
using MapleDock.App.Characters;
using MapleDock.App.Enhancement;
using MapleDock.App.Growth;
using MapleDock.App.KeyStore;
using MapleDock.App.Settings;
using MapleDock.App.Shared;
using MapleDock.App.Update;
using MapleDock.Core.OpenApi;
using MapleDock.Core.Storage;
using MapleDock.Core.Update;
using Microsoft.Data.Sqlite;

namespace MapleDock.App;

/// <summary>앱이 떠 있는 동안 함께 쓰는 것들을 한곳에서 만든다.</summary>
internal static class AppServices
{
    /// <summary>설정·기록·오류 기록이 놓이는 곳.</summary>
    public static string Folder { get; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MapleDock");

    /// <summary>저장소를 열지 못하면 안내만 보인다.</summary>
    [SupportedOSPlatform("windows")]
    public static object OpenMain()
    {
        var folder = Folder;
        try
        {
            var settings = AppSettings.Load(Path.Combine(folder, "settings.json"));
            var access = new ApiAccess(new DpapiKeyStore(Path.Combine(folder, "key.bin")), new FileCallUsageStore(Path.Combine(folder, "usage.json")), settings);
            var store = new SnapshotStore(Path.Combine(folder, "snapshots.sqlite"));
            var version = typeof(AppServices).Assembly.GetName().Version!;
            var update = new UpdateModel(new Version(version.Major, version.Minor, version.Build), settings, new ReleaseChecker("MapleDock-win").LatestAsync);
            return new MainModel(
                access,
                store,
                new CharacterLibrary(access, store),
                settings,
                new AuctionModel(Path.Combine(folder, "WebView2")),
                update,
                new BackfillRunner(access, store),
                new EnhancementModel(access, store));
        }
        catch (Exception error) when (error is SqliteException or IOException or UnauthorizedAccessException)
        {
            return new Guide("저장소를 열지 못했습니다", "디스크 공간을 확인하고 앱을 다시 켜 주세요.");
        }
    }
}
