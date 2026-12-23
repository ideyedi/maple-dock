using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;
using MapleDock.App.Platform;

namespace MapleDock.App;

internal static class Program
{
    /// <summary>화면 쪽 오류를 이만큼까지는 넘기고 계속 돈다. 그 뒤로는 같은 오류가 되풀이되는 것으로 보고 끈다.</summary>
    private const int MaxSurvived = 10;

    [STAThread]
    private static void Main(string[] args)
    {
        if (AppPlatform.Current is not { } platform) return;
        // 두 개가 함께 뜨면 하루 호출 횟수를 서로 덮어쓴다. 자료 폴더를 따로 준 것끼리만 함께 뜬다.
        using var instance = platform.ClaimInstance(AppServices.InstanceName, AppServices.Folder);
        if (!instance.IsFirst)
        {
            instance.CallFirst();
            return;
        }

        var log = AppServices.Errors;
        AppDomain.CurrentDomain.UnhandledException += (_, e) => log.Write("처리하지 못한 오류로 종료", e.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            log.Write("백그라운드 작업", e.Exception);
            e.SetObserved();
        };
        var survived = 0;
        var builder = AppBuilder.Configure<App>().UsePlatformDetect().AfterSetup(_ =>
        {
            Dispatcher.UIThread.UnhandledException += (_, e) =>
            {
                // 버튼 하나의 오류로 창이 통째로 사라지지 않게 한다. 기록은 남고, 화면에는 기록이 생겼다는 것만 알린다(ErrorNotice).
                log.Write("화면", e.Exception);
                e.Handled = ++survived <= MaxSurvived;
            };
            instance.OnCalled(() => Dispatcher.UIThread.Post(BringToFront));
        });
        builder.StartWithClassicDesktopLifetime(args);
    }

    private static void BringToFront()
    {
        if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime { MainWindow: MainWindow window })
        {
            window.BringToFront();
        }
    }
}
