using System.Diagnostics;

namespace MapleDock.MacTests;

/// <summary>옥션 웹뷰의 Swift 쪽(`AuctionSessionCases.swift`)을 따로 띄워 본다. 키체인과 옥션 서버에는 닿지 않는다.</summary>
public sealed class AuctionSessionTests
{
    [Theory]
    [InlineData("unread"), InlineData("leftover"), InlineData("unreachable")]
    public async Task 로그인_보관과_연결_실패(string name)
    {
        using var process = Process.Start(new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "AuctionSessionCases"), name) { RedirectStandardOutput = true })!;
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        limit.CancelAfter(TimeSpan.FromSeconds(60));
        try
        {
            var output = await process.StandardOutput.ReadToEndAsync(limit.Token);
            await process.WaitForExitAsync(limit.Token);
            Assert.True(process.ExitCode == 0, output);
        }
        finally
        {
            if (!process.HasExited) process.Kill();
        }
    }
}
