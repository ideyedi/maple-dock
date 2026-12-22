using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;
using MapleDock.App.Shared;

namespace MapleDock.App;

internal static class Program
{
    /// <summary>화면 쪽 오류를 이만큼까지는 넘기고 계속 돈다. 그 뒤로는 같은 오류가 되풀이되는 것으로 보고 끈다.</summary>
    private const int MaxSurvived = 10;

    [STAThread]
    private static void Main(string[] args)
    {
        // 두 개가 함께 뜨면 하루 호출 횟수를 서로 덮어쓴다. 자료 폴더를 따로 준 것끼리만 함께 뜬다.
        var name = AppServices.InstanceName;
        using var single = new Mutex(initiallyOwned: true, name, out var isFirst);
        using var show = new EventWaitHandle(false, EventResetMode.AutoReset, name + ".Show");
        if (!isFirst)
        {
            // 이미 떠 있는 창을 앞으로 꺼내 달라고 알리고 물러난다.
            AllowSetForegroundWindow(AnyProcess);
            show.Set();
            return;
        }

        var log = new ErrorLog(Path.Combine(AppServices.Folder, "error.log"));
        AppDomain.CurrentDomain.UnhandledException += (_, e) => log.Write("처리하지 못한 오류로 종료", e.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            log.Write("백그라운드 작업", e.Exception);
            e.SetObserved();
        };
        var survived = 0;
        using var closing = new CancellationTokenSource();
        var builder = AppBuilder.Configure<App>().UsePlatformDetect().AfterSetup(_ =>
        {
            Dispatcher.UIThread.UnhandledException += (_, e) =>
            {
                // 버튼 하나의 오류로 창이 통째로 사라지지 않게 한다. 기록은 남는다.
                log.Write("화면", e.Exception);
                e.Handled = ++survived <= MaxSurvived;
            };
            new Thread(() => WatchShowRequests(show, closing.Token)) { IsBackground = true, Name = "show" }.Start();
        });
        try
        {
            builder.StartWithClassicDesktopLifetime(args);
        }
        finally
        {
            closing.Cancel();
        }
    }

    /// <summary>앱을 한 번 더 켠 쪽이 보내는 신호를 기다렸다가 창을 앞으로 꺼낸다.</summary>
    private static void WatchShowRequests(EventWaitHandle show, CancellationToken closing)
    {
        try
        {
            while (WaitHandle.WaitAny([show, closing.WaitHandle]) == 0)
            {
                Dispatcher.UIThread.Post(() =>
                {
                    if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime { MainWindow: MainWindow window })
                    {
                        window.BringToFront();
                    }
                });
            }
        }
        catch (ObjectDisposedException)
        {
            // 끄는 중이다.
        }
    }

    private const int AnyProcess = -1;

    /// <summary>방금 사용자가 켠 이 프로세스의 "앞으로 나올 권한"을 먼저 떠 있던 창에 넘긴다. 없으면 작업 표시줄만 깜빡인다.</summary>
    [DllImport("user32.dll")]
    private static extern bool AllowSetForegroundWindow(int processId);
}
