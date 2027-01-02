using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using MapleDock.App;
using MapleDock.App.Characters;
using MapleDock.App.News;
using MapleDock.App.Settings;
using MapleDock.Core.Models;
using MapleDock.Core.OpenApi;

namespace MapleDock.Tests.App;

public class NewsModelTests : StoreTests
{
    private const string Event = """{"event_notice":[{"title":"시험 이벤트","url":"https://maplestory.nexon.com/News/Event/1","date":"2026-12-17T10:00+09:00"},{"title":"주소 없는 이벤트","url":"https://example.com/"}]}""";
    private const string Update = """{"update_notice":[{"title":"시험 업데이트","url":"https://maplestory.nexon.com/News/Update/1","date":"2026-12-17T10:00+09:00"}]}""";
    private const string Notice = """{"notice":[]}""";

    /// <summary>이름마다 정한 답. 바꾸면 다음 호출부터 쓴다.</summary>
    private readonly Dictionary<string, (int, string)> answers = new()
    {
        ["notice-event"] = (200, Event),
        ["notice-update"] = (200, Update),
        ["notice"] = (200, Notice),
    };

    [Fact]
    public async Task 화면을_열_때만_세_건을_받고_15분_안에는_다시_부르지_않는다()
    {
        var server = Server();
        var app = new TestApp(Open(), new MemoryKeyStore("dummy"), server);
        await app.Main.OpenAsync();
        Assert.Empty(Called(server));

        app.Main.Selected = app.PageRow(Destination.News);
        var model = Assert.IsType<NewsModel>(app.Main.Detail);
        // 화면 스레드가 없어 모델과 나란히 돈다. 다 받았는지는 모델이 맨 끝에 적는 조회 시각으로 본다.
        await Until(() => model.FetchedText.Length > 0);
        Assert.Equal(["notice-event", "notice-update", "notice"], Called(server));
        Assert.Equal(["시험 이벤트", "주소 없는 이벤트"], model.Events!.Rows.Select(row => row.Title));
        Assert.Equal((null, null), (model.Events.Text, model.EmptyGuide));
        Assert.Equal(("시험 업데이트", 0, "공지가 없습니다"), (Assert.Single(model.Updates!.Rows).Title, model.Notices!.Rows.Count, model.Notices.Text));
        Assert.EndsWith(" 조회", model.FetchedText);

        app.Main.Selected = app.PageRow(Destination.Settings);
        app.Main.Selected = app.PageRow(Destination.News);
        await Until(() => !model.IsRefreshing);
        Assert.Same(model, app.Main.Detail);
        Assert.Equal((3, null), (Called(server).Count, model.Notice));

        // F5 도 부르지 않고 까닭만 알린다.
        Assert.True(app.Main.RefreshShown());
        await Until(() => model.Notice is not null);
        Assert.Equal((3, NoticeList.StillRecent), (Called(server).Count, model.Notice));
    }

    [Fact]
    public async Task 받은_지_15분이_지나면_다시_받고_실패하면_앞서_받은_것을_남긴다()
    {
        var server = Server();
        var model = await Model(server);
        await model.LoadAsync(DateTimeOffset.UtcNow.AddMinutes(-16));
        var fetched = model.FetchedText;
        foreach (var name in answers.Keys) answers[name] = (400, Stub.Error("OPENAPI00010"));
        await model.RefreshCommand.ExecuteAsync(null);
        // 점검이면 나머지를 부르지 않는다.
        Assert.Equal(4, Called(server).Count);
        Assert.Equal(("넥슨 점검 중입니다.", fetched, "시험 이벤트"), (model.Notice, model.FetchedText, model.Events!.Rows[0].Title));

        answers["notice-event"] = (200, """{"event_notice":[]}""");
        answers["notice-update"] = (200, Update);
        answers["notice"] = (200, "{}");
        await model.LoadAsync();
        Assert.Equal("진행 중인 이벤트 공지가 없습니다", model.Events!.Text);
        Assert.Equal((NoticeList.PartlyFailed, "공지가 없습니다"), (model.Notice, model.Notices!.Text));
    }

    [Theory]
    [InlineData(400, "OPENAPI00004")]
    [InlineData(400, "OPENAPI00009")]
    [InlineData(200, null)]
    public async Task 하나만_실패하면_그_카드에만_받지_못했다고_적고_다시_열면_그것만_받는다(int status, string? code)
    {
        answers["notice-event"] = (status, code is null ? """{"events":[]}""" : Stub.Error(code));
        var server = Server();
        var model = await Model(server);
        await model.LoadAsync();
        Assert.Equal(3, Called(server).Count);
        Assert.Equal(("받지 못했습니다", null, "공지가 없습니다"), (model.Events!.Text, model.Updates!.Text, model.Notices!.Text));
        Assert.Equal(NoticeList.PartlyFailed, model.Notice);

        answers["notice-event"] = (200, Event);
        await model.LoadAsync();
        Assert.Equal((4, 2, null), (Called(server).Count, model.Events!.Rows.Count, model.Notice));
    }

    [Fact]
    public async Task 받는_동안_또_눌러도_한_번만_받는다()
    {
        using var isReady = new ManualResetEventSlim();
        var server = new StubTransport(address =>
        {
            isReady.Wait(Limit, Cancellation);
            return answers[address.Resource()];
        });
        var model = await Model(server);
        var loading = model.LoadAsync();
        Assert.Equal((true, "불러오는 중", "소식을 불러오는 중"), (model.IsRefreshing, model.RefreshText, model.EmptyGuide?.Title));
        Assert.False(model.RefreshCommand.CanExecute(null));
        await model.LoadAsync();
        isReady.Set();
        await loading;
        Assert.Equal((3, null), (server.Requests.Count, model.EmptyGuide));
        Assert.True(model.RefreshCommand.CanExecute(null));
    }

    [Fact]
    public async Task 날이_바뀐_뒤에_열면_부르지_않고도_남은_날을_다시_센다()
    {
        answers["notice-event"] = (200, """{"event_notice":[{"title":"시험 이벤트","date_event_end":"2026-12-26T23:59+09:00"}]}""");
        var server = Server();
        var model = await Model(server);
        var beforeMidnight = new DateTimeOffset(2026, 12, 24, 23, 55, 0, TimeSpan.FromHours(9));
        await model.LoadAsync(beforeMidnight);
        Assert.Equal("D-2", Assert.Single(model.Events!.Rows).Badge);
        await model.LoadAsync(beforeMidnight.AddMinutes(10));
        Assert.Equal(("D-1", 3), (Assert.Single(model.Events!.Rows).Badge, Called(server).Count));
    }

    [AvaloniaFact]
    public async Task 켜_둔_채_날이_바뀌면_부르지_않고_남은_날을_다시_센다()
    {
        var now = DateTimeOffset.UtcNow;
        answers["notice-event"] = (200, $$"""{"event_notice":[{"title":"시험 이벤트","date_event_end":"{{GameDate.Containing(now)}}T00:00+09:00"}]}""");
        var server = Server();
        var app = new TestApp(Open(), new MemoryKeyStore("dummy"), server);
        var window = new MainWindow { DataContext = app.Main };
        window.Show();
        await Until(() => app.Main.Selected is not null);
        app.Main.Selected = app.PageRow(Destination.News);
        var model = Assert.IsType<NewsModel>(app.Main.Detail);
        await Until(() => model.FetchedText.Length > 0);
        Assert.True(Shows("오늘 끝남"));
        // 달라진 것이 없으면 줄을 새로 놓지 않는다.
        var events = model.Events;
        await app.Main.RefreshOldScheduleAsync();
        Assert.Same(events, model.Events);

        await app.Main.RefreshIfDayChangedAsync(now.AddDays(1));
        Assert.True(Shows("끝남"));
        // 창으로 돌아올 때도 지금에 맞춰 다시 센다.
        await app.Main.RefreshOldScheduleAsync();
        Assert.True(Shows("오늘 끝남"));
        Assert.Equal(3, Called(server).Count);
        window.Close();

        bool Shows(string text)
        {
            Dispatcher.UIThread.RunJobs();
            return window.GetVisualDescendants().OfType<TextBlock>().Any(block => block.Text == text);
        }
    }

    [Fact]
    public async Task 키가_없으면_부르지_않고_키를_넣으라고_한다()
    {
        var server = Server();
        var app = new TestApp(Open(), new MemoryKeyStore("dummy"), server);
        await app.Main.OpenAsync();
        app.Main.Selected = app.PageRow(Destination.News);
        var model = Assert.IsType<NewsModel>(app.Main.Detail);
        await Until(() => model.FetchedText.Length > 0);

        app.Main.Selected = app.PageRow(Destination.Settings);
        await app.Access.DeleteKeyAsync();
        await model.LoadAsync();
        Assert.Equal("내 API 키가 필요합니다", model.EmptyGuide!.Title);
        Assert.False(model.RefreshCommand.CanExecute(null));
        Assert.Equal(3, Called(server).Count);
    }

    [Fact]
    public async Task 지난번에_연_뒤에_등록된_글을_켜_둔_동안_표시하고_다음에_켜면_없앤다()
    {
        var path = Path.Combine(Path.GetDirectoryName(File)!, "settings.json");
        var now = new DateTimeOffset(2026, 12, 24, 12, 0, 0, TimeSpan.FromHours(9));
        async Task<NewsModel> Start() => await Model(Server(), AppSettings.Load(path));
        static (string?, string?) New(NewsModel model) => (model.Events!.NewText, model.Updates!.NewText);

        // 처음 연 사람에게는 표시하지 않고, 켜 둔 동안 더 올라온 것부터 표시한다.
        var model = await Start();
        await model.LoadAsync(now);
        Assert.Equal((null, null), New(model));
        answers["notice-update"] = (200, Posts("update_notice", ("더 올라온 글", "2026-12-24T11:00+09:00"), ("시험 업데이트", "2026-12-17T10:00+09:00")));
        await model.LoadAsync(now.AddMinutes(16));
        Assert.Equal((null, "새 글 1"), New(model));

        // 다음에 켜면 지난번의 표시는 없고 그 뒤의 것만 있다.
        answers["notice-update"] = (200, Posts("update_notice", ("또 올라온 글", "2026-12-24T11:30+09:00"), ("더 올라온 글", "2026-12-24T11:00+09:00"), ("시험 업데이트", "2026-12-17T10:00+09:00")));
        model = await Start();
        await model.LoadAsync(now.AddHours(1));
        Assert.Equal([true, false, false], model.Updates!.Rows.Select(row => row.IsNew));
        // 다른 화면에 다녀와도 남고, 켜 둔 채 날이 바뀐 뒤에 열면 없어진다.
        await model.LoadAsync(now.AddHours(1).AddMinutes(1));
        Assert.Equal((null, "새 글 1"), New(model));
        model.Recount(now.AddDays(1));
        Assert.Equal((null, "새 글 1"), New(model));
        await model.LoadAsync(now.AddDays(1));
        Assert.Equal((null, null), New(model));
    }

    [Fact]
    public async Task 받지_못했거나_비어_온_목록은_지난번에_본_것을_바꾸지_않는다()
    {
        var settings = new AppSettings();
        var now = DateTimeOffset.UtcNow;
        await (await Model(Server(), settings)).LoadAsync(now);
        var saved = new Dictionary<string, DateTimeOffset>(settings.NewsSeen);
        Assert.Equal(["notice-event", "notice-update"], saved.Keys);

        answers["notice-event"] = (400, Stub.Error("OPENAPI00009"));
        answers["notice-update"] = (200, """{"update_notice":[]}""");
        await (await Model(Server(), settings)).LoadAsync(now);
        Assert.Equal(saved, settings.NewsSeen);
        // 글이 내려가 목록이 옛것뿐이어도 뒤로 가지 않는다.
        answers["notice-update"] = (200, Posts("update_notice", ("옛 글", "2026-12-01T10:00+09:00")));
        await (await Model(Server(), settings)).LoadAsync(now);
        Assert.Equal(saved, settings.NewsSeen);
    }

    [Fact]
    public async Task 키를_지우면_지난번에_본_것도_지우고_처음_연_것과_같다()
    {
        var settings = new AppSettings { NewsSeen = { ["notice-update"] = DateTimeOffset.UnixEpoch } };
        var app = new TestApp(Open(), new MemoryKeyStore("dummy"), Server(), settings);
        await app.Access.LoadAsync();
        var model = new NewsModel(app.Access, settings);
        await model.LoadAsync();
        Assert.Equal("새 글 1", model.Updates!.NewText);
        await app.Access.DeleteKeyAsync();
        Assert.Empty(settings.NewsSeen);
        await app.Access.SaveAsync(ApiKey.Parse("dummy")!);
        await model.LoadAsync();
        Assert.Null(model.Updates!.NewText);
    }

    /// <summary>두지 않으면 줄의 첫 글자인 "새 글"을 숨어 있어도 모든 줄의 이름으로 읽는다.</summary>
    [AvaloniaFact]
    public async Task 화면_읽기는_줄을_제목으로_읽고_새_글이면_앞에_알린다()
    {
        answers["notice-update"] = (200, Posts("update_notice", ("더 올라온 글", "2026-12-24T11:00+09:00"), ("시험 업데이트", "2026-12-17T10:00+09:00")));
        var model = await Model(Server(), new AppSettings { NewsSeen = { ["notice-update"] = new DateTimeOffset(2026, 12, 17, 10, 0, 0, TimeSpan.FromHours(9)) } });
        await model.LoadAsync();
        var window = new Window { Width = 1000, Height = 800, Content = new NewsView { DataContext = model } };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(["새 글 더 올라온 글", "시험 업데이트"], window.GetVisualDescendants().OfType<HyperlinkButton>()
            .Where(row => row.DataContext is NoticeRow && model.Updates!.Rows.Contains(row.DataContext)).Select(AccessibleNameTests.Name));
        window.Close();
    }

    private static string Posts(string list, params (string Title, string Date)[] posts) =>
        System.Text.Json.JsonSerializer.Serialize(new Dictionary<string, object> { [list] = posts.Select(post => new { title = post.Title, date = post.Date }) });

    /// <summary>넥슨의 글만 눌러 열 수 있고, 좁으면 카드 둘이 세로로 쌓인다.</summary>
    [AvaloniaFact]
    public async Task 줄을_누르면_열_주소와_좁을_때의_배치()
    {
        var model = await Model(Server());
        await model.LoadAsync();
        var view = new NewsView { DataContext = model };
        var window = new Window { Content = view, Width = 1000, Height = 700 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var rows = view.GetVisualDescendants().OfType<HyperlinkButton>().Where(row => row.Classes.Contains("row")).ToList();
        Assert.Equal(
            [(new Uri("https://maplestory.nexon.com/News/Event/1"), true), (null, false), (new Uri("https://maplestory.nexon.com/News/Update/1"), true)],
            rows.Select(row => (row.NavigateUri, row.IsHitTestVisible && row.Focusable)));
        var notices = view.FindControl<ContentControl>("NoticesCard")!;
        Assert.Equal((1, 0), (Grid.GetColumn(notices), Grid.GetRow(notices)));
        window.Width = 600;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal((0, 1), (Grid.GetColumn(notices), Grid.GetRow(notices)));
        // 가장 좁은 창에서 옥션을 옆에 열었을 때의 폭. 부제가 잘리지 않고 다음 줄로 넘어간다.
        window.Width = 400;
        Dispatcher.UIThread.RunJobs();
        var subtitle = view.GetVisualDescendants().OfType<TextBlock>().Single(text => text.Text == NoticeList.Subtitle);
        Assert.InRange(subtitle.TextLayout.Width, 1, subtitle.Bounds.Width);
        window.Close();
    }

    private StubTransport Server() => new(address => answers.TryGetValue(address.Resource(), out var answer) ? answer : App.Server.Answer(address));

    private async Task<NewsModel> Model(StubTransport server, AppSettings? settings = null)
    {
        var app = new TestApp(Open(), new MemoryKeyStore("dummy"), server);
        await app.Access.LoadAsync();
        return new NewsModel(app.Access, settings ?? new AppSettings());
    }

    private static List<string> Called(StubTransport server) =>
        [.. server.Requests.Select(request => request.Address.Resource()).Where(name => name.StartsWith("notice", StringComparison.Ordinal))];
}
