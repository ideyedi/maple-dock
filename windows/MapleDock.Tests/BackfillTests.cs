using System.Runtime.CompilerServices;
using MapleDock.Core.Sync;
using MapleDock.Core.Models;
using MapleDock.Core.OpenApi;
using MapleDock.Core.Storage;

namespace MapleDock.Tests;

public class BackfillTests : StoreTests
{
    private static readonly GameDate First = Stub.Day("2026-12-19");
    private static readonly GameDate Last = Stub.Day("2026-12-21");

    private static readonly DailyRecord Full = new(Last, 270, 12.5, 1000, 2);

    private static (int, string) Body(Uri address) => (200, address.Resource() switch
    {
        "basic" => """{"character_level":270,"character_exp_rate":"12.500"}""",
        "stat" => """{"final_stat":[{"stat_name":"전투력","stat_value":"1000"}]}""",
        _ => """{"preset_no":2,"item_equipment":[]}""",
    });

    [Fact]
    public async Task 최근_날짜부터_채우고_다시_부르지_않는다()
    {
        var store = Open();
        var server = new StubTransport(Body);
        var loader = Loader(server, store);
        await loader.LoadRecordAsync(CharacterResource.Stat, "a", Last, cancellation: Cancellation);
        var plan = await store.BackfillPlanAsync("a", First, Last);
        Assert.Equal([Last, Last.AddDays(-1), First], plan.Days);
        Assert.Equal(8, plan.CallCount);

        await loader.BackfillAsync(plan, "a", cancellation: Cancellation);
        Assert.Equal(
            Enumerable.Repeat("2026-12-21", 3).Concat(Enumerable.Repeat("2026-12-20", 3)).Concat(Enumerable.Repeat("2026-12-19", 3)),
            server.Requests.Select(request => request.Address.Query("date")));
        Assert.Empty((await store.BackfillPlanAsync("a", First, Last)).Days);
        Assert.Equal([First, Last.AddDays(-1), Last], (await store.HistoryAsync("a", First)).Select(record => record.Date));
        Assert.Equal([Full], await store.HistoryAsync("a", Last));
    }

    [Fact]
    public async Task 잠깐의_오류_한_번에는_멈추지_않는다()
    {
        var store = Open();
        var failed = false;
        var server = new StubTransport(address =>
        {
            if (failed || address.Query("date") != "2026-12-20") return Body(address);
            failed = true;
            throw new HttpRequestException();
        });
        var plan = await store.BackfillPlanAsync("a", First, Last);
        await Loader(server, store).BackfillAsync(plan, "a", today: Last, cancellation: Cancellation);
        Assert.Empty((await store.BackfillPlanAsync("a", First, Last)).Days);
        Assert.Equal(10, server.Requests.Count);
    }

    [Theory]
    [InlineData("OPENAPI00004"), InlineData("OPENAPI00009")]
    public async Task 기록이_없는_날은_건너뛰고_계속한다(string code)
    {
        var store = Open();
        var server = new StubTransport(address => address.Query("date") == "2026-12-20"
            ? (400, Stub.Error(code))
            : Body(address));
        var progress = new Recorder<BackfillProgress>();
        var plan = await store.BackfillPlanAsync("a", First, Last);
        await Loader(server, store).BackfillAsync(plan, "a", progress, today: Last, Cancellation);
        Assert.Equal(new BackfillProgress(Finished: 3, Skipped: 1), progress.Values[^1]);
        Assert.Equal(7, server.Requests.Count);
        Assert.Equal([First, Last], (await store.HistoryAsync("a", First)).Select(record => record.Date));

        // 갓 지난 날은 나중에 나올 수 있어 다시 부르고, 일주일이 지나면 없는 날로 본다.
        Assert.Equal([Stub.Day("2026-12-20")], (await store.BackfillPlanAsync("a", First, Last)).Days);
        await Loader(server, store).BackfillAsync(plan, "a", today: Last.AddDays(30), cancellation: Cancellation);
        Assert.Empty((await store.BackfillPlanAsync("a", First, Last, Last.AddDays(30))).Days);
    }

    [Fact]
    public async Task 한도에_걸리면_멈추고_남은_날부터_이어진다()
    {
        var store = Open();
        var plan = await store.BackfillPlanAsync("a", First, Last);
        var error = await Assert.ThrowsAsync<OpenApiException>(
            () => Loader(new StubTransport(Body), store, perDay: 4).BackfillAsync(plan, "a", cancellation: Cancellation));
        Assert.Equal(OpenApiFailure.DailyLimitReached, error.Failure);
        var rest = await store.BackfillPlanAsync("a", First, Last);
        Assert.Equal([Last.AddDays(-1), First], rest.Days);
        Assert.Equal(5, rest.CallCount);
    }

    [Fact]
    public async Task 이미_취소했으면_한_건도_부르지_않는다()
    {
        var store = Open();
        var server = new StubTransport(Body);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Loader(server, store)
            .LoadRecordAsync(CharacterResource.Stat, "a", Last, cancellation: new CancellationToken(canceled: true)));
        await Task.Delay(50, Cancellation);
        Assert.Empty(server.Requests);
    }

    [Fact]
    public async Task 멈춘_뒤에_받던_것이_실패해도_처리하지_못한_오류로_남지_않는다()
    {
        var reason = Guid.NewGuid().ToString();
        var unobserved = 0;
        // 다른 시험의 오류도 여기로 온다.
        void Count(object? sender, UnobservedTaskExceptionEventArgs e)
        {
            if (e.Exception.ToString().Contains(reason)) Interlocked.Increment(ref unobserved);
        }
        TaskScheduler.UnobservedTaskException += Count;
        try
        {
            await StopThenFail(Open(), reason);
            for (var round = 0; round < 20 && Volatile.Read(ref unobserved) == 0; round++)
            {
                await Task.Delay(10, Cancellation);
                GC.Collect();
                GC.WaitForPendingFinalizers();
            }
            Assert.Equal(0, Volatile.Read(ref unobserved));
        }
        finally
        {
            TaskScheduler.UnobservedTaskException -= Count;
        }
    }

    /// <summary>따로 두어야 끝난 뒤에 받던 Task 를 붙잡은 것이 없다.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async Task StopThenFail(SnapshotStore store, string reason)
    {
        using var asked = new SemaphoreSlim(0);
        using var release = new ManualResetEventSlim();
        using var stop = new CancellationTokenSource();
        var loader = Loader(new StubTransport(_ =>
        {
            asked.Release();
            release.Wait(Cancellation);
            throw new InvalidOperationException(reason);
        }), store);
        var loading = loader.LoadRecordAsync(CharacterResource.Stat, "a", Last, cancellation: stop.Token);
        await asked.WaitAsync(Cancellation);
        await stop.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => loading);
        release.Set();
        await Task.Delay(100, Cancellation);
    }

    [Fact]
    public async Task 수집하다_키를_버리면_멈추고_받던_것은_저장하지_않는다()
    {
        var store = Open();
        OpenApiClient? client = null;
        var server = new StubTransport(address =>
        {
            if (address.Resource() == "stat") client!.Revoke();
            return Body(address);
        });
        client = Stub.Client(server);
        var plan = await store.BackfillPlanAsync("a", First, Last);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new SnapshotLoader(client, store).BackfillAsync(plan, "a", cancellation: Cancellation));
        Assert.Equal(2, server.Requests.Count);
        Assert.Equal(plan.CallCount - 1, (await store.BackfillPlanAsync("a", First, Last)).CallCount);
    }

    [Fact]
    public async Task 요약은_원본에서_다시_만들_수_있다()
    {
        var store = Open();
        await Loader(new StubTransport(Body), store).BackfillAsync(await store.BackfillPlanAsync("a", Last, Last), "a", cancellation: Cancellation);
        using (var old = new SqliteDatabase(File))
        {
            old.Execute("DELETE FROM daily");
            old.Execute("PRAGMA user_version = 0");
        }
        Assert.Equal([Full], await Open().HistoryAsync("a", Last));
    }

    [Fact]
    public async Task 비어_온_값은_오류가_아니라_null()
    {
        var store = Open();
        var server = new StubTransport(address => (200, address.Resource() == "basic"
            ? """{"character_level":null,"character_exp_rate":null}"""
            : """{"final_stat":null,"preset_no":null}"""));
        await Loader(server, store).BackfillAsync(await store.BackfillPlanAsync("a", Last, Last), "a", cancellation: Cancellation);
        Assert.Equal([new DailyRecord(Last, null, null, null, null)], await store.HistoryAsync("a", Last));
    }

    [Fact]
    public async Task 시작일이_끝보다_늦으면_채울_것이_없다() =>
        Assert.Empty((await Open().BackfillPlanAsync("a", Last, First)).Days);

    [Fact]
    public async Task 없는_날은_한_달_뒤에_다시_부른다()
    {
        var store = Open();
        await store.MarkAbsentAsync("a", First, Last);
        async Task<bool> Planned(int days) => (await store.BackfillPlanAsync("a", First, Last, Last.AddDays(days))).Days.Contains(First);
        Assert.False(await Planned(29));
        Assert.True(await Planned(30));
        await store.MarkAbsentAsync("a", First, Last.AddDays(30));
        Assert.False(await Planned(31));
    }

    [Fact]
    public async Task 확인한_날이_없던_표를_옮긴다()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(File)!);
        using (var old = new SqliteDatabase(File))
        {
            old.Execute("CREATE TABLE absent (ocid TEXT NOT NULL, date TEXT NOT NULL, PRIMARY KEY (ocid, date))");
            old.Execute("INSERT INTO absent VALUES ('a', '2026-12-19')");
        }
        var store = Open();
        Assert.Empty((await store.BackfillPlanAsync("a", First, First)).Days);
        var later = GameDate.Containing(DateTimeOffset.UtcNow).AddDays(30);
        Assert.Equal([First], (await store.BackfillPlanAsync("a", First, First, later)).Days);
        Assert.Empty((await Open().BackfillPlanAsync("a", First, First)).Days);
    }

    [Fact]
    public async Task 전투력이_달라진_날과_그_앞날만_심볼과_HEXA_를_더_받는다()
    {
        var store = Open();
        var first = Last.AddDays(-4);
        // 넷째 날에만 전투력이 오른다. 심볼은 200, HEXA 는 260 레벨부터 있다.
        var level = 270;
        var server = new StubTransport(address => (200, address.Resource() switch
        {
            "basic" => $$"""{"character_level":{{level}},"character_exp_rate":"12.500"}""",
            "stat" => $$"""{"final_stat":[{"stat_name":"전투력","stat_value":"{{(string.CompareOrdinal(address.Query("date"), "2026-12-20") >= 0 ? 1100 : 1000)}}"}]}""",
            "item-equipment" => """{"preset_no":2,"item_equipment":[]}""",
            _ => "{}",
        }));
        string[] Details(string ocid) =>
        [
            .. server.Requests.Select(request => request.Address)
                .Where(address => address.Query("ocid") == ocid && address.Resource() is "symbol-equipment" or "hexamatrix" or "hexamatrix-stat")
                .Select(address => $"{address.Query("date")} {address.Resource()}"),
        ];
        async Task Fill(string ocid) =>
            await Loader(server, store).BackfillAsync(await store.BackfillPlanAsync(ocid, first, Last), ocid, today: Last, cancellation: Cancellation);

        await Fill("a");
        Assert.Equal(
            [
                "2026-12-20 symbol-equipment", "2026-12-20 hexamatrix", "2026-12-20 hexamatrix-stat",
                "2026-12-19 symbol-equipment", "2026-12-19 hexamatrix", "2026-12-19 hexamatrix-stat",
            ],
            Details("a"));
        Assert.True((await store.BackfillPlanAsync("a", first, Last)).IsEmpty);
        Assert.Empty(await store.PowerDetailDaysAsync("a"));

        var seen = server.Requests.Count;
        level = 230;
        await Fill("b");
        Assert.Equal(["2026-12-20 symbol-equipment", "2026-12-19 symbol-equipment"], [.. Details("b").Where(text => !text.Contains("hexa"))]);
        Assert.Equal(seen + 17, server.Requests.Count);
        level = 199;
        await Fill("c");
        Assert.Equal(seen + 17 + 15, server.Requests.Count);
    }

    [Fact]
    public async Task 기록이_이미_있으면_심볼과_HEXA_만_채우는_계획이_된다()
    {
        var store = Open();
        foreach (var (day, power) in new[] { (Last.AddDays(-1), 1000), (Last, 1200) })
        {
            await store.SaveRecordAsync(Stub.Utf8("""{"character_level":270}"""), CharacterResource.Basic, "a", day);
            await store.SaveRecordAsync(Stub.Utf8($$"""{"final_stat":[{"stat_name":"전투력","stat_value":"{{power}}"}]}"""), CharacterResource.Stat, "a", day);
            await store.SaveRecordAsync(Stub.Utf8("""{"preset_no":2}"""), CharacterResource.ItemEquipment, "a", day);
        }
        var plan = await store.BackfillPlanAsync("a", Last.AddDays(-1), Last);
        Assert.Empty(plan.Days);
        Assert.Equal((2, 6), (plan.DetailDays, plan.CallCount));

        var progress = new Recorder<BackfillProgress>();
        await Loader(new StubTransport(_ => (200, "{}")), store).BackfillAsync(plan, "a", progress, today: Last, Cancellation);
        Assert.Equal(new BackfillProgress(DetailFinished: 2, DetailTotal: 2), progress.Values[^1]);
        Assert.True((await store.BackfillPlanAsync("a", Last.AddDays(-1), Last)).IsEmpty);
    }
}
