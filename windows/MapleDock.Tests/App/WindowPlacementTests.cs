using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using MapleDock.App;
using MapleDock.App.Settings;

namespace MapleDock.Tests.App;

public class WindowPlacementTests : StoreTests
{
    // 윈도우 11 의 제목 표시줄. 창 없는 렌더링에는 없어 따로 뺀다.
    private const double TitleBar = 31;

    /// <summary>작업 표시줄을 뺀 화면: FHD 150%, 1366×768 의 100% 와 125%, FHD 100%.</summary>
    [AvaloniaTheory]
    [InlineData(1920, 1008, 1.5), InlineData(1366, 728, 1), InlineData(1366, 718, 1.25), InlineData(1920, 1032, 1)]
    public void 처음_켜도_다시_켜도_창이_제목_표시줄까지_화면_안에_든다(int width, int height, double scaling)
    {
        var app = new TestApp(Open(), new MemoryKeyStore(), Server.Fixtures());
        AssertFits(null, app.Main);
        AssertFits(app.Main.Placement, app.Main);
        // 더 큰 화면에서 쓰던 크기도 줄인다.
        AssertFits(new WindowPlacement(0, 0, 2400, 1300, false), app.Main);
        // 저장소를 열지 못하면 창에 안내만 준다.
        AssertFits(null, AppServices.CannotOpen(new IOException(), File));

        void AssertFits(WindowPlacement? saved, object content)
        {
            app.Main.Placement = saved;
            var window = new MainWindow();
            SetScreen(window, new PixelRect(0, 0, width, height), scaling);
            window.DataContext = content;
            window.Show();
            Dispatcher.UIThread.RunJobs();
            Assert.True(window.Position.X >= 0 && window.Position.Y >= 0, $"{window.Position}");
            Assert.True(window.ClientSize.Width * scaling <= width, $"{window.ClientSize}");
            Assert.True((window.ClientSize.Height + TitleBar) * scaling <= height, $"{window.ClientSize}");
            window.Close();
        }
    }

    [AvaloniaFact]
    public void 넓은_화면에서는_저장한_크기를_그대로_되살린다()
    {
        var app = new TestApp(Open(), new MemoryKeyStore(), Server.Fixtures());
        app.Main.Placement = new WindowPlacement(100, 80, 1300, 900, false);
        var window = new MainWindow { DataContext = app.Main };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        Assert.Equal((new PixelPoint(100, 80), new Size(1300, 900)), (window.Position, window.ClientSize));
        window.Close();
    }

    /// <summary>제목 표시줄이 31 인 윈도우와 28 인 Mac 에서 세로를 꽉 채운 창.</summary>
    [AvaloniaTheory]
    [InlineData(1032, 1001), InlineData(1050, 1022)]
    public void 세로를_꽉_채웠던_창은_줄이지_않는다(int height, double saved)
    {
        var app = new TestApp(Open(), new MemoryKeyStore(), Server.Fixtures());
        app.Main.Placement = new WindowPlacement(0, 0, 1040, saved, false);
        var window = new MainWindow();
        SetScreen(window, new PixelRect(0, 0, 1920, height), 1);
        window.DataContext = app.Main;
        window.Show();
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(new Size(1040, saved), window.ClientSize);
        window.Close();
    }

    /// <summary>가장 작은 창과, FHD 150% 에서 최대화한 창의 안쪽 높이.</summary>
    [AvaloniaTheory]
    [InlineData(600), InlineData(641)]
    public async Task 낮은_창에서도_출처가_보이고_월드_목록이_남는다(double height)
    {
        var app = new TestApp(Open(), new MemoryKeyStore("dummy"), Server.Fixtures());
        var window = new MainWindow { DataContext = app.Main, Width = 1040, Height = height };
        window.Show();
        await Until(() => app.Names.Any() && !app.Library.IsLoading);
        app.Main.ShowPickerCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        var source = window.GetVisualDescendants().OfType<TextBlock>().Single(text => text.Text == "이미지 출처: 넥슨 · 비공식 앱");
        Assert.True(source.TranslatePoint(new(0, source.Bounds.Height), window)!.Value.Y <= height);
        var worlds = window.GetVisualDescendants().OfType<ListBox>().Single(list => list.Name == "List");
        Assert.True(worlds.Bounds.Height >= 80, $"월드 목록 {worlds.Bounds.Height}");
        window.Close();
    }

    // 창 없는 화면은 1920×1280 하나로 정해져 있고 바꾸는 길이 없다.
    private static void SetScreen(Window window, PixelRect area, double scaling)
    {
        const BindingFlags all = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        var platform = typeof(TopLevel).GetProperty("PlatformImpl", all)!.GetValue(window)!;
        platform.GetType().GetProperty("RenderScaling", all)!.SetValue(platform, scaling);
        var screen = window.Screens.All.Single();
        Set("Bounds", area);
        Set("WorkingArea", area);
        Set("Scaling", scaling);

        void Set(string name, object value) => typeof(Avalonia.Platform.Screen).GetProperty(name)!.SetValue(screen, value);
    }
}
