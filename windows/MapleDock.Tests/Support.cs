using System.Collections.Concurrent;
using System.Text;
using MapleDock.Core.OpenApi;
using MapleDock.Core.Sync;
using MapleDock.Core.Models;
using MapleDock.Core.Storage;

namespace MapleDock.Tests;

/// <summary>주소를 보고 응답을 정하는 가짜 서버.</summary>
internal sealed class StubTransport(Func<Uri, (int Status, string Body)> reply) : IHttpTransport
{
    public StubTransport(int status, string body) : this(_ => (status, body)) { }

    private int fromApp;

    /// <summary>앱의 머리글을 붙인 요청의 수.</summary>
    public int FromApp => fromApp;

    /// <summary>중간에서 받아 둔 답이라고 알릴 시간.</summary>
    public TimeSpan Age { get; set; }

    public ConcurrentQueue<(Uri Address, string? Key)> Requests { get; } = [];

    public async Task<HttpReply> SendAsync(HttpRequestMessage request, CancellationToken cancellation)
    {
        Requests.Enqueue((request.RequestUri!, request.Headers.TryGetValues("x-nxopen-api-key", out var keys) ? keys.Single() : null));
        // 답을 붙잡아 두는 시험이 있다. 화면 스레드에서 불러도 막지 않게 늘 다른 스레드에서 답한다.
        await Task.CompletedTask.ConfigureAwait(ConfigureAwaitOptions.ForceYielding);
        if (request.Headers.Contains(KeylessLookup.AppHeader)) Interlocked.Increment(ref fromApp);
        var (status, body) = reply(request.RequestUri!);
        return new(status, Encoding.UTF8.GetBytes(body), Age);
    }
}

internal sealed class MemoryUsageStore : ICallUsageStore
{
    private DailyUsage? usage;

    public DailyUsage? Load() => usage;
    public void Save(DailyUsage usage) => this.usage = usage;
}

/// <summary>테스트마다 새 폴더를 쓰고 끝나면 지운다.</summary>
public abstract class StoreTests : IDisposable
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), $"MapleDock-{Guid.NewGuid()}");
    private readonly List<SnapshotStore> stores = [];

    protected string File => Path.Combine(directory, "new", "snapshots.sqlite");

    protected static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    protected SnapshotStore Open()
    {
        var store = new SnapshotStore(File);
        stores.Add(store);
        return store;
    }

    internal static SnapshotLoader Loader(StubTransport transport, SnapshotStore store, int perDay = 100) =>
        new(Stub.Client(transport, perDay), store);

    public void Dispose()
    {
        foreach (var store in stores) store.Dispose();
        if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
        GC.SuppressFinalize(this);
    }
}

internal static class Stub
{
    public static OpenApiClient Client(StubTransport transport, int perDay = 100) => new(
        ApiKey.Parse("dummy-key")!,
        new CallLimiter(new CallLimits(perSecond: 1000, perDay), new MemoryUsageStore()) { Cooldown = TimeSpan.Zero },
        transport)
    {
        // 기다리지 않고 다시 부른다.
        RetryWaits = [TimeSpan.Zero, TimeSpan.Zero],
    };

    public static byte[] Fixture(string name) =>
        System.IO.File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", $"{name}.json"));

    public static string FixtureText(string name) => Encoding.UTF8.GetString(Fixture(name));

    public static byte[] Utf8(string text) => Encoding.UTF8.GetBytes(text);

    public static string Error(string code) => $@"{{""error"":{{""name"":""{code}"",""message"":""-""}}}}";

    public static GameDate Day(string text) => GameDate.Parse(text)!.Value;

    /// <summary>주소에서 값 하나를 꺼낸다. 없으면 null.</summary>
    public static string? Query(this Uri address, string name) => address.Query.TrimStart('?').Split('&')
        .Select(item => item.Split('=', 2)).Where(item => item[0] == name).Select(item => Uri.UnescapeDataString(item[1])).FirstOrDefault();

    public static string Resource(this Uri address) => address.Segments[^1];
}

/// <summary>부른 자리에서 바로 받는다. 기본 Progress 는 나중에 다른 스레드에서 알려 순서를 볼 수 없다.</summary>
internal sealed class Recorder<T> : IProgress<T>
{
    public List<T> Values { get; } = [];
    public void Report(T value) => Values.Add(value);
}
