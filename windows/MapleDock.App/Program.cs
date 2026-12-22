using Avalonia;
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
        // 두 개가 함께 뜨면 하루 호출 횟수를 서로 덮어쓴다.
        using var single = new Mutex(initiallyOwned: true, "MapleDock", out var isFirst);
        if (!isFirst) return;

        var log = new ErrorLog(Path.Combine(AppServices.Folder, "error.log"));
        AppDomain.CurrentDomain.UnhandledException += (_, e) => log.Write("처리하지 못한 오류로 종료", e.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            log.Write("백그라운드 작업", e.Exception);
            e.SetObserved();
        };
        var survived = 0;
        AppBuilder.Configure<App>().UsePlatformDetect().AfterSetup(_ => Dispatcher.UIThread.UnhandledException += (_, e) =>
        {
            // 버튼 하나의 오류로 창이 통째로 사라지지 않게 한다. 기록은 남는다.
            log.Write("화면", e.Exception);
            e.Handled = ++survived <= MaxSurvived;
        }).StartWithClassicDesktopLifetime(args);
    }
}
