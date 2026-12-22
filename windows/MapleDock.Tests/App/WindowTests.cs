using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using MapleDock.App;
using MapleDock.App.Characters;
using MapleDock.App.Settings;
using MapleDock.App.Update;
using MapleDock.Core.Update;

namespace MapleDock.Tests.App;

public class WindowTests : StoreTests
{
    [AvaloniaFact]
    public async Task 캐릭터와_설정_화면이_그려진다()
    {
        var app = new TestApp(Open(), new MemoryKeyStore("dummy"), Server.Fixtures());
        var window = new MainWindow { DataContext = app.Main };
        window.Show();
        await Until(() => app.Names.Any() && !app.Library.IsLoading);
        app.Main.Selected = app.Row("시험하나");
        await Until(() => Find<SelectableTextBlock>(window, "CombatPowerText")?.Text == "1234만 5678");
        Assert.True(window.GetVisualDescendants().OfType<ExperienceBar>().Single().IsEffectivelyVisible);
        Assert.Equal(app.Main.Selected, Find<ListBox>(window, "List")?.SelectedItem);

        Assert.Equal("전체 월드 (3)", (Find<ComboBox>(window, "WorldBox")?.SelectedItem as WorldChoice)?.Label);

        // 머리글을 눌러도, 목록을 새로 받아도 선택 표시는 그대로다.
        Find<ListBox>(window, "List")!.SelectedIndex = 0;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(app.Row("시험하나"), Find<ListBox>(window, "List")!.SelectedItem);
        await app.Library.SyncAccountAsync();
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(app.Row("시험하나"), Find<ListBox>(window, "List")!.SelectedItem);

        app.Main.Selected = app.PageRow(Destination.Settings);
        Dispatcher.UIThread.RunJobs();
        Assert.Single(window.GetVisualDescendants().OfType<SettingsView>());
        window.Close();
    }

    [AvaloniaFact]
    public void 새_버전이_있으면_사이드바에_릴리스_페이지로_가는_줄이_보인다()
    {
        const string page = "https://github.com/ideyedi/maple-dock/releases/tag/v1.1.0";
        var update = new UpdateModel(new Version(1, 0, 0), new AppSettings(), () => Task.FromResult(AppRelease.Parse("v1.1.0", page)));
        var window = new MainWindow { DataContext = new TestApp(Open(), new MemoryKeyStore(), Server.Fixtures(), update: update).Main };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var link = Find<HyperlinkButton>(window, "UpdateLink")!;
        Assert.Equal(("새 버전 1.1.0", new Uri(page)), (link.Content, link.NavigateUri));
        window.Close();
    }

    private static T? Find<T>(Window window, string name) where T : Control =>
        window.GetVisualDescendants().OfType<T>().FirstOrDefault(control => control.Name == name);

    private static async Task Until(Func<bool> condition)
    {
        for (var i = 0; i < 300 && !condition(); i++)
        {
            await Task.Delay(10, Cancellation);
            Dispatcher.UIThread.RunJobs();
        }
        Assert.True(condition());
    }
}
