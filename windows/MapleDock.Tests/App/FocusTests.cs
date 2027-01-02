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
using MapleDock.App.Dummy;
using MapleDock.App.Enhancement;
using MapleDock.App.Growth;
using MapleDock.App.Hexa;
using MapleDock.App.News;
using MapleDock.App.Overview;
using MapleDock.App.Settings;
using MapleDock.App.Shared;
using MapleDock.App.Update;
using MapleDock.App.WeeklyBoss;
using MapleDock.Core.Bosses;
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
        // 장비 탭에는 마지막에 본 화면이 없어 장비가 열린다.
        await PressAndKeep(window, "장비");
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

        // 누르면 사라지는 버튼이다. 일정에 목표 보스가 없어 보스의 제목으로 간다. 앞에서 본 일정이어도 그렇다.
        await PressAndKeep(window, "개요");
        await Press(window, NextBoss.Action);
        await Until(() => Focused(window) is TextBlock { Text: "보스" } && model.ActivePage == CharacterPage.Scheduler);
        await Settle();
        Assert.Equal("보스", Assert.IsType<TextBlock>(Focused(window)).Text);
        window.Close();
    }

    /// <summary>날이 바뀌면 배지가 달라져 탭이 새로 놓이고, 만료 탭도 새로 만들어진다.</summary>
    [AvaloniaFact]
    public async Task 보고_있는_동안_날이_바뀌어도_초점을_잃지_않는다()
    {
        var now = DateTimeOffset.UtcNow;
        var pets = $$"""{"pet_1_name":"가","pet_1_date_expire":"{{GameDate.Containing(now).AddDays(8)}}T23:59+09:00"}""";
        var isDown = false;
        var (app, window) = await OpenWindow(new StubTransport(address => isDown ? (500, "") : address.Resource() switch
        {
            "pet-equipment" => (200, pets),
            "cashitem-equipment" => (200, "{}"),
            _ => Server.Answer(address),
        }));
        app.Main.Selected = app.Row("시험하나");
        var model = Assert.IsType<CharacterModel>(app.Main.Detail);
        await Until(() => !model.IsRefreshing && model.Basic is not null);
        await PressAndKeep(window, "장비");
        await PressAndKeep(window, IsTab);
        await Until(() => !model.IsRefreshing && Buttons(window).Any(button => Name(button) == "펫 (1)"));
        isDown = true;
        var badge = Badge();
        await app.Main.RefreshIfDayChangedAsync(now.AddDays(1));
        Assert.NotEqual(badge, Badge());
        await Settle();
        await Until(() => FocusedName(window) is not null && IsTab((Button)Focused(window)!));

        // 창으로 돌아오면 지금에 맞춰 다시 센다. 고른 종류와 초점은 누른 버튼에 남는다.
        await PressAndKeep(window, "펫 (1)");
        await app.Main.RefreshOldScheduleAsync();
        Assert.Equal(badge, Badge());
        await Settle();
        await Until(() => FocusedName(window) == "펫 (1)");
        Assert.Contains("selected", ((Button)Focused(window)!).Classes);

        app.Main.Selected = app.PageRow(Destination.Enhancement);
        var enhancement = Assert.IsType<EnhancementModel>(app.Main.Detail);
        await Until(() => enhancement.CanFetch);
        await PressAndKeep(window, "7일");
        var plan = enhancement.Plan;
        await app.Main.RefreshIfDayChangedAsync(now.AddDays(1));
        await Until(() => enhancement.Plan != plan);
        await Settle();
        Assert.Equal("7일", FocusedName(window));
        window.Close();

        static bool IsTab(Button button) => button.Tag is CharacterPage.Expiration;
        string Badge() => model.PageTabs.Single(tab => tab.Page == CharacterPage.Equipment).Badge;
    }

    [AvaloniaFact]
    public async Task 지난_날짜는_끝에_닿으면_옆_버튼으로_닫으면_탭으로_간다()
    {
        var (app, window) = await OpenWindow();
        app.Main.Selected = app.Row("시험하나");
        var model = Assert.IsType<CharacterModel>(app.Main.Detail);
        await Until(() => !model.IsRefreshing && model.Basic is not null);
        await PressAndKeep(window, "성장");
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

    /// <summary>화면이 통째로 바뀌면 누른 버튼과 그 묶음이 함께 떨어져 나간다.</summary>
    [AvaloniaFact]
    public async Task 다른_화면을_여는_버튼을_누르면_열린_화면으로_초점이_간다()
    {
        var (app, window) = await OpenWindow();
        await Open().SaveDummyAsync("ocid-1", new SavedDummy(new DummyEntry("12조", "2분"), Last, null));
        app.Main.Selected = app.Main.Worlds[0];
        await Press(window, button => button.Classes.Contains("card") && button.DataContext is CharacterCard { Item.Character.Name: "시험하나" });
        await Until(() => app.Main.Detail is CharacterModel && FocusedName(window) == "개요");
        var model = (CharacterModel)app.Main.Detail!;
        await Until(() => !model.IsRefreshing && Buttons(window).Any(button => button.Name == "DpsHelpButton"));

        var help = Buttons(window).Single(button => button.Name == "DpsHelpButton");
        help.Focus(NavigationMethod.Tab);
        Press(window, PhysicalKey.Enter);
        await Until(() => help.Flyout!.IsOpen && Focused(window) is Button { Content: "허수딜 고치기" });
        Press(window, PhysicalKey.Enter);
        await Until(() => app.Main.Detail is DummyModel && FocusedName(window) == "저장");

        await Press(window, "개요 보기");
        await Until(() => app.Main.Detail is CharacterModel && FocusedName(window) == "개요");
        window.Close();
    }

    /// <summary>지나가기만 한 화면의 자료를 받지 않는다.</summary>
    [AvaloniaFact]
    public async Task 화살표는_탭과_그_안의_화면을_줄마다_따로_옮겨_다니기만_한다()
    {
        var server = Server.Fixtures();
        var (app, window) = await OpenWindow(server);
        app.Main.Selected = app.Row("시험하나");
        var model = Assert.IsType<CharacterModel>(app.Main.Detail);
        await Until(() => !model.IsRefreshing && model.Basic is not null);
        await PressAndKeep(window, "장비");
        var calls = server.Requests.Count;
        Assert.Equal(["스킬", "세팅", "성장", "일정", "개요", "장비"], Walk(PhysicalKey.ArrowRight, 6));
        Assert.Equal(["개요", "일정", "개요"], [.. Walk(PhysicalKey.ArrowLeft, 2), .. Walk(PhysicalKey.Home, 1)]);
        Buttons(window).Single(button => Name(button) == "심볼").Focus(NavigationMethod.Tab);
        Assert.Equal(["만료", "장비", "만료", "장비"], [.. Walk(PhysicalKey.ArrowRight, 2), .. Walk(PhysicalKey.End, 1), .. Walk(PhysicalKey.ArrowRight, 1)]);
        Assert.Equal((CharacterPage.Equipment, calls), (model.ActivePage, server.Requests.Count));
        window.Close();

        List<string> Walk(PhysicalKey key, int count) => [.. Enumerable.Range(0, count).Select(_ =>
        {
            Press(window, key);
            return FocusedName(window) ?? "";
        })];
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
        Assert.Equal("시험셋 즐겨찾기 해제", FocusedName(window));
        window.Close();
    }

    /// <summary>숨긴 카드는 별을 켜면 위의 목록으로 옮겨 간다. 카드가 많으면 옮겨 간 자리가 화면 밖이어도 보던 자리는 그대로다.</summary>
    [AvaloniaTheory]
    [InlineData(3), InlineData(60)]
    public async Task 숨긴_카드의_별을_누르면_옮겨_간_카드의_별에_남는다(int count)
    {
        var store = Open();
        for (var i = 0; i < count; i++) await store.SaveCharacterAsync(new SavedCharacter($"high-{i}", $"높음{i}", "스카니아", "비숍", 280, CharacterOrigin.Account));
        for (var i = 0; i < 3; i++) await store.SaveCharacterAsync(new SavedCharacter($"low-{i}", $"낮음{i}", "스카니아", "비숍", 240 - i, CharacterOrigin.Account));
        var app = new TestApp(store, new MemoryKeyStore(), Server.Fixtures());
        await app.Library.LoadAsync();
        app.Main.Selected = app.Main.Worlds[0];
        app.Main.ToggleHiddenCommand.Execute(null);
        var window = new MainWindow { DataContext = app.Main, Width = 1200, Height = 800 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var scroller = window.GetVisualDescendants().OfType<ScrollViewer>().Single(scroller => scroller.Name == "Scroller");
        var star = Buttons(window).Single(IsStar);
        star.BringIntoView();
        Dispatcher.UIThread.RunJobs();
        var offset = scroller.Offset;

        await PressAndKeep(window, IsStar);
        Assert.Equal("낮음1 즐겨찾기 해제", FocusedName(window));
        Assert.Equal("low-1", app.Main.Items[0].Character.Ocid);
        Assert.Equal((count > 3, offset), (offset.Y > 0, scroller.Offset));
        await PressAndKeep(window, IsStar);
        Assert.Equal("낮음1 즐겨찾기에 추가", FocusedName(window));
        window.Close();

        static bool IsStar(Button button) => button.Classes.Contains("star") && Equals(button.Tag, "low-1");
    }

    /// <summary>놓인 차례로 되돌리면 Enter 에 다른 캐릭터가 열린다.</summary>
    [AvaloniaFact]
    public async Task 줄의_차례가_바뀌어도_초점이_그_캐릭터의_줄에_남는다()
    {
        // 시험하나만 끝낸 보스여서 다 받으면 맨 뒤로 간다.
        var (app, window) = await OpenWindow(new StubTransport(address => address.Resource() == "character-state"
            ? (200, $$"""{"boss_contents":[{"content_name":"시험 보스","difficulty":"hard","cycle":"bossWeekly","complete_flag":"{{(address.Query("ocid") == "ocid-1" ? "true" : "false")}}"}]}""")
            : Server.Answer(address)));
        app.Main.Selected = app.PageRow(Destination.WeeklyBoss);
        var model = Assert.IsType<WeeklyBossModel>(app.Main.Detail);
        await model.Loading;
        model.PickAllCommand.Execute(true);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("ocid-1", model.Rows[0].Character.Ocid);
        Press(window, PhysicalKey.Tab);
        Assert.True(Buttons(window).First(button => button.Classes.Contains("row")).Focus(NavigationMethod.Tab));

        await model.FetchCommand.ExecuteAsync(null);
        Assert.Equal("ocid-1", model.Rows[^1].Character.Ocid);
        await Until(() => FocusedName(window) is not null);
        await Settle();
        Assert.Equal("ocid-1", Assert.IsType<WeeklyBossRow>(((Button)Focused(window)!).DataContext).Character.Ocid);
        window.Close();
    }

    /// <summary>카드는 뒤에서 받은 레벨로, 소식은 새 글로 차례가 바뀐다.</summary>
    [AvaloniaFact]
    public async Task 카드와_소식도_차례가_바뀌면_누르던_것에_남는다()
    {
        var old = """{"title":"옛 이벤트","url":"https://maplestory.nexon.com/News/Event/1"}""";
        var events = old;
        var (app, window) = await OpenWindow(new StubTransport(address => address.Resource() == "notice-event" ? (200, $$"""{"event_notice":[{{events}}]}""") : Server.Answer(address)));
        app.Main.Selected = app.Main.Worlds[0];
        Dispatcher.UIThread.RunJobs();
        var ocid = app.Main.Items[^1].Character.Ocid;
        Press(window, PhysicalKey.Tab);
        Assert.True(Buttons(window).Last(button => button.Classes.Contains("card")).Focus(NavigationMethod.Tab));
        app.Main.ToggleFavoriteCommand.Execute(ocid);
        Assert.Equal(ocid, app.Main.Items[0].Character.Ocid);
        await Settle();
        await Until(() => Focused(window) is Button { DataContext: CharacterCard card } button && button.Classes.Contains("card") && card.Item.Character.Ocid == ocid);

        app.Main.Selected = app.PageRow(Destination.News);
        var news = Assert.IsType<NewsModel>(app.Main.Detail);
        await Until(() => news.FetchedText.Length > 0 && Buttons(window).Any(IsOld));
        Assert.True(Buttons(window).Single(IsOld).Focus(NavigationMethod.Tab));
        events = $$"""{"title":"새 이벤트","url":"https://maplestory.nexon.com/News/Event/2"},{{old}}""";
        await news.LoadAsync(DateTimeOffset.UtcNow.AddMinutes(20));
        Assert.Equal(["새 이벤트", "옛 이벤트"], news.Events!.Rows.Select(row => row.Title));
        await Settle();
        await Until(() => Focused(window) is Button button && IsOld(button));
        window.Close();

        static bool IsOld(Button button) => button.DataContext is NoticeRow { Title: "옛 이벤트" };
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
        foreach (var (ask, cancel) in new[] { ("지우기", "취소"), ("옥션 로그인 지우기", "취소") })
        {
            await Press(window, ask);
            await Until(() => FocusedName(window) == cancel);
            Press(window, PhysicalKey.Enter);
            await Until(() => FocusedName(window) == ask);
        }
        window.Close();
    }

    /// <summary>안내의 다시 받기는 누르면 사라진다. 또 실패해도 바로 다시 누를 수 있게 같은 일을 하는 새로고침으로 간다.</summary>
    [AvaloniaTheory]
    [InlineData(true, 0), InlineData(false, 0), InlineData(false, 100)]
    public async Task 안내의_다시_받기를_누르면_새로고침으로_간다(bool isOffline, int wait)
    {
        var isDown = true;
        var (app, window) = await OpenWindow(new StubTransport(address =>
        {
            if (!isDown || address.Resource() == "list") return Server.Answer(address);
            Thread.Sleep(wait);
            return isOffline ? throw new HttpRequestException() : (400, Stub.Error("OPENAPI00010"));
        }), hasRecords: false);
        app.Main.Selected = app.Row("시험하나");
        var model = Assert.IsType<CharacterModel>(app.Main.Detail);
        await Until(() => !model.IsRefreshing && model.Notice is not null);
        await Press(window, "다시 받기");
        await Until(() => !model.IsRefreshing && FocusedName(window) == "새로고침");
        Assert.Contains(Buttons(window), button => Name(button) == "다시 받기");

        isDown = false;
        await Press(window, "다시 받기");
        await Until(() => model.Overview is OverviewModel && !model.IsRefreshing && FocusedName(window) == "새로고침");
        await Settle();
        Assert.Equal("새로고침", FocusedName(window));
        window.Close();
    }

    /// <summary>목록을 받지 못한 안내의 다시 받기는 받는 동안 사라진다. 또 실패해도, 목록이 와도 같은 일을 하는 사이드바의 불러오기로 간다.</summary>
    [AvaloniaFact]
    public async Task 목록을_다시_받으면_불러오기로_간다()
    {
        using var answer = new ManualResetEventSlim(true);
        var isDown = true;
        var app = new TestApp(Open(), new MemoryKeyStore("dummy"), new StubTransport(address =>
        {
            answer.Wait(Cancellation);
            return isDown ? (400, Stub.Error("OPENAPI00010")) : Server.Answer(address);
        }));
        var window = new MainWindow { DataContext = app.Main, Width = 1200, Height = 800 };
        window.Show();
        await Until(() => app.Library is { IsLoading: false, IsAccountFailed: true });
        await PressAndAnswer();
        Assert.Contains(Buttons(window), button => Name(button) == "다시 받기");
        isDown = false;
        await PressAndAnswer();
        Assert.NotEmpty(app.Library.Characters);
        window.Close();

        async Task PressAndAnswer()
        {
            answer.Reset();
            await Press(window, "다시 받기");
            // 받는 중이라는 안내로 바뀐 뒤에 답한다.
            await Until(() => Buttons(window).All(button => Name(button) != "다시 받기"));
            answer.Set();
            await Until(() => FocusedName(window) == "불러오기");
            await Settle();
            Assert.Equal("불러오기", FocusedName(window));
        }
    }

    /// <summary>받지 못하면 그 버튼으로 돌아오고, 받아서 버튼이 사라지면 그다음 칸으로 간다.</summary>
    [AvaloniaFact]
    public async Task 기록에서_빠진_하루를_받아도_초점을_잃지_않는다()
    {
        var isDown = true;
        var (app, window) = await OpenWindow(new StubTransport(address => isDown && address.Query("date") is not null ? (400, Stub.Error("OPENAPI00010")) : Server.Answer(address)), hasRecords: false);
        await Open().SaveRecordAsync(Stub.Fixture("basic"), CharacterResource.Basic, "ocid-1", Last.AddDays(-1));
        app.Main.Selected = app.Row("시험하나");
        var model = Assert.IsType<CharacterModel>(app.Main.Detail);
        await Until(() => !model.IsRefreshing && model.Basic is not null);
        await PressAndKeep(window, "성장");
        await PressAndKeep(window, "기록");
        await PressAndKeep(window, IsReceive);
        isDown = false;
        Press(window, PhysicalKey.Enter);
        await Until(() => FocusedName(window) == "달라진 날만 보기");
        Assert.Contains(Buttons(window), button => Equals(button.Tag, Last));
        Assert.DoesNotContain(Buttons(window), IsReceive);
        Assert.Equal(CharacterPage.History, model.ActivePage);
        window.Close();

        static bool IsReceive(Button button) => Name(button).EndsWith(" 기록 받기 · 호출 3건 이상", StringComparison.Ordinal);
    }

    /// <summary>개요를 새로 만들어도 누른 버튼에 남고, 다 받아 버튼이 사라지면 탭으로 간다.</summary>
    [AvaloniaFact]
    public async Task 점검에_빠진_자료를_받아도_초점을_잃지_않는다()
    {
        var isDown = true;
        var (app, window) = await OpenWindow(new StubTransport(address => isDown && address.Resource() == "pet-equipment" ? (400, Stub.Error("OPENAPI00009")) : Server.AnswerAll(address)), hasRecords: false);
        window.Height = 2000;
        app.Main.Selected = app.Row("시험하나");
        var model = Assert.IsType<CharacterModel>(app.Main.Detail);
        await Until(() => !model.IsRefreshing && model.Basic is not null);
        await PressAndKeep(window, button => Name(button).StartsWith("나머지 받기", StringComparison.Ordinal));
        Assert.Equal("나머지 받기 · 호출 1건", FocusedName(window));
        isDown = false;
        Press(window, PhysicalKey.Enter);
        await Until(() => FocusedName(window) == "개요");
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
        await Until(() => FocusedName(window) == period);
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

    /// <summary>코어마다 고르는 칸이 있어, 고른 뒤 굴리면 그 위를 지난다.</summary>
    [AvaloniaFact]
    public async Task 목표를_고르던_칸은_새로_받아도_초점이_남고_휠로는_바뀌지_않는다()
    {
        string Core(int level) => $$"""{"character_hexa_core_equipment":[{"hexa_core_name":"가","hexa_core_level":{{level}},"hexa_core_type":"스킬 코어"},{"hexa_core_name":"나","hexa_core_level":{{level + 20}},"hexa_core_type":"스킬 코어"}]}""";
        await Open().SaveLatestAsync(Stub.Utf8(Core(3)), CharacterResource.HexaMatrix, "ocid-1", DateTimeOffset.UtcNow.AddHours(-1));
        var isDown = true;
        var (app, window) = await OpenWindow(new StubTransport(address => address.Resource() != "hexamatrix" ? Server.Answer(address) : isDown ? (500, "") : (200, Core(5))));
        app.Main.Selected = app.Row("시험하나");
        var model = Assert.IsType<CharacterModel>(app.Main.Detail);
        await Until(() => !model.IsRefreshing && model.Basic is not null);
        await model.SelectPageCommand.ExecuteAsync(CharacterPage.Hexa);
        await PressAndKeep(window, "모든 코어 목표 Lv. 10");
        var boxes = window.GetVisualDescendants().OfType<GoalBox>().ToList();
        var box = boxes[0];
        box.Focus(NavigationMethod.Tab);
        Press(window, PhysicalKey.ArrowDown);
        Assert.Equal("Lv. 11", Picked());
        box.BringIntoView();
        Dispatcher.UIThread.RunJobs();
        window.MouseWheel(box.TranslatePoint(new Rect(box.Bounds.Size).Center, window)!.Value, new Vector(0, -1));
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("Lv. 11", Picked());

        isDown = false;
        await model.RefreshCommand.ExecuteAsync(null);
        await Settle();
        Assert.Equal(("Lv. 5", "Lv. 11"), (Assert.IsType<HexaModel>(model.PageContent).CoreGroups[0].Cores[0].LevelText, Picked()));
        Assert.Equal("목표 없음", (boxes[1].SelectedItem as HexaGoalChoice)?.Label);
        Assert.Same(box, Focused(window));
        window.Close();

        string? Picked() => (box.SelectedItem as HexaGoalChoice)?.Label;
    }

    [AvaloniaFact]
    public async Task 목표를_고르던_칸은_새_코어가_끼어도_초점이_남고_만렙이_되면_탭으로_간다()
    {
        var store = Open();
        var (app, window) = await OpenWindow(store: store);
        app.Main.Selected = app.Row("시험하나");
        var model = Assert.IsType<CharacterModel>(app.Main.Detail);
        await Until(() => !model.IsRefreshing && model.Basic is not null);
        await PressAndKeep(window, "스킬");
        await PressAndKeep(window, "HEXA");
        await Until(() => !model.IsRefreshing);
        await Receive(1, Core("가", 3));
        await PressAndKeep(window, "모든 코어 목표 Lv. 20");
        var first = window.GetVisualDescendants().OfType<GoalBox>().Single(box => box.IsEffectivelyVisible);
        Assert.True(first.Focus(NavigationMethod.Tab));
        var card = first.DataContext;

        await Receive(2, Core("새것", 1), Core("가", 3));
        Assert.Equal(["새것", "가"], Assert.IsType<HexaModel>(model.PageContent).CoreGroups[0].Cores.Select(core => core.Name));
        var box = Assert.IsType<GoalBox>(Focused(window));
        Assert.Equal((card, "Lv. 20", true), (box.DataContext, (box.SelectedItem as HexaGoalChoice)?.Label, box.Classes.Contains(":focus-visible")));

        await Receive(3, Core("새것", 1), Core("가", 30));
        Assert.Equal("스킬", FocusedName(window));
        window.Close();

        static string Core(string name, int level) => $$"""{"hexa_core_name":"{{name}}","hexa_core_level":{{level}},"hexa_core_type":"스킬 코어"}""";
        async Task Receive(int minutes, params string[] cores)
        {
            await store.SaveLatestAsync(Stub.Utf8($$"""{"character_hexa_core_equipment":[{{string.Join(",", cores)}}]}"""), CharacterResource.HexaMatrix, "ocid-1", DateTimeOffset.UtcNow.AddMinutes(minutes));
            await model.ReloadAsync();
            await Settle();
        }
    }

    [AvaloniaFact]
    public async Task 마우스로_누르면_초점을_옮기지_않는다()
    {
        var (app, window) = await OpenWindow();
        app.Main.Selected = app.PageRow(Destination.Enhancement);
        // 키보드로 쓰다가 마우스로 바꾼다.
        await PressAndKeep(window, "7일");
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
    private async Task<(TestApp App, MainWindow Window)> OpenWindow(StubTransport? server = null, bool hasRecords = true, UpdateModel? update = null, SnapshotStore? store = null)
    {
        store ??= Open();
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

    // 누르면 고른 것이 되어 이름에 ", 선택됨"이 붙는다.
    private static string Name(Button button) => (AutomationProperties.GetName(button) ?? button.Content as string ?? "").Replace(", 선택됨", "");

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
}
