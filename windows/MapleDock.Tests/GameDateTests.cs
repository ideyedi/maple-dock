using MapleDock.Core.Models;

namespace MapleDock.Tests;

public class GameDateTests
{
    [Fact]
    public void 전날_기록은_새벽_2시부터()
    {
        Assert.Equal("2026-12-20", GameDate.LatestRecorded(DateTimeOffset.Parse("2026-12-22T01:59:59+09:00")).ToString());
        Assert.Equal("2026-12-21", GameDate.LatestRecorded(DateTimeOffset.Parse("2026-12-22T02:00:00+09:00")).ToString());
    }

    [Fact]
    public void 한국_날짜로_본다() =>
        Assert.Equal("2026-12-22", GameDate.Containing(DateTimeOffset.Parse("2026-12-21T15:00:00Z")).ToString());

    [Fact]
    public void 달을_넘어_더하고_뺀다()
    {
        Assert.Equal("2024-02-29", Stub.Day("2024-03-01").AddDays(-1).ToString());
        Assert.Equal("2027-01-01", Stub.Day("2026-12-31").AddDays(1).ToString());
    }

    [Theory]
    [InlineData("2026-02-30"), InlineData("2026-13-01"), InlineData("2026-1-01"), InlineData("20261222"), InlineData("")]
    public void 잘못된_날짜는_받지_않는다(string text) => Assert.Null(GameDate.Parse(text));
}
