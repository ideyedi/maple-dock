using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using MapleDock.App;
using MapleDock.App.Characters;
using MapleDock.App.Overview;
using MapleDock.Core.Models;
using MapleDock.Core.Storage;

namespace MapleDock.Tests.App;

/// <summary>
/// 시험 자료로 채운 화면을 그림 파일로 떠 본다. 디자인을 고친 뒤 눈으로 확인하는 데 쓴다.
/// 환경 변수 MAPLEDOCK_SHOTS 에 폴더를 주었을 때만 돌고, 그때는 실제로 그리도록 Skia 를 쓴다(<see cref="TestApplication"/>).
/// 이미지 주소는 부르지 않는다. MAPLEDOCK_SHOT_IMAGES 에 그림을 주소의 경로대로 받아 둔 폴더를 주면 그 그림을 쓰고, 없으면 비어 있다.
/// </summary>
public class ScreenCaptures : StoreTests
{
    /// <summary>처음 켤 때의 크기와 가장 작은 크기.</summary>
    [AvaloniaTheory]
    [InlineData(1200, 800)]
    [InlineData(1040, 680)]
    public async Task 화면_캡처(int width, int height)
    {
        if (Environment.GetEnvironmentVariable("MAPLEDOCK_SHOTS") is not { Length: > 0 } root) return;
        var folder = Path.Combine(root, $"{width}x{height}");
        Directory.CreateDirectory(folder);
        var store = Open();
        await SeedHistory(store);
        await SeedEnhancements(store);
        var app = new TestApp(store, new MemoryKeyStore("dummy"), Server.Fixtures());
        var window = new MainWindow { DataContext = app.Main, Width = width, Height = height };
        window.Show();
        await Wait(() => app.Names.Any() && !app.Library.IsLoading);
        Save(window, folder, "0-empty");
        var switcher = window.GetVisualDescendants().OfType<Button>().Single(button => button.Name == "SwitcherButton");
        switcher.Flyout!.ShowAt(switcher);
        await Settle();
        Save(TopLevel.GetTopLevel((Control)((Flyout)switcher.Flyout).Content!)!, folder, "0-switcher");
        switcher.Flyout.Hide();
        app.Main.Selected = app.Row("시험하나");
        var model = (CharacterModel)app.Main.Detail!;
        await Wait(() => model.Overview is OverviewModel && !model.IsRefreshing);
        await SavePages(window, folder, model, "1");
        app.Main.ToggleAuctionSplitCommand.Execute(null);
        await SavePages(window, folder, model, "2-split");
        app.Main.ToggleAuctionSplitCommand.Execute(null);
        foreach (var destination in Enum.GetValues<Destination>())
        {
            app.Main.Selected = app.PageRow(destination);
            await Settle();
            Save(window, folder, $"3-{destination}");
        }
        window.Close();
    }

    /// <summary>계열마다 배너를 폭을 바꿔 가며 그린다. 글자와 그림이 겹치지 않는지, 글자가 배경에서 잘 읽히는지 본다.</summary>
    [AvaloniaFact]
    public async Task 배너_캡처()
    {
        if (Environment.GetEnvironmentVariable("MAPLEDOCK_SHOTS") is not { Length: > 0 } folder) return;
        Directory.CreateDirectory(folder);
        double[] widths = [368, 448, 520, 700, 768, 928, 1300];
        foreach (var job in new[] { "히어로", "비숍", "메르세데스", "제논", "은월", "레테", "초보자" })
        {
            var rows = new StackPanel { Spacing = 10, Margin = new(10) };
            foreach (var width in widths)
            {
                var banner = new BannerModel { Name = "아주긴이름의시험캐릭터", Affiliation = $"스카니아 · {job} · 시험길드 길드", Job = job, WorldImage = new("https://ssl.nexon.com/s2/game/maplestory/renewal/common/world_icon/icon_8.png") };
                rows.Children.Add(new WrapPanel
                {
                    ItemSpacing = 10,
                    LineSpacing = 10,
                    Children =
                    {
                        Banner(banner with { CombatPower = "1억 2345만 6780", SummaryText = "", CharacterImage = new("https://example.com/person.png") }),
                        Banner(banner with { CombatPower = "123억 4567만 8901", SummaryText = "", CharacterImage = new("https://example.com/person.png") }),
                        Banner(banner with { Note = " · 12월 23일 16:54 조회" }),
                    },
                });
                CharacterBanner Banner(BannerModel model) => new() { Width = width, DataContext = model };
            }
            var window = new Window { Width = 2650, Height = 2300, Content = rows };
            window.Show();
            await Settle();
            Save(window, folder, $"banner-{job}");
            window.Close();
        }
    }

    private static async Task SavePages(Window window, string folder, CharacterModel model, string prefix)
    {
        foreach (var page in Enum.GetValues<CharacterPage>())
        {
            await model.SelectPageCommand.ExecuteAsync(page);
            await Wait(() => !model.IsRefreshing);
            await Settle();
            Save(window, folder, $"{prefix}-{(int)page}-{page}");
        }
    }

    /// <summary>시험하나(ocid-1)의 지난 열흘. 장비를 바꾼 날, 레벨이 오른 날, 프리셋을 바꾼 날을 섞는다.</summary>
    private static async Task SeedHistory(SnapshotStore store)
    {
        var today = GameDate.Containing(DateTimeOffset.UtcNow);
        (int Level, long Power, int Star, string Grade, string Hat, int Preset)[] days =
        [
            (250, 98_000_000, 17, "유니크", "낡은 모자", 1), (250, 98_000_000, 17, "유니크", "낡은 모자", 1),
            (250, 104_500_000, 18, "유니크", "낡은 모자", 1), (251, 105_100_000, 18, "유니크", "낡은 모자", 1),
            (251, 105_100_000, 18, "유니크", "낡은 모자", 1), (251, 112_800_000, 18, "레전드리", "새 모자", 1),
            (251, 61_000_000, 18, "레전드리", "새 모자", 2), (251, 112_800_000, 18, "레전드리", "새 모자", 1),
            (251, 113_400_000, 18, "레전드리", "새 모자", 1), (251, 123_456_780, 19, "레전드리", "새 모자", 1),
        ];
        foreach (var (index, day) in days.Index())
        {
            var date = today.AddDays(index - days.Length);
            string Item(string slot, string name, int star, string grade) =>
                $$"""{"item_equipment_slot":"{{slot}}","item_name":"{{name}}","starforce":"{{star}}","potential_option_grade":"{{grade}}","potential_option_1":"INT +12%","potential_option_2":"INT +9%"}""";
            var boss = $"[{Item("무기", "시험 지팡이", day.Star, day.Grade)},{Item("모자", day.Hat, 17, "유니크")}]";
            var hunt = $"[{Item("무기", "사냥 지팡이", 12, "에픽")}]";
            await store.SaveRecordAsync(Stub.Utf8($$"""{"character_level":{{day.Level}},"character_exp_rate":"{{40 + index}}.500"}"""), CharacterResource.Basic, "ocid-1", date);
            await store.SaveRecordAsync(Stub.Utf8($$"""{"final_stat":[{"stat_name":"전투력","stat_value":"{{day.Power}}"}]}"""), CharacterResource.Stat, "ocid-1", date);
            await store.SaveRecordAsync(Stub.Utf8($$"""{"preset_no":{{day.Preset}},"item_equipment_preset_1":{{boss}},"item_equipment_preset_2":{{hunt}}}"""), CharacterResource.ItemEquipment, "ocid-1", date);
        }
    }

    /// <summary>지난 엿새의 스타포스와 큐브 이력.</summary>
    private static async Task SeedEnhancements(SnapshotStore store)
    {
        var last = GameDate.LatestRecorded(DateTimeOffset.UtcNow);
        var id = 0;
        string Star(string date, int before, string result, string character) =>
            $$"""{"id":"s{{id++}}","item_upgrade_result":"{{result}}","before_starforce_count":{{before}},"after_starforce_count":{{(result == "성공" ? before + 1 : result == "파괴" ? 12 : before)}},"upgrade_item":"","character_name":"{{character}}","date_create":"{{date}}T17:28:31.000+09:00"}""";
        string Cube(string date, string name, string old, string current, string character) =>
            $$"""{"id":"c{{id++}}","cube_type":"{{name}}","character_name":"{{character}}","date_create":"{{date}}T01:00:00.000+09:00","before_potential_option":[{"value":"a","grade":"{{old}}"}],"after_potential_option":[{"value":"b","grade":"{{current}}"}]}""";
        var server = new StubTransport(address =>
        {
            var date = address.Query("date")!;
            var day = (int)(DateOnly.Parse(last.ToString()).DayNumber - DateOnly.Parse(date).DayNumber);
            string[] items = (address.Resource(), day) switch
            {
                ("starforce", 0) => [.. Enumerable.Range(0, 14).Select(n => Star(date, 17, n % 3 == 0 ? "성공" : "실패", "시험하나")), Star(date, 18, "성공", "시험하나"), Star(date, 18, "파괴", "시험하나")],
                ("starforce", 2) => [.. Enumerable.Range(0, 9).Select(n => Star(date, 15 + n % 3, n % 2 == 0 ? "성공" : "실패", "시험둘"))],
                ("starforce", 5) => [.. Enumerable.Range(0, 22).Select(n => Star(date, 12 + n % 6, n % 4 != 0 ? "성공" : "실패", "시험하나"))],
                ("cube", 1) => [.. Enumerable.Range(0, 18).Select(n => Cube(date, "블랙 큐브", "유니크", n == 17 ? "레전드리" : "유니크", "시험하나"))],
                ("cube", 3) => [.. Enumerable.Range(0, 7).Select(n => Cube(date, "화이트 에디셔널 큐브", "에픽", n == 3 ? "유니크" : "에픽", "시험둘"))],
                _ => [],
            };
            return (200, $$"""{"count":{{items.Length}},"next_cursor":null,"{{address.Resource()}}_history":[{{string.Join(",", items)}}]}""");
        });
        var account = AccountId.Parse("account")!;
        await Loader(server, store, perDay: 1000).LoadEnhancementsAsync(await store.EnhancementPlanAsync(account, last.AddDays(-5), last));
    }

    private static void Save(TopLevel window, string folder, string name)
    {
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        using var frame = window.CaptureRenderedFrame();
        // 파일로 바로 쓰는 쪽은 곧 없어진다고 하지만 시험 도구에는 충분하다.
#pragma warning disable CS0618
        frame?.Save(Path.Combine(folder, name + ".png"));
#pragma warning restore CS0618
    }

    private static async Task Settle()
    {
        for (var i = 0; i < 15; i++)
        {
            await Task.Delay(10);
            Dispatcher.UIThread.RunJobs();
        }
    }

    private static async Task Wait(Func<bool> condition)
    {
        for (var i = 0; i < 300 && !condition(); i++)
        {
            await Task.Delay(10);
            Dispatcher.UIThread.RunJobs();
        }
    }
}
