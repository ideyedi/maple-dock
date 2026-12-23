using MapleDock.Core.Models;
using MapleDock.Core.OpenApi;

namespace MapleDock.Tests;

public class OpenApiClientTests
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task 주소와_키_헤더()
    {
        var transport = new StubTransport(200, "{}");
        await Stub.Client(transport).GetAsync(Endpoint.Character(CharacterResource.Stat, "abc", Stub.Day("2026-12-21")), cancellation: Cancellation);
        var (address, key) = Assert.Single(transport.Requests);
        Assert.Equal("https://open.api.nexon.com/maplestory/v1/character/stat?ocid=abc&date=2026-12-21", address.AbsoluteUri);
        Assert.Equal("dummy-key", key);
    }

    [Fact]
    public async Task 최신_값은_날짜를_넣지_않고_한글_이름은_바꿔_보낸다()
    {
        var transport = new StubTransport(200, "{}");
        var client = Stub.Client(transport);
        await client.GetAsync(Endpoint.Character(CharacterResource.Basic, "abc"), cancellation: Cancellation);
        await client.GetAsync(Endpoint.CharacterId("가&b"), cancellation: Cancellation);
        Assert.Equal(["?ocid=abc", "?character_name=%EA%B0%80%26b"], transport.Requests.Select(request => request.Address.Query));
    }

    [Fact]
    public async Task 응답_원본을_그대로_돌려준다()
    {
        const string body = """{"모르는_항목": 1}""";
        Assert.Equal(Stub.Utf8(body), await Stub.Client(new StubTransport(200, body)).GetAsync(Endpoint.CharacterList, cancellation: Cancellation));
    }

    [Theory]
    [InlineData(400, "OPENAPI00003", OpenApiFailure.InvalidIdentifier)]
    [InlineData(400, "OPENAPI00004", OpenApiFailure.InvalidParameter)]
    [InlineData(400, "OPENAPI00005", OpenApiFailure.InvalidKey)]
    [InlineData(429, "OPENAPI00007", OpenApiFailure.CallLimitExceeded)]
    [InlineData(400, "OPENAPI00009", OpenApiFailure.DataNotReady)]
    [InlineData(400, "OPENAPI00010", OpenApiFailure.UnderMaintenance)]
    [InlineData(503, "OPENAPI00011", OpenApiFailure.UnderMaintenance)]
    [InlineData(500, "OPENAPI00001", OpenApiFailure.Unexpected)]
    public async Task 오류_코드(int status, string code, OpenApiFailure expected) =>
        Assert.Equal(expected, (await Failure(new StubTransport(status, Stub.Error(code)))).Failure);

    [Fact]
    public async Task 본문이_없는_오류()
    {
        Assert.Equal(OpenApiFailure.CallLimitExceeded, (await Failure(new StubTransport(429, ""))).Failure);
        var broken = await Failure(new StubTransport(502, "<html>"));
        Assert.Equal((OpenApiFailure.Unexpected, 502, null), (broken.Failure, broken.Status, broken.Code));
    }

    [Fact]
    public async Task 네트워크_오류에_주소를_싣지_않는다()
    {
        var error = await Failure(new StubTransport(address => throw new HttpRequestException($"{address}?ocid=secret")));
        Assert.Equal(OpenApiFailure.Network, error.Failure);
        Assert.Null(error.InnerException);
        Assert.DoesNotContain("secret", error.ToString());
    }

    [Fact]
    public async Task 시간_초과는_네트워크_오류로_취소는_취소로_알린다()
    {
        Assert.Equal(OpenApiFailure.Network, (await Failure(new StubTransport(_ => throw new TaskCanceledException()))).Failure);
        using var source = new CancellationTokenSource();
        var client = Stub.Client(new StubTransport(_ =>
        {
            source.Cancel();
            throw new TaskCanceledException();
        }));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.GetAsync(Endpoint.CharacterList, cancellation: source.Token));
    }

    [Fact]
    public async Task 키를_버리면_더_부르지_않고_받던_결과도_버린다()
    {
        OpenApiClient? client = null;
        var transport = new StubTransport(_ =>
        {
            client!.Revoke();
            return (200, "{}");
        });
        client = Stub.Client(transport);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.GetAsync(Endpoint.CharacterList, cancellation: Cancellation));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.GetAsync(Endpoint.CharacterList, cancellation: Cancellation));
        Assert.Single(transport.Requests);
    }

    [Fact]
    public async Task 뒤에서_하는_호출만_잠깐의_오류에_다시_부른다()
    {
        var failures = 2;
        var transport = new StubTransport(_ => failures-- > 0 ? throw new HttpRequestException() : (200, "{}"));
        var client = Stub.Client(transport);
        await client.GetAsync(Endpoint.CharacterList, CallPriority.Background, Cancellation);
        Assert.Equal(3, transport.Requests.Count);

        // 사용자가 기다리는 호출은 바로 알린다. 고쳐지지 않는 오류는 뒤에서도 다시 부르지 않는다.
        failures = 1;
        Assert.Equal(OpenApiFailure.Network, (await Failure(transport)).Failure);
        Assert.Equal(4, transport.Requests.Count);
        var broken = new StubTransport(400, Stub.Error("OPENAPI00005"));
        await Assert.ThrowsAsync<OpenApiException>(() => Stub.Client(broken).GetAsync(Endpoint.CharacterList, CallPriority.Background, Cancellation));
        Assert.Single(broken.Requests);
    }

    [Fact]
    public async Task 서버가_호출량_초과로_거절하면_미뤘다가_한_번만_다시_부른다()
    {
        var limiter = new CallLimiter(new CallLimits(1000, 100), new MemoryUsageStore()) { Cooldown = TimeSpan.FromMilliseconds(300) };
        var replies = new Queue<(int, string)>([(429, ""), (200, "{}")]);
        var client = new OpenApiClient(ApiKey.Parse("dummy-key")!, limiter, new StubTransport(_ => replies.Dequeue()));
        var watch = System.Diagnostics.Stopwatch.StartNew();
        await client.GetAsync(Endpoint.CharacterList, cancellation: Cancellation);
        Assert.True(watch.ElapsedMilliseconds >= 280, $"{watch.ElapsedMilliseconds}ms");
        Assert.Equal(2, limiter.UsedToday);

        // 하루 한도처럼 풀리지 않는 거절은 두 번째에 그대로 알린다.
        var refusing = new StubTransport(429, "");
        Assert.Equal(OpenApiFailure.CallLimitExceeded, (await Failure(refusing)).Failure);
        Assert.Equal(2, refusing.Requests.Count);
    }

    /// <summary>제한기는 차례를 기다리기 직전에 횟수를 저장한다. 그때 폐기해 기다리던 중에 폐기된 것과 같게 만든다.</summary>
    [Fact]
    public async Task 차례를_기다리는_사이에_키를_버려도_보내지_않는다()
    {
        OpenApiClient? client = null;
        var transport = new StubTransport(200, "{}");
        var usage = new NotifyingUsageStore(() => client!.Revoke());
        client = new OpenApiClient(ApiKey.Parse("dummy-key")!, new CallLimiter(new CallLimits(perSecond: 1000, perDay: 100), usage), transport);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.GetAsync(Endpoint.CharacterList, cancellation: Cancellation));
        Assert.Equal(1, usage.Load()?.Count);
        Assert.Empty(transport.Requests);
    }

    private sealed class NotifyingUsageStore(Action saved) : ICallUsageStore
    {
        private readonly MemoryUsageStore store = new();

        public DailyUsage? Load() => store.Load();

        public void Save(DailyUsage usage)
        {
            store.Save(usage);
            saved();
        }
    }

    [Fact]
    public async Task 일일_한도를_다_쓰면_보내지_않는다()
    {
        var transport = new StubTransport(200, "{}");
        var client = Stub.Client(transport, perDay: 1);
        await client.GetAsync(Endpoint.CharacterList, cancellation: Cancellation);
        var error = await Assert.ThrowsAsync<OpenApiException>(() => client.GetAsync(Endpoint.CharacterList, cancellation: Cancellation));
        Assert.Equal(OpenApiFailure.DailyLimitReached, error.Failure);
        Assert.Single(transport.Requests);
    }

    private static Task<OpenApiException> Failure(StubTransport transport) =>
        Assert.ThrowsAsync<OpenApiException>(() => Stub.Client(transport).GetAsync(Endpoint.CharacterList, cancellation: Cancellation));
}
