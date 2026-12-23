using MapleDock.App.Platform;

namespace MapleDock.WindowsTests;

public class WindowsSingleInstanceTests
{
    [Fact]
    public async Task 두_번째는_물러나며_먼저_뜬_쪽에_알리고_놓으면_자리가_난다()
    {
        var name = $"MapleDock-{Guid.NewGuid()}";
        var called = new TaskCompletionSource();
        using (var first = new WindowsSingleInstance(name))
        {
            Assert.True(first.IsFirst);
            first.OnCalled(() => called.TrySetResult());
            using var second = new WindowsSingleInstance(name);
            Assert.False(second.IsFirst);
            second.CallFirst();
            await called.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        }
        using var next = new WindowsSingleInstance(name);
        Assert.True(next.IsFirst);
    }
}
