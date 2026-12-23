using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace MapleDock.App.Platform;

/// <summary>이름 있는 뮤텍스로 자리를 맡고, 이름 있는 이벤트로 먼저 뜬 쪽에 알린다.</summary>
[SupportedOSPlatform("windows")]
internal sealed class WindowsSingleInstance : ISingleInstance
{
    private const int AnyProcess = -1;

    private readonly Mutex single;
    private readonly EventWaitHandle show;
    private readonly CancellationTokenSource closing = new();

    public WindowsSingleInstance(string name)
    {
        single = new Mutex(initiallyOwned: true, name, out var isFirst);
        show = new EventWaitHandle(false, EventResetMode.AutoReset, name + ".Show");
        IsFirst = isFirst;
    }

    public bool IsFirst { get; }

    public void CallFirst()
    {
        AllowSetForegroundWindow(AnyProcess);
        show.Set();
    }

    public void OnCalled(Action called) => new Thread(() => Watch(called)) { IsBackground = true, Name = "show" }.Start();

    public void Dispose()
    {
        closing.Cancel();
        closing.Dispose();
        show.Dispose();
        single.Dispose();
    }

    private void Watch(Action called)
    {
        try
        {
            while (WaitHandle.WaitAny([show, closing.Token.WaitHandle]) == 0) called();
        }
        catch (ObjectDisposedException)
        {
            // 끄는 중이다.
        }
    }

    /// <summary>방금 사용자가 켠 이 프로세스의 "앞으로 나올 권한"을 먼저 떠 있던 창에 넘긴다. 없으면 작업 표시줄만 깜빡인다.</summary>
    [DllImport("user32.dll")]
    private static extern bool AllowSetForegroundWindow(int processId);
}
