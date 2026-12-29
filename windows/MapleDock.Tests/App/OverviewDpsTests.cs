using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using MapleDock.App;
using MapleDock.App.Characters;
using MapleDock.App.Dummy;
using MapleDock.App.Overview;
using MapleDock.App.Settings;
using MapleDock.Core.Bosses;
using MapleDock.Core.Models;
using MapleDock.Core.Storage;

namespace MapleDock.Tests.App;

/// <summary>개요의 DPS 한 줄 옆 도움말을 창에서 열고 눌러 본다.</summary>
public class OverviewDpsTests : StoreTests
{
    private static readonly SavedDummy Dummy = new(new DummyEntry("1조 2345억", "2분"), Stub.Day("2025-12-28"), new DummyState(10_000_000, 90, new DamageStats(1_500, 250, 40)));

    [AvaloniaFact]
    public async Task 도움말을_키보드로_열고_닫으면_초점이_물음표로_돌아온다()
    {
        var (_, window, help) = await OpenOverview();
        Assert.Equal("DPS 설명", AutomationProperties.GetName(help));
        Assert.Equal(BossCutText.Dps, AutomationProperties.GetHelpText(help));
        help.Focus(NavigationMethod.Tab);
        Press(window, PhysicalKey.Enter);
        await Until(() => help.Flyout!.IsOpen && Focused(window) == Write(help));
        Assert.Equal("허수딜 적기", Write(help).Content);
        Press(window, PhysicalKey.Escape);
        await Until(() => !help.Flyout!.IsOpen && Focused(window) == help);
        window.Close();
    }

    /// <summary>닫으면서 버튼에 묶인 값이 비어, 명령을 버튼에 묶으면 돌지 않는다.</summary>
    [AvaloniaTheory]
    [InlineData(false), InlineData(true)]
    public async Task 도움말의_버튼을_누르면_닫히고_허수딜_기록이_열린다(bool usesMouse)
    {
        var (app, window, help) = await OpenOverview(Dummy);
        await Open(window, help);
        Assert.Equal("허수딜 고치기", Write(help).Content);
        if (usesMouse) Click(window, Write(help));
        else
        {
            Write(help).Focus(NavigationMethod.Tab);
            Press(window, PhysicalKey.Enter);
        }
        await Until(() => app.Main.Detail is DummyModel);
        Assert.False(help.Flyout!.IsOpen);
        Assert.Equal(app.PageRow(Destination.DummyDamage), app.Main.Selected);
        window.Close();
    }

    /// <summary>가로로 굴리게 두면 긴 글이 한 줄로 남아 잘린다.</summary>
    [AvaloniaFact]
    public async Task 도움말의_긴_글은_줄을_바꾼다()
    {
        var (_, window, help) = await OpenOverview(Dummy);
        await Open(window, help);
        var presenter = Write(help).FindAncestorOfType<FlyoutPresenter>()!;
        var scroller = presenter.GetVisualDescendants().OfType<ScrollViewer>().First();
        Assert.True(scroller.Extent.Width <= scroller.Viewport.Width);
        Assert.True(presenter.Bounds.Width <= 480);
        window.Close();
    }

    /// <summary>MAPLEDOCK_SHOTS 가 있을 때만 그림을 남긴다(<see cref="ScreenCaptures"/>).</summary>
    [AvaloniaTheory]
    [InlineData(1600, 900), InlineData(1200, 800), InlineData(1040, 680)]
    public async Task 개요_DPS_캡처(int width, int height)
    {
        if (Environment.GetEnvironmentVariable("MAPLEDOCK_SHOTS") is not { Length: > 0 } root) return;
        Directory.CreateDirectory(root);
        foreach (var dummy in new[] { null, Dummy })
        {
            var (app, window, help) = await OpenOverview(dummy, width, height);
            var name = dummy is null ? "expected" : "measured";
            await Capture(window, $"{width}-{name}");
            await Open(window, help);
            await Capture(window, $"{width}-{name}-open");
            help.Flyout!.Hide();
            app.Main.ToggleAuctionSplitCommand.Execute(null);
            await Capture(window, $"{width}-split-{name}");
            await Open(window, help);
            await Capture(window, $"{width}-split-{name}-open");
            window.Close();
        }

        async Task Capture(Window window, string name)
        {
            await ScreenCaptures.Settle();
            ScreenCaptures.Save(window, root, $"dps-{name}");
        }
    }

    private async Task<(TestApp App, MainWindow Window, Button Help)> OpenOverview(SavedDummy? dummy = null, int width = 1200, int height = 800)
    {
        var store = Open();
        if (dummy is null) await store.RemoveDummyAsync("ocid-1");
        else await store.SaveDummyAsync("ocid-1", dummy);
        var app = new TestApp(store, new MemoryKeyStore("dummy"), Server.Fixtures(), new AppSettings { Account = "account" });
        var window = new MainWindow { DataContext = app.Main, Width = width, Height = height };
        window.Show();
        await Until(() => app.Library.Characters.Count == 3 && !app.Library.IsLoading && app.Main.Selected is not null);
        app.Main.Selected = app.Row("시험하나");
        var model = Assert.IsType<CharacterModel>(app.Main.Detail);
        await Until(() => model.PageContent is OverviewModel && !model.IsRefreshing && Shown().Any());
        return (app, window, Shown().Single());

        IEnumerable<Button> Shown() => window.GetVisualDescendants().OfType<Button>().Where(button => button.Name == "DpsHelpButton" && button.IsEffectivelyVisible);
    }

    private static async Task Open(Window window, Button help)
    {
        Click(window, help);
        await Until(() => help.Flyout!.IsOpen && Write(help).IsEffectivelyVisible);
    }

    private static Button Write(Button help) => ((StackPanel)((Flyout)help.Flyout!).Content!).Children.OfType<Button>().Single();

    private static object? Focused(Window window) => window.FocusManager?.GetFocusedElement();

    private static void Press(Window window, PhysicalKey key)
    {
        window.KeyPressQwerty(key, RawInputModifiers.None);
        window.KeyReleaseQwerty(key, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
    }

    private static void Click(Window window, Button button)
    {
        var center = button.TranslatePoint(new Rect(button.Bounds.Size).Center, window)!.Value;
        window.MouseMove(center);
        window.MouseDown(center, MouseButton.Left);
        window.MouseUp(center, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }
}
