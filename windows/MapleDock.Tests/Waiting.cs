global using static MapleDock.Tests.Waiting;

using System.Diagnostics;
using System.Runtime.CompilerServices;
using Avalonia.Threading;

namespace MapleDock.Tests;

internal static class Waiting
{
    /// <summary>기다리는 한도. 되면 바로 끝나므로 느린 실행기에 맞춰 넉넉히 둔다.</summary>
    public static readonly TimeSpan Limit = TimeSpan.FromSeconds(30);

    /// <summary>조건이 맞을 때까지 기다린다. 한도를 넘기면 그 조건을 적고 실패한다.</summary>
    public static async Task Until(Func<bool> condition, [CallerArgumentExpression(nameof(condition))] string? text = null, [CallerLineNumber] int line = 0)
    {
        for (var clock = Stopwatch.StartNew(); !condition() && clock.Elapsed < Limit;)
        {
            await Task.Delay(10, TestContext.Current.CancellationToken);
            // 화면이 있는 시험은 밀린 화면 일을 마저 돌려야 조건이 맞는다.
            if (SynchronizationContext.Current is AvaloniaSynchronizationContext) Dispatcher.UIThread.RunJobs();
        }
        Assert.True(condition(), $"{line}: {text}");
    }
}

public class WaitingTests
{
    [Fact]
    public async Task 느린_실행기에서_늦게_맞는_조건도_기다린다()
    {
        var clock = Stopwatch.StartNew();
        await Until(() => clock.Elapsed > TimeSpan.FromSeconds(6));
    }
}
