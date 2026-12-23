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
    /// <summary>자료 폴더를 다른 곳으로 돌리는 환경 변수. 쓰던 자료를 건드리지 않고 새 빌드를 띄워 볼 때 쓴다.</summary>
    public const string FolderVariable = "MAPLEDOCK_DATA";

    private static readonly string? Overridden = ReadOverride(Environment.GetEnvironmentVariable(FolderVariable));

    /// <summary>설정·기록·오류 기록이 놓이는 곳.</summary>
    public static string Folder { get; } = Overridden
        ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MapleDock");

    /// <summary>잡지 못한 오류를 적는 곳. 켜자마자 쓰이고, 화면은 여기에 기록이 생겼는지를 본다.</summary>
    public static ErrorLog Errors { get; } = new(Path.Combine(Folder, "error.log"));

    /// <summary>같은 자료 폴더를 쓰는 앱끼리 하나만 뜨게 하는 이름.</summary>
    public static string InstanceName { get; } = InstanceNameFor(Overridden);

    /// <summary>절대 경로일 때만 받는다. 상대 경로는 켠 자리에 따라 달라져 자료가 흩어진다.</summary>
    internal static string? ReadOverride(string? value) =>
        !string.IsNullOrWhiteSpace(value) && Path.IsPathFullyQualified(value) ? Path.GetFullPath(value) : null;

    internal static string InstanceNameFor(string? overridden) => overridden is null
        ? "MapleDock"
        : "MapleDock-" + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes(overridden.TrimEnd(Path.DirectorySeparatorChar).ToUpperInvariant())))[..16];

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
                new EnhancementModel(access, store),
                new ErrorNotice(Errors));
        }
        catch (Exception error) when (error is SqliteException or IOException or UnauthorizedAccessException)
        {
            return new Guide("저장소를 열지 못했습니다", "디스크 공간을 확인하고 앱을 다시 켜 주세요.");
        }
    }
}
