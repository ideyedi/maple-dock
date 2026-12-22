using Avalonia;

namespace MapleDock.App;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        // 두 개가 함께 뜨면 하루 호출 횟수를 서로 덮어쓴다.
        using var single = new Mutex(initiallyOwned: true, "MapleDock", out var isFirst);
        if (!isFirst) return;
        AppBuilder.Configure<App>().UsePlatformDetect().StartWithClassicDesktopLifetime(args);
    }
}
