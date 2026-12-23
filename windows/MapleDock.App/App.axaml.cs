using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using MapleDock.App.Platform;

namespace MapleDock.App;

public sealed class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop && AppPlatform.Current is { } platform)
        {
            var window = new MainWindow { DataContext = AppServices.OpenMain(platform) };
            desktop.MainWindow = window;
#if QA
            if (OperatingSystem.IsMacOS()) Qa.QaDriver.Start(window);
#endif
        }
        base.OnFrameworkInitializationCompleted();
    }
}
