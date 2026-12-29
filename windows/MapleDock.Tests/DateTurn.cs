using MapleDock.Core.Models;
using Xunit.Sdk;
using Xunit.v3;

[assembly: TestPipelineStartup(typeof(MapleDock.Tests.DateTurn))]

namespace MapleDock.Tests;

/// <summary>
/// 시험 자료는 진짜 오늘로 만든다. 도는 사이에 한국 시각으로 날(0시)이나 마지막 기록 날짜(2시)가 바뀌면 어긋나므로, 걸치겠으면 지난 뒤에 시작한다.
/// </summary>
public sealed class DateTurn : ITestPipelineStartup
{
    // 윈도우 실행기에서 6분까지 걸린 적이 있다.
    private static readonly TimeSpan LongestRun = TimeSpan.FromMinutes(10);

    internal static TimeSpan WaitFrom(DateTimeOffset now)
    {
        var today = GameDate.Containing(now);
        var left = new[] { today.Start.AddHours(2), today.AddDays(1).Start }.First(turn => turn > now) - now;
        return left < LongestRun ? left + TimeSpan.FromSeconds(1) : TimeSpan.Zero;
    }

    public async ValueTask StartAsync(IMessageSink diagnosticMessageSink)
    {
        var wait = WaitFrom(DateTimeOffset.UtcNow);
        if (wait == TimeSpan.Zero) return;
        await Console.Error.WriteLineAsync($"날짜가 바뀌기를 {wait.TotalSeconds:0}초 기다립니다.");
        await Task.Delay(wait);
    }

    public ValueTask StopAsync() => ValueTask.CompletedTask;
}

public class DateTurnTests
{
    [Theory]
    [InlineData("2026-12-22T23:49:00+09:00", 0)]
    [InlineData("2026-12-22T23:59:00+09:00", 61)]
    [InlineData("2026-12-23T00:00:00+09:00", 0)]
    [InlineData("2026-12-22T16:55:00+00:00", 301)]
    [InlineData("2026-12-23T02:00:00+09:00", 0)]
    public void 날짜가_바뀌는_때에_걸치겠으면_지날_때까지_기다린다(string now, int seconds) =>
        Assert.Equal(TimeSpan.FromSeconds(seconds), DateTurn.WaitFrom(DateTimeOffset.Parse(now, System.Globalization.CultureInfo.InvariantCulture)));
}
