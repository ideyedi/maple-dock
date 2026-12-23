using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using MapleDock.App;
using MapleDock.App.Auction;
using MapleDock.App.Characters;
using MapleDock.App.Settings;
using MapleDock.App.Shared;

namespace MapleDock.Tests.App;

public class ErrorNoticeTests : StoreTests
{
    private readonly List<string> opened = [];
    private readonly Queue<Action> posted = [];
    private bool opens = true;

    /// <summary>시험마다 새로 만들고 끝나면 지우는 폴더 안의 기록 파일.</summary>
    private ErrorLog Log() => new(Path.Combine(Path.GetDirectoryName(File)!, "error.log"));

    /// <summary>파일은 열지 않고 적어만 두며, 화면 스레드로 넘기는 일은 <see cref="RunPosted"/> 에서 한다.</summary>
    private ErrorNotice Notice(ErrorLog log) => new(log, path =>
    {
        opened.Add(path);
        return opens;
    }, posted.Enqueue);

    private void RunPosted()
    {
        while (posted.TryDequeue(out var action)) action();
    }

    private static InvalidOperationException Failure() => new("시험 오류");

    [Fact]
    public void 기록이_없으면_없다고_하고_열_것도_없다()
    {
        var notice = Notice(Log());
        Assert.False(notice.HasNew);
        Assert.False(notice.HasRecord);
        Assert.Equal("기록된 오류가 없습니다", notice.RecordText);
        Assert.False(notice.OpenCommand.CanExecute(null));
    }

    [Fact]
    public void 지난_실행의_기록은_설정에만_보이고_알리지_않는다()
    {
        var log = Log();
        log.Write("화면", Failure());
        var at = new DateTime(2026, 12, 21, 14, 30, 0, DateTimeKind.Local);
        System.IO.File.SetLastWriteTime(log.Path, at);

        var notice = Notice(log);
        Assert.False(notice.HasNew);
        Assert.Equal("마지막 기록 2026년 12월 21일 14:30", notice.RecordText);
        notice.OpenCommand.Execute(null);
        Assert.Equal([log.Path], opened);
        Assert.Null(notice.OpenError);
    }

    [Fact]
    public void 잇달아_난_오류는_한_번에_모아_건수로만_알린다()
    {
        var log = Log();
        var notice = Notice(log);
        var changes = 0;
        notice.PropertyChanged += (_, change) => changes += change.PropertyName == nameof(ErrorNotice.NewCount) ? 1 : 0;
        for (var i = 0; i < 5; i++) log.Write("화면", Failure());
        Assert.Single(posted);
        Assert.False(notice.HasNew);

        RunPosted();
        Assert.Equal("처리하지 못한 오류 5건", notice.NewText);
        Assert.Equal(1, changes);
        Assert.True(notice.OpenCommand.CanExecute(null));

        // 넘긴 뒤에 난 것은 이어서 센다.
        log.Write("백그라운드 작업", Failure());
        RunPosted();
        Assert.Equal(6, notice.NewCount);

        // 기록을 열어 봤으면 알림을 거두고, 새로 나면 하나부터 다시 센다.
        notice.OpenCommand.Execute(null);
        Assert.False(notice.HasNew);
        log.Write("화면", Failure());
        RunPosted();
        Assert.Equal(1, notice.NewCount);
    }

    [Fact]
    public void 여러_스레드에서_나도_빠뜨리지_않는다()
    {
        var log = Log();
        var queue = new System.Collections.Concurrent.ConcurrentQueue<Action>();
        var notice = new ErrorNotice(log, _ => true, queue.Enqueue);
        Parallel.For(0, 50, _ => log.Write("백그라운드 작업", Failure()));
        while (queue.TryDequeue(out var action)) action();
        Assert.Equal(50, notice.NewCount);
    }

    [Fact]
    public void 열지_못하면_알리고_파일이_없어졌으면_없다고_한다()
    {
        var log = Log();
        log.Write("화면", Failure());
        var notice = Notice(log);
        opens = false;
        notice.OpenCommand.Execute(null);
        Assert.StartsWith("열지 못했습니다", notice.OpenError);

        System.IO.File.Delete(log.Path);
        notice.OpenCommand.Execute(null);
        Assert.Single(opened);
        Assert.False(notice.HasRecord);
        Assert.Null(notice.OpenError);
    }

    [AvaloniaFact]
    public void 오류를_넘기면_사이드바에_줄_하나가_뜨고_누르면_설정의_기록_칸이_보인다()
    {
        var log = Log();
        // 여기서는 실제로 화면 스레드에 넘기는 길을 지난다.
        var notice = new ErrorNotice(log, path =>
        {
            opened.Add(path);
            return true;
        });
        var app = new TestApp(Open(), new MemoryKeyStore(), Server.Fixtures(), errors: notice);
        // 오류 기록 칸이 처음에는 가려질 만큼 낮은 창.
        var window = new Window { Width = 1040, Height = 420, Content = new Shell { DataContext = app.Main } };
        window.DataTemplates.AddRange(new MainWindow().DataTemplates);
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var line = Find<Button>(window, "ErrorNoticeButton")!;
        Assert.False(line.IsVisible);

        for (var i = 0; i < 3; i++) log.Write("화면", Failure());
        Dispatcher.UIThread.RunJobs();
        Assert.True(line.IsVisible);
        Assert.Contains(line.GetVisualDescendants().OfType<TextBlock>(), text => text.Text == "처리하지 못한 오류 3건");

        line.Command!.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(app.PageRow(Destination.Settings), app.Main.Selected);
        Assert.False(line.IsVisible);
        Assert.True(IsShown(window, Find<Button>(window, "OpenErrorsButton")!));

        // 설정을 보는 동안 또 나면 다시 뜬다. 눌러도 쓰고 있던 입력은 남는다.
        var settings = Assert.IsType<SettingsModel>(app.Main.Detail);
        settings.KeyText = "쓰던 것";
        window.GetVisualDescendants().OfType<SettingsView>().Single().FindControl<TextBox>("KeyBox")!.BringIntoView();
        Dispatcher.UIThread.RunJobs();
        Assert.False(IsShown(window, Find<Button>(window, "OpenErrorsButton")!));
        log.Write("화면", Failure());
        Dispatcher.UIThread.RunJobs();
        Assert.True(line.IsVisible);
        line.Command!.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.False(line.IsVisible);
        Assert.Same(settings, app.Main.Detail);
        Assert.Equal("쓰던 것", settings.KeyText);
        var open = Find<Button>(window, "OpenErrorsButton")!;
        Assert.True(IsShown(window, open));

        open.Command!.Execute(null);
        Assert.Equal([log.Path], opened);
        window.Close();
    }

    [AvaloniaFact]
    public void 기록이_없으면_설정에_여는_단추가_없다()
    {
        var access = new ApiAccess(new MemoryKeyStore(), new MemoryUsageStore(), new AppSettings());
        var model = new SettingsModel(access, new AuctionModel(new FakeBrowsers()), TestApp.NoUpdate(), Notice(Log()));
        var window = new Window { Width = 700, Height = 900, Content = new SettingsView { DataContext = model } };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("기록된 오류가 없습니다", Find<TextBlock>(window, "ErrorRecordText")!.Text);
        Assert.False(Find<Button>(window, "OpenErrorsButton")!.IsVisible);
        window.Close();
    }

    private static bool IsShown(Window window, Control control)
    {
        var top = control.TranslatePoint(default, window)!.Value.Y;
        return top >= 0 && top + control.Bounds.Height <= window.Height;
    }

    private static T? Find<T>(Window window, string name) where T : Control =>
        window.GetVisualDescendants().OfType<T>().FirstOrDefault(control => control.Name == name);
}
