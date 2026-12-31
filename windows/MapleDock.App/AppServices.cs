using System.Reflection;
using MapleDock.App.Auction;
using MapleDock.App.Characters;
using MapleDock.App.Enhancement;
using MapleDock.App.Growth;
using MapleDock.App.Platform;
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

    /// <summary>키 없이 볼 때 거치는 서버를 다른 곳으로 돌리는 환경 변수. 가짜 서버로 화면을 볼 때 쓴다.</summary>
    public const string LookupVariable = "MAPLEDOCK_LOOKUP";

    /// <summary>키 없이 볼 때 거치는 우리 서버. 주소는 리포에 두지 않고 묶을 때 넣는다(MapleDock.App.csproj 의 MapleDockLookup). 없으면 내 키로만 본다.</summary>
    private static Uri? LookupServer => KeylessLookup.ParseServer(Environment.GetEnvironmentVariable(LookupVariable))
        ?? KeylessLookup.ParseServer(typeof(AppServices).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().FirstOrDefault(item => item.Key == "Lookup")?.Value);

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
    public static object OpenMain(IPlatform platform)
    {
        var folder = Folder;
        var file = Path.Combine(folder, "snapshots.sqlite");
        try
        {
            var settings = AppSettings.Load(Path.Combine(folder, "settings.json"));
            var store = new SnapshotStore(file);
            var access = new ApiAccess(
                platform.CreateKeyStore(folder), new FileCallUsageStore(Path.Combine(folder, "usage.json")), settings,
                connectKeyless: LookupServer is { } server ? () => new OpenApiClient(server, store.NameOfAsync) : null);
            var version = typeof(AppServices).Assembly.GetName().Version!;
            var update = new UpdateModel(new Version(version.Major, version.Minor, version.Build), settings, new ReleaseChecker(platform.ReleaseAssetPrefix).LatestAsync);
            return new MainModel(
                access,
                store,
                new CharacterLibrary(access, store),
                settings,
                new AuctionModel(platform.CreateBrowserSource(folder)),
                update,
                new BackfillRunner(access, store),
                new EnhancementModel(access, store, settings),
                new ErrorNotice(Errors));
        }
        catch (Exception error) when (error is SqliteException or IOException or UnauthorizedAccessException)
        {
            return CannotOpen(error, file);
        }
    }

    /// <summary>11 은 내용이 깨진 파일, 26 은 앞부분이 깨져 SQLite 파일로 보이지 않는 파일이다. 공간을 비워도 열리지 않는다.</summary>
    internal static Guide CannotOpen(Exception error, string file) => error is SqliteException { SqliteErrorCode: 11 or 26 }
        ? new("기록 파일이 깨져 열지 못했습니다", $"파일은 그대로 두었습니다.\n{file}")
        : new("저장소를 열지 못했습니다", "디스크 공간을 확인하고 앱을 다시 켜 주세요.");
}
