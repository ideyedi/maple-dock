using System.Text.Json.Nodes;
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
using MapleDock.App.Enhancement;
using MapleDock.App.Growth;
using MapleDock.App.News;
using MapleDock.App.Settings;
using MapleDock.App.Shared;
using MapleDock.App.Update;
using MapleDock.Core.Models;
using MapleDock.Core.Storage;
using MapleDock.Core.Update;

namespace MapleDock.Tests.App;

/// <summary>키보드로 쓸 때 초점이 자리를 지키는지 창에서 본다.</summary>
public class FocusTests : StoreTests
{
    private static readonly GameDate Last = GameDate.LatestRecorded(DateTimeOffset.UtcNow);

    [AvaloniaFact]
    public async Task 월드_목록을_화살표로_끝까지_옮긴다()
    {
        var (app, window) = await OpenWindow();
        var list = window.GetVisualDescendants().OfType<ListBox>().Single(list => list.Name == "List");
        list.SelectedIndex = 0;
        Dispatcher.UIThread.RunJobs();
        list.ContainerFromIndex(0)!.Focus();
        foreach (var world in new[] { "스카니아", "크로아" })
        {
            Press(window, PhysicalKey.ArrowDown);
            Assert.Equal(world, Assert.IsType<WorldItem>(app.Main.Selected).Name);
            Assert.Equal(app.Main.Selected, Assert.IsType<ListBoxItem>(Focused(window)).DataContext);
        }
        window.Close();
    }

    [AvaloniaFact]
    public async Task 캐릭터_화면의_버튼을_키보드로_눌러도_초점이_그_자리에_남는다()
    {
        var (app, window) = await OpenWindow(new StubTransport(address => address.Resource() switch
        {
            "skill" => (200, $$"""{"character_skill":[{"skill_name":"가 {{address.Query("character_skill_grade")}}","skill_level":1},{"skill_name":"나 {{address.Query("character_skill_grade")}}","skill_level":1}]}"""),
            "character-state" => (200, """{"boss_contents":[{"content_name":"시험 보스","contents_period_type":"weekly"}]}"""),
            "pet-equipment" or "cashitem-equipment" => (200, "{}"),
            _ => Server.Answer(address),
        }));
        app.Main.Selected = app.Row("시험하나");
        var model = Assert.IsType<CharacterModel>(app.Main.Detail);
        await Until(() => !model.IsRefreshing && model.Basic is not null);

        await PressAndKeep(window, "새로고침");
        await PressAndKeep(window, "장비");
        await PressAndKeep(window, "프리셋 2");
        foreach (var slot in new[] { "모자", "망토" })
        {
            await PressAndKeep(window, button => button.Tag is string tag && tag == slot);
        }
        await PressAndKeep(window, "스킬");
        await Until(() => !model.IsRefreshing && Buttons(window).Any(button => button.Tag is Skill));
        await PressAndKeep(window, "5차");
        var skill = Buttons(window).Last(button => button.Tag is Skill).Tag;
        await PressAndKeep(window, button => Equals(button.Tag, skill));
        await PressAndKeep(window, "만료");
        await Until(() => Buttons(window).Any(button => Name(button).StartsWith("펫 (", StringComparison.Ordinal)));
        await PressAndKeep(window, button => Name(button).StartsWith("펫 (", StringComparison.Ordinal));
        await PressAndKeep(window, "일정");
        await Until(() => !model.IsRefreshing && Buttons(window).Any(button => Name(button) == "주간"));
        await PressAndKeep(window, "주간");
        await PressAndKeep(window, "성장");
        await Until(() => Buttons(window).Any(button => Name(button) == HistoryRange.All.Title()));
        await PressAndKeep(window, HistoryRange.All.Title());
        await PressAndKeep(window, "프리셋 1");
        window.Close();
    }

    [AvaloniaFact]
    public async Task 지난_날짜는_끝에_닿으면_옆_버튼으로_닫으면_탭으로_간다()
    {
        var (app, window) = await OpenWindow();
        app.Main.Selected = app.Row("시험하나");
        var model = Assert.IsType<CharacterModel>(app.Main.Detail);
        await Until(() => !model.IsRefreshing && model.Basic is not null);
        await PressAndKeep(window, "기록");
        await Until(() => Buttons(window).Any(button => Equals(button.Tag, Last)));

        // 이날 보기는 개요로 옮겨 가며 사라진다.
        await Press(window, button => Equals(button.Tag, Last));
        await Until(() => FocusedName(window) == "개요" && model.ShowsDayBar);
        await PressAndKeep(window, "앞 기록");
        await Press(window, "앞 기록");
        await Until(() => FocusedName(window) == "뒤 기록");
        await PressAndKeep(window, "뒤 기록");
        await Press(window, "최신 값 보기");
        await Until(() => FocusedName(window) == "개요" && !model.ShowsDayBar);
        window.Close();
    }

    [AvaloniaFact]
    public async Task 카드의_별을_누르면_차례가_바뀌어도_그_캐릭터의_별에_남는다()
    {
        var (app, window) = await OpenWindow();
        app.Main.Selected = app.Main.Worlds[0];
        Dispatcher.UIThread.RunJobs();
        var ocid = app.Main.Items[^1].Character.Ocid;
        await PressAndKeep(window, button => button.Classes.Contains("star") && Equals(button.Tag, ocid));
        Assert.Equal(ocid, app.Main.Items[0].Character.Ocid);
        Assert.Equal("대표 캐릭터 해제", FocusedName(window));
        window.Close();
    }

    [AvaloniaFact]
    public async Task 받는_동안_꺼지는_버튼은_다_받은_뒤에_초점을_되찾는다()
    {
        var checking = new TaskCompletionSource<AppRelease?>();
        var (app, window) = await OpenWindow(update: new UpdateModel(new Version(1, 0, 0), new AppSettings { UpdateCheckedOn = DateOnly.FromDateTime(DateTime.Now) }, () => checking.Task));
        await PressAndKeep(window, "불러오기");
        app.Main.Selected = app.PageRow(Destination.News);
        var news = Assert.IsType<NewsModel>(app.Main.Detail);
        await Until(() => news.FetchedText.Length > 0);
        await PressAndKeep(window, "새로고침");

        app.Main.Selected = app.PageRow(Destination.Settings);
        await Press(window, "새 버전 확인");
        await Until(() => Focused(window) is null);
        checking.SetResult(null);
        await Until(() => FocusedName(window) == "새 버전 확인");
        window.Close();
    }

    [AvaloniaFact]
    public async Task 키_삭제를_묻고_그만두는_동안_초점이_짝에게_간다()
    {
        var (app, window) = await OpenWindow();
        app.Main.Selected = app.PageRow(Destination.Settings);
        foreach (var (ask, cancel) in new[] { ("삭제", "취소"), ("옥션 로그인 지우기", "취소") })
        {
            await Press(window, ask);
            await Until(() => FocusedName(window) == cancel);
            Press(window, PhysicalKey.Enter);
            await Until(() => FocusedName(window) == ask);
        }
        window.Close();
    }

    /// <summary>받기를 누르면 멈추기로, 멈추면 받기로, 다 받으면 고른 기간으로 간다. 받는 동안에는 받기를 누르라는 안내가 없다.</summary>
    [AvaloniaTheory]
    [InlineData(false), InlineData(true)]
    public async Task 받기와_멈추기_사이로_초점이_옮겨_간다(bool isGrowth)
    {
        using var answer = new SemaphoreSlim(0);
        var isHeld = false;
        var (app, window) = await OpenWindow(new StubTransport(address =>
        {
            // 처음 화면을 여는 호출은 붙잡지 않는다.
            if (Volatile.Read(ref isHeld)) answer.Wait(TimeSpan.FromSeconds(20), Cancellation);
            return Server.Answer(address);
        }), hasRecords: false);
        var (fetch, period, title) = isGrowth ? ("기록 채우기", "30일", "저장된 과거 기록이 없습니다") : ("이력 받기", "7일", "받아 둔 강화 이력이 없습니다");
        if (isGrowth)
        {
            app.Main.Selected = app.Row("시험하나");
            var model = Assert.IsType<CharacterModel>(app.Main.Detail);
            await Until(() => !model.IsRefreshing && model.Basic is not null);
            await PressAndKeep(window, "성장");
            await PressAndKeep(window, period);
        }
        else app.Main.Selected = app.PageRow(Destination.Enhancement);
        await Until(() => Buttons(window).Any(button => Name(button) == fetch) && Shows(title));

        Volatile.Write(ref isHeld, true);
        await Press(window, fetch);
        await Until(() => FocusedName(window) == "멈추기");
        Assert.False(Shows(title));
        Press(window, PhysicalKey.Enter);
        answer.Release(10);
        // 성장은 멈추기 전에 받은 하루가 저장돼 차트가 나온다.
        await Until(() => FocusedName(window) == fetch && (isGrowth || Shows(title)));

        Volatile.Write(ref isHeld, false);
        answer.Release(1000);
        Press(window, PhysicalKey.Enter);
        await Until(() => FocusedName(window) == period, 1500);
        Assert.DoesNotContain(Buttons(window), button => Name(button) == fetch);
        window.Close();

        bool Shows(string text) => window.GetVisualDescendants().OfType<TextBlock>().Any(block => block.Text == text && block.IsEffectivelyVisible);
    }

    /// <summary>저절로 꺼졌다 켜지는 버튼에서 옆 버튼으로 옮기면, 다음에 누르는 것이 달라진다.</summary>
    [AvaloniaFact]
    public async Task 누르지_않았는데_꺼진_버튼에서는_옆_버튼으로_옮기지_않는다()
    {
        var button = new Button { Content = "하나" };
        var group = new StackPanel { Children = { button, new Button { Content = "둘" } } };
        FocusKeeper.SetIsGroup(group, true);
        var window = new Window { Content = group };
        FocusKeeper.Attach(window);
        window.Show();
        Press(window, PhysicalKey.Tab);
        Assert.Equal("하나", FocusedName(window));
        button.IsEnabled = false;
        await Settle();
        Assert.Null(Focused(window));
        // 눌러서 꺼졌으면 옮긴다.
        button.IsEnabled = true;
        button.Click += (_, _) => button.IsEnabled = false;
        button.Focus();
        Press(window, PhysicalKey.Space);
        await Until(() => FocusedName(window) == "둘");
        window.Close();
    }

    [AvaloniaFact]
    public async Task 받는_동안_굴려_내려갔으면_보던_자리를_지킨다()
    {
        var button = new Button { Content = "하나" };
        var group = new StackPanel { Children = { button, new Button { Content = "둘" } } };
        FocusKeeper.SetIsGroup(group, true);
        var scroller = new ScrollViewer { Content = new StackPanel { Children = { group, new Border { Height = 5000 } } } };
        var window = new Window { Width = 400, Height = 300, Content = scroller };
        FocusKeeper.Attach(window);
        window.Show();
        button.Click += (_, _) =>
        {
            button.IsVisible = false;
            scroller.Offset = new Vector(0, 2000);
        };
        await Press(window, "하나");
        await Settle();
        Assert.Equal((null, 2000), (Focused(window), scroller.Offset.Y));
        window.Close();
    }

    [AvaloniaFact]
    public async Task 마우스로_누르면_초점을_옮기지_않는다()
    {
        var (app, window) = await OpenWindow();
        app.Main.Selected = app.PageRow(Destination.Enhancement);
        await Until(() => Buttons(window).Any(button => Name(button) == "30일"));
        var button = Buttons(window).Single(button => Name(button) == "30일");
        var center = button.TranslatePoint(new Rect(button.Bounds.Size).Center, window)!.Value;
        window.MouseDown(center, MouseButton.Left);
        window.MouseUp(center, MouseButton.Left);
        Assert.Equal(EnhancementPeriod.Month, Assert.IsType<EnhancementModel>(app.Main.Detail).Period);
        await Settle();
        Assert.Null(Focused(window));
        window.Close();
    }

    /// <summary>캐릭터 셋을 불러온 창. 시험하나에는 사흘 치 기록이 있다.</summary>
    private async Task<(TestApp App, MainWindow Window)> OpenWindow(StubTransport? server = null, bool hasRecords = true, UpdateModel? update = null)
    {
        var store = Open();
        for (var day = Last.AddDays(-2); hasRecords && day <= Last; day = day.AddDays(1))
        {
            await store.SaveRecordAsync(Stub.Fixture("basic"), CharacterResource.Basic, "ocid-1", day);
            await store.SaveRecordAsync(Stub.Fixture("stat"), CharacterResource.Stat, "ocid-1", day);
            // 마지막 날만 다른 프리셋이라 성장에서 프리셋을 고를 수 있다.
            var gear = JsonNode.Parse(Stub.FixtureText("item-equipment"))!;
            gear["preset_no"] = day == Last ? 2 : 1;
            await store.SaveRecordAsync(Stub.Utf8(gear.ToJsonString()), CharacterResource.ItemEquipment, "ocid-1", day);
        }
        var app = new TestApp(store, new MemoryKeyStore("dummy"), server ?? Server.Fixtures(), new AppSettings { Account = "account" }, update);
        var window = new MainWindow { DataContext = app.Main };
        window.Show();
        await Until(() => app.Library.Characters.Count == 3 && !app.Library.IsLoading && app.Main.Selected is not null);
        return (app, window);
    }

    private static List<Button> Buttons(Window window) => [.. window.GetVisualDescendants().OfType<Button>().Where(button => button.IsEffectivelyVisible)];

    private static string Name(Button button) => AutomationProperties.GetName(button) ?? button.Content as string ?? "";

    private static object? Focused(Window window) => window.FocusManager?.GetFocusedElement();

    /// <summary>초점 테두리가 보이는 버튼의 이름. 테두리가 없으면 null.</summary>
    private static string? FocusedName(Window window) => Focused(window) is Button button && button.Classes.Contains(":focus-visible") ? Name(button) : null;

    private static void Press(Window window, PhysicalKey key)
    {
        window.KeyPressQwerty(key, RawInputModifiers.None);
        window.KeyReleaseQwerty(key, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
    }

    private static Task Press(Window window, string name) => Press(window, button => Name(button) == name);

    private static async Task Press(Window window, Func<Button, bool> wanted)
    {
        await Until(() => Buttons(window).Any(button => wanted(button) && button.IsEffectivelyEnabled));
        Buttons(window).First(wanted).Focus(NavigationMethod.Tab);
        Press(window, PhysicalKey.Enter);
    }

    private static Task PressAndKeep(Window window, string name) => PressAndKeep(window, button => Name(button) == name);

    /// <summary>누른 뒤 같은 버튼에 테두리와 함께 초점이 있고, 화면이 다 바뀐 뒤에도 그대로다.</summary>
    private static async Task PressAndKeep(Window window, Func<Button, bool> wanted)
    {
        await Press(window, wanted);
        await Until(IsKept);
        await Settle();
        await Until(IsKept);

        bool IsKept() => FocusedName(window) is not null && wanted((Button)Focused(window)!);
    }

    /// <summary>뒤늦게 옮겨 가는 것이 있으면 드러날 만큼 기다린다.</summary>
    private static async Task Settle()
    {
        for (var i = 0; i < 10; i++)
        {
            await Task.Delay(10, Cancellation);
            Dispatcher.UIThread.RunJobs();
        }
    }

    private static async Task Until(Func<bool> condition, int tries = 300, [System.Runtime.CompilerServices.CallerArgumentExpression(nameof(condition))] string? text = null, [System.Runtime.CompilerServices.CallerLineNumber] int line = 0)
    {
        for (var i = 0; i < tries && !condition(); i++)
        {
            await Task.Delay(10, Cancellation);
            Dispatcher.UIThread.RunJobs();
        }
        Assert.True(condition(), $"{line}: {text}");
    }
}
