using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using MapleDock.App;
using MapleDock.App.Auction;
using MapleDock.App.Characters;
using MapleDock.App.Settings;
using MapleDock.App.Shared;
using MapleDock.App.Update;
using MapleDock.Core.OpenApi;
using MapleDock.Core.Storage;
using MapleDock.Core.Update;

[assembly: AvaloniaTestApplication(typeof(MapleDock.Tests.App.TestApplication))]

namespace MapleDock.Tests.App;

public static class TestApplication
{
    public static AppBuilder BuildAvaloniaApp()
    {
        // 화면을 그림으로 떠 볼 때만 실제로 그린다(ScreenCaptures).
        var draws = Environment.GetEnvironmentVariable("MAPLEDOCK_SHOTS") is { Length: > 0 };
        var images = Environment.GetEnvironmentVariable("MAPLEDOCK_SHOT_IMAGES");
        RemoteImage.Client = RemoteImage.CreateClient(draws && images is { Length: > 0 } ? new SavedImages(images) : new NoNetwork());
        var builder = AppBuilder.Configure<MapleDock.App.App>();
        if (draws) builder = builder.UseSkia();
        return builder.UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = !draws });
    }
}

internal sealed class NoNetwork : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
        Task.FromException<HttpResponseMessage>(new HttpRequestException());
}

/// <summary>주소의 경로와 같은 자리에 받아 둔 그림을 준다.</summary>
internal sealed class SavedImages(string folder) : HttpMessageHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
        new() { Content = new ByteArrayContent(await File.ReadAllBytesAsync(Path.Combine(folder, request.RequestUri!.AbsolutePath.TrimStart('/')), cancellationToken)) };
}

internal sealed class MemoryKeyStore(string? key = null) : IApiKeyStore
{
    private ApiKey? saved = key is null ? null : ApiKey.Parse(key);

    /// <summary>true 면 읽기와 쓰기가 모두 실패한다.</summary>
    public bool IsBroken { get; set; }

    /// <summary>키를 쓰기 바로 전에 부른다.</summary>
    public Action? Saving { get; set; }

    public Task SaveAsync(ApiKey key) => Do(() =>
    {
        Saving?.Invoke();
        saved = key;
    });
    public async Task<ApiKey?> LoadAsync()
    {
        await Do(() => { });
        return saved;
    }
    public Task DeleteAsync() => Do(() => saved = null);

    private Task Do(Action action)
    {
        if (IsBroken) return Task.FromException(new IOException());
        action();
        return Task.CompletedTask;
    }
}

/// <summary>페이지를 띄우지 않고 무엇을 시켰는지만 적는다.</summary>
internal sealed class FakeBrowser : IAuctionBrowser
{
    public event Action<Uri>? Moved;
    public event Action<bool>? UnreachableChanged;
    public event Action<Exception>? Failed;

    public Control View => field ??= new Panel();
    public List<string> Opened { get; } = [];
    public int Reloads { get; private set; }
    public bool IsCleared { get; private set; }
    public bool IsBroken { get; init; }

    public void Move(string address) => Moved?.Invoke(new Uri(address));
    public void Reach(bool succeeds) => UnreachableChanged?.Invoke(!succeeds);
    public void Fail() => Failed?.Invoke(new InvalidOperationException());
    public void Open(Uri address) => Opened.Add(address.AbsoluteUri);
    public void Back() { }
    public void Reload() => Reloads++;
    public Task ClearDataAsync()
    {
        IsCleared = !IsBroken;
        return IsBroken ? Task.FromException(new InvalidOperationException()) : Task.CompletedTask;
    }
}

internal sealed class FakeBrowsers(FakeBrowser? browser = null) : IAuctionBrowserSource
{
    public bool CanKeepLogin { get; init; }
    public bool KeepsLogin { get; set; }
    public event Action<bool>? LeftoverChanged;
    public void Leave(bool leftover) => LeftoverChanged?.Invoke(leftover);
    public IAuctionBrowser Create() => browser ?? new FakeBrowser();
    public Task ClearDataAsync() => Task.CompletedTask;
}

/// <summary>가짜 키와 가짜 서버로 조립한 앱.</summary>
internal sealed class TestApp
{
    public TestApp(SnapshotStore store, MemoryKeyStore keys, StubTransport server, AppSettings? settings = null, UpdateModel? update = null, ErrorNotice? errors = null, StubTransport? lookup = null)
    {
        Access = new ApiAccess(keys, new MemoryUsageStore(), settings ?? new AppSettings(), (key, limiter) => new OpenApiClient(key, limiter, server) { RetryWaits = [TimeSpan.Zero, TimeSpan.Zero] },
            lookup is null ? null : () => new OpenApiClient(new Uri("https://lookup.test/"), store.NameOfAsync, lookup));
        Library = new CharacterLibrary(Access, store);
        Main = new MainModel(Access, store, Library, settings ?? new AppSettings(), new AuctionModel(new FakeBrowsers()),
            update ?? NoUpdate(), errors: errors);
        Access.Apply(new CallLimits(1000, 1000));
    }

    public static UpdateModel NoUpdate() => new(new Version(1, 0, 0), new AppSettings(), () => Task.FromResult<AppRelease?>(null));

    public ApiAccess Access { get; }
    public CharacterLibrary Library { get; }
    public MainModel Main { get; }

    public IEnumerable<string> Names => Main.Items.Select(item => item.Character.Name);

    public CharacterItem Row(string name) => Main.Items.Single(item => item.Character.Name == name);

    public SidebarItem PageRow(Destination destination) => Main.Pages.Single(item => item.Destination == destination);
}

/// <summary>키 없이 볼 때 거치는 우리 서버. 닉네임으로 찾으면 봉한 ocid 를 주고, 봉하지 않은 것과 표에 없는 것은 거절한다.</summary>
internal static class LookupServer
{
    public static StubTransport Fixtures() => new(Answer);

    public static (int, string) Answer(Uri address)
    {
        var path = address.AbsolutePath["/nexon/".Length..];
        if (!KeylessLookup.Queries.ContainsKey(path)) return (404, Error("LOOKUP_NOT_ALLOWED", "내 API 키가 있어야 볼 수 있습니다."));
        if (path == "id") return (200, $$"""{"ocid": "{{Sealed(address.Query("character_name")!)}}" }""");
        var nexon = new Uri($"https://nexon.test/v1/{path}");
        if (path.StartsWith("notice", StringComparison.Ordinal)) return (200, ScreenCaptures.Sample(nexon)!);
        var ocid = address.Query("ocid")!;
        if (!ocid.StartsWith("sealed.1.", StringComparison.Ordinal)) return (400, Error("LOOKUP_OUTDATED", "캐릭터를 다시 찾아야 합니다."));
        if (path != "character/basic") return ScreenCaptures.Sample(nexon) is { } sample ? (200, sample) : Server.Answer(nexon);
        var name = System.Text.Encoding.UTF8.GetString(Convert.FromHexString(ocid["sealed.1.".Length..]));
        // 계정의 캐릭터를 닉네임으로 찾은 것이다. 넥슨이 주는 것과 같아야 한다.
        if (name == "시험하나") return Server.Answer(new Uri("https://nexon.test/v1/character/basic?ocid=ocid-1"));
        var basic = System.Text.Json.Nodes.JsonNode.Parse(Stub.FixtureText("basic"))!;
        basic["character_name"] = name;
        return (200, basic.ToJsonString());
    }

    public static string Sealed(string name) => "sealed.1." + Convert.ToHexString(System.Text.Encoding.UTF8.GetBytes(name));

    public static string Error(string name, string message) => $$"""{"error":{"name":"{{name}}","message":"{{message}}" } }""";
}

internal static class Server
{
    /// <summary>시험 자료로 답한다. 닉네임으로 찾으면 언제나 `ocid-9` 다.</summary>
    public static StubTransport Fixtures() => new(Answer);

    /// <summary>시험 자료에 없는 탭은 화면을 뜰 때 쓰는 지어낸 값으로 답한다.</summary>
    public static (int, string) AnswerAll(Uri address) =>
        address.Resource() is not ("basic" or "stat" or "item-equipment") && ScreenCaptures.Sample(address) is { } body ? (200, body) : Answer(address);

    public static (int, string) Answer(Uri address) => (200, address.AbsolutePath.Split("v1/")[1] switch
    {
        "character/list" => """
            {"account_list":[{"account_id":"account","character_list":[
              {"ocid":"ocid-1","character_name":"시험하나","world_name":"크로아","character_class":"비숍","character_level":251},
              {"ocid":"ocid-2","character_name":"시험둘","world_name":"스카니아","character_class":"은월","character_level":250},
              {"ocid":"ocid-3","character_name":"시험셋","world_name":"스카니아","character_class":"아란","character_level":250}]}]}
            """,
        "id" => """{"ocid":"ocid-9"}""",
        "ouid" => """{"ouid":"account"}""",
        "notice-event" => """{"event_notice":[]}""",
        "notice-update" => """{"update_notice":[]}""",
        "notice" => """{"notice":[]}""",
        // 강화 이력은 없는 것으로 답한다.
        var history when history.StartsWith("history/", StringComparison.Ordinal) => $$"""{"count":0,"next_cursor":null,"{{history["history/".Length..]}}_history":[]}""",
        // 기본 정보는 목록의 그 캐릭터 것으로 답한다. 목록의 이름·레벨이 받은 값을 따라가기 때문이다.
        "character/basic" when Listed.TryGetValue(address.Query("ocid") ?? "", out var listed) => Basic(listed),
        var path => Stub.FixtureText(path["character/".Length..]),
    });

    private static readonly Dictionary<string, (string Name, string World, string Job, int Level)> Listed = new()
    {
        ["ocid-1"] = ("시험하나", "크로아", "비숍", 251),
        ["ocid-2"] = ("시험둘", "스카니아", "은월", 250),
        ["ocid-3"] = ("시험셋", "스카니아", "아란", 250),
    };

    private static string Basic((string Name, string World, string Job, int Level) listed)
    {
        var basic = System.Text.Json.Nodes.JsonNode.Parse(Stub.FixtureText("basic"))!;
        basic["character_name"] = listed.Name;
        basic["world_name"] = listed.World;
        basic["character_class"] = listed.Job;
        basic["character_level"] = listed.Level;
        return basic.ToJsonString();
    }
}
