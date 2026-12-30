using System.Diagnostics;
using MapleDock.Core.OpenApi;

namespace MapleDock.Tests;

public class CallLimiterTests
{
    private sealed class Clock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;
        public override DateTimeOffset GetUtcNow() => Now.ToUniversalTime();
    }

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task 동시에_불러도_간격을_띄운다()
    {
        var limiter = new CallLimiter(new CallLimits(20, 100), new MemoryUsageStore());
        var watch = Stopwatch.StartNew();
        await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => limiter.AcquireAsync(cancellation: Cancellation)));
        Assert.True(watch.ElapsedMilliseconds >= 199, $"{watch.ElapsedMilliseconds}ms");
        Assert.Equal(5, limiter.UsedToday);
    }

    /// <summary>한도를 꼭 맞춰 보내면 가는 시간의 차이로 서버에서는 넘길 수 있어, 한 번에 다 쓴 1초에 여유가 있어야 한다.</summary>
    [Fact]
    public async Task 초당_한도를_다_쓰고_다음_호출까지_1초보다_넉넉히_띄운다()
    {
        var limiter = new CallLimiter(new CallLimits(5, 100), new MemoryUsageStore());
        var watch = Stopwatch.StartNew();
        await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => limiter.AcquireAsync(cancellation: Cancellation)));
        Assert.True(watch.ElapsedMilliseconds >= 1140, $"{watch.ElapsedMilliseconds}ms");
    }

    [Fact]
    public async Task 일일_한도에서_멈추고_다음_날_다시_센다()
    {
        var clock = new Clock(DateTimeOffset.Parse("2026-12-22T23:59:00+09:00"));
        var limiter = new CallLimiter(new CallLimits(1000, 2), new MemoryUsageStore(), clock);
        await limiter.AcquireAsync(cancellation: Cancellation);
        await limiter.AcquireAsync(cancellation: Cancellation);
        await AssertLimitReached(limiter, CallPriority.UserInitiated);
        clock.Now += TimeSpan.FromMinutes(1);
        await limiter.AcquireAsync(cancellation: Cancellation);
        Assert.Equal(1, limiter.UsedToday);
    }

    [Fact]
    public async Task 한꺼번에_부를_때는_바로_볼_몫을_남긴다()
    {
        var limiter = new CallLimiter(new CallLimits(1000, 20), new MemoryUsageStore());
        for (var i = 0; i < 18; i++) await limiter.AcquireAsync(CallPriority.Background, Cancellation);
        await AssertLimitReached(limiter, CallPriority.Background);
        await limiter.AcquireAsync(cancellation: Cancellation);
        Assert.Equal(19, limiter.UsedToday);
    }

    [Fact]
    public async Task 파일에_쓰지_못해도_켜_둔_동안에는_이어서_센다()
    {
        // 폴더가 있어야 할 자리에 파일이 있어 만들 수 없다.
        var blocker = Path.Combine(Path.GetTempPath(), $"MapleDock-{Guid.NewGuid()}");
        await File.WriteAllTextAsync(blocker, "", Cancellation);
        try
        {
            var limiter = new CallLimiter(new CallLimits(1000, 10), new FileCallUsageStore(Path.Combine(blocker, "usage.json")));
            await limiter.AcquireAsync(cancellation: Cancellation);
            await limiter.AcquireAsync(cancellation: Cancellation);
            Assert.Equal(2, limiter.UsedToday);
        }
        finally
        {
            File.Delete(blocker);
        }
    }

    [Fact]
    public async Task 다시_켜도_쓴_횟수가_이어지고_깨진_파일은_새로_센다()
    {
        var path = Path.Combine(Path.GetTempPath(), $"MapleDock-{Guid.NewGuid()}", "usage.json");
        try
        {
            CallLimiter Open() => new(new CallLimits(1000, 10), new FileCallUsageStore(path));
            await Open().AcquireAsync(cancellation: Cancellation);
            Assert.Equal(1, Open().UsedToday);
            // 다 쓴 뒤에 바꿔치기하므로 쓰던 파일이 남지 않는다.
            Assert.Equal(["usage.json"], Directory.GetFiles(Path.GetDirectoryName(path)!).Select(Path.GetFileName));
            await File.WriteAllTextAsync(path, "{", Cancellation);
            Assert.Equal(0, Open().UsedToday);
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(path)!, recursive: true);
        }
    }

    [Fact]
    public async Task 키마다_따로_세고_돌아온_키는_이어서_센다()
    {
        ApiKey one = ApiKey.Parse("dummy-one")!, other = ApiKey.Parse("dummy-other")!;
        var path = Path.Combine(Path.GetTempPath(), $"MapleDock-{Guid.NewGuid()}", "usage.json");
        try
        {
            var limiter = Open(one);
            await limiter.AcquireAsync(cancellation: Cancellation);
            await limiter.AcquireAsync(cancellation: Cancellation);
            await AssertLimitReached(limiter, CallPriority.UserInitiated);
            limiter.Use(other);
            Assert.Equal(0, limiter.UsedToday);
            await limiter.AcquireAsync(cancellation: Cancellation);
            limiter.Use(null);
            Assert.Equal(0, limiter.UsedToday);
            limiter.Use(one);
            await AssertLimitReached(limiter, CallPriority.UserInitiated);

            // 다시 켜도 키마다 이어지고, 파일에 키는 남지 않는다.
            Assert.Equal((2, 1), (Open(one).UsedToday, Open(other).UsedToday));
            Assert.DoesNotContain("dummy", await File.ReadAllTextAsync(path, Cancellation), StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(path)!, recursive: true);
        }

        CallLimiter Open(ApiKey key)
        {
            var limiter = new CallLimiter(new CallLimits(1000, 2), new FileCallUsageStore(path));
            limiter.Use(key);
            return limiter;
        }
    }

    [Fact]
    public async Task 키마다_세기_전에_저장한_횟수는_지금_키의_것으로_본다()
    {
        var clock = new Clock(DateTimeOffset.Parse("2026-12-22T12:00:00+09:00"));
        var path = Path.Combine(Path.GetTempPath(), $"MapleDock-{Guid.NewGuid()}.json");
        await File.WriteAllTextAsync(path, """{"day":"2026-12-22","count":7}""", Cancellation);
        try
        {
            var limiter = new CallLimiter(new CallLimits(1000, 10), new FileCallUsageStore(path), clock);
            limiter.Use(ApiKey.Parse("dummy-one"));
            Assert.Equal(7, limiter.UsedToday);
            await limiter.AcquireAsync(cancellation: Cancellation);
            Assert.Equal(8, limiter.UsedToday);
            // 한 번 부르면 그 키의 것으로 적혀, 다른 키를 따라가지 않는다.
            limiter.Use(ApiKey.Parse("dummy-other"));
            Assert.Equal(0, limiter.UsedToday);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Theory]
    [InlineData("""{"day":"2026-12-22","count":0,"byKey":[]}"""), InlineData("""{"day":"2026-12-22","count":0,"byKey":{"a":"1"}}""")]
    public async Task 키마다_센_것이_깨졌으면_새로_센다(string saved)
    {
        var path = Path.Combine(Path.GetTempPath(), $"MapleDock-{Guid.NewGuid()}.json");
        await File.WriteAllTextAsync(path, saved, Cancellation);
        try
        {
            Assert.Null(new FileCallUsageStore(path).Load());
        }
        finally
        {
            File.Delete(path);
        }
    }

    private static async Task AssertLimitReached(CallLimiter limiter, CallPriority priority)
    {
        var error = await Assert.ThrowsAsync<OpenApiException>(() => limiter.AcquireAsync(priority, Cancellation));
        Assert.Equal(OpenApiFailure.DailyLimitReached, error.Failure);
    }
}
