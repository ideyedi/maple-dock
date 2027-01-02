using System.Text.Json.Nodes;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using MapleDock.App;
using MapleDock.App.Characters;
using MapleDock.App.Enhancement;
using MapleDock.App.Growth;
using MapleDock.App.History;
using MapleDock.App.Overview;
using MapleDock.App.Settings;
using MapleDock.App.Shared;
using MapleDock.App.WeeklyBoss;
using MapleDock.Core.Bosses;
using MapleDock.Core.Models;
using MapleDock.Core.OpenApi;
using MapleDock.Core.Storage;

namespace MapleDock.Tests.App;

/// <summary>
/// 시험 자료로 채운 화면을 그림 파일로 떠 본다. 디자인을 고친 뒤 눈으로 확인하는 데 쓴다.
/// 환경 변수 MAPLEDOCK_SHOTS 에 폴더를 주었을 때만 돌고, 그때는 실제로 그리도록 Skia 를 쓴다(<see cref="TestApplication"/>).
/// 이미지 주소는 부르지 않는다. MAPLEDOCK_SHOT_IMAGES 에 그림을 주소의 경로대로 받아 둔 폴더를 주면 그 그림을 쓰고, 없으면 비어 있다.
/// </summary>
public class ScreenCaptures : StoreTests
{
    /// <summary>처음 켤 때의 크기, 좁은 창, 가장 작은 창.</summary>
    [AvaloniaTheory]
    [InlineData(1200, 800)]
    [InlineData(1040, 680)]
    [InlineData(1040, 600)]
    public async Task 화면_캡처(int width, int height)
    {
        if (Environment.GetEnvironmentVariable("MAPLEDOCK_SHOTS") is not { Length: > 0 } root) return;
        var folder = Path.Combine(root, $"{width}x{height}");
        Directory.CreateDirectory(folder);
        var store = Open();
        await SeedHistory(store);
        await SeedEnhancements(store);
        var app = new TestApp(store, new MemoryKeyStore("dummy"), new StubTransport(address => Sample(address) is { } json ? (200, json) : Server.Answer(address)));
        var window = new MainWindow { DataContext = app.Main, Width = width, Height = height };
        window.Show();
        await Wait(() => app.Names.Any() && !app.Library.IsLoading);
        Save(window, folder, "0-empty");
        app.Main.Selected = app.Main.Worlds[0];
        await Settle();
        Save(window, folder, "0-picker");
        app.Main.Selected = app.Row("시험하나");
        var model = (CharacterModel)app.Main.Detail!;
        await Wait(() => model.Overview is OverviewModel && !model.IsRefreshing);
        // 점검은 맨 아래에 있다.
        window.Height = 1500;
        await Settle();
        Save(window, folder, "1-rest");
        window.Height = height;
        await SavePages(window, folder, model, "1");
        await SaveTall("1");
        await SaveUnion("1");
        await model.FetchUnionCommand.ExecuteAsync(null);
        await SaveUnion("1-fetched");
        app.Main.ToggleAuctionSplitCommand.Execute(null);
        await SavePages(window, folder, model, "2-split");
        await SaveTall("2-split");
        await SaveUnion("2-split");
        // 주간 보스의 줄을 눌러 연 일정.
        await SaveBosses("2-split");
        app.Main.ToggleAuctionSplitCommand.Execute(null);
        await SaveBosses("1");
        foreach (var destination in Enum.GetValues<Destination>())
        {
            app.Main.Selected = app.PageRow(destination);
            await Settle();
            Save(window, folder, $"3-{destination}");
        }
        // 비교는 상대를 골라 받아야 내용이 나온다.
        app.Main.Selected = app.PageRow(Destination.Compare);
        var compare = (MapleDock.App.Compare.CompareModel)app.Main.Detail!;
        compare.RightChoice = compare.Choices.First(choice => choice.Ocid != model.Ocid);
        await Settle();
        Save(window, folder, "3-Compare-missing");
        await compare.FetchCommand.ExecuteAsync(null);
        window.Height = 2600;
        await Settle();
        Save(window, folder, "3-Compare-tall");
        compare.Recount(DateTimeOffset.UtcNow.AddDays(1));
        await Settle();
        Save(window, folder, "3-Compare-stale-tall");
        app.Main.ToggleAuctionSplitCommand.Execute(null);
        await Settle();
        Save(window, folder, "3-split-Compare-tall");
        app.Main.ToggleAuctionSplitCommand.Execute(null);
        // 장비별 표는 강화 통계의 맨 아래다.
        app.Main.Selected = app.PageRow(Destination.Enhancement);
        window.Height = 1500;
        await Settle();
        Save(window, folder, $"3-{Destination.Enhancement}-tall");
        app.Main.ToggleAuctionSplitCommand.Execute(null);
        await Settle();
        Save(window, folder, $"3-split-{Destination.Enhancement}-tall");
        window.Close();

        async Task SaveBosses(string prefix)
        {
            app.Main.Selected = app.PageRow(Destination.WeeklyBoss);
            await Settle();
            app.Main.ShowScheduleCommand.Execute(model.Ocid);
            await Settle();
            Save(window, folder, $"{prefix}-bosses");
            window.GetVisualDescendants().OfType<ToggleButton>().Single(toggle => toggle.IsEffectivelyVisible && toggle.Name == "PotionToggle").IsChecked = true;
            await Settle();
            Save(window, folder, $"{prefix}-bosses-potions");
        }

        // 유니온은 세팅의 맨 아래에 있고 버튼을 눌러야 받는다.
        async Task SaveUnion(string prefix)
        {
            await model.SelectPageCommand.ExecuteAsync(CharacterPage.Loadout);
            window.Height = 4000;
            await Settle();
            Save(window, folder, $"{prefix}-union");
            window.Height = height;
        }

        // 세트 효과와 보스, 기록의 펼친 스탯은 아래에 있어 창을 늘려야 한 장에 들어온다.
        async Task SaveTall(string prefix)
        {
            foreach (var page in new[] { CharacterPage.Hexa, CharacterPage.Loadout, CharacterPage.Scheduler, CharacterPage.History })
            {
                await model.SelectPageCommand.ExecuteAsync(page);
                if (model.PageContent is MapleDock.App.Hexa.HexaModel hexa)
                {
                    hexa.OwnedFragments = "120";
                    hexa.PickAllCommand.Execute(10);
                }
                window.Height = page == CharacterPage.Hexa ? 2400 : 1500;
                await Settle();
                var toggles = window.GetVisualDescendants().OfType<ToggleButton>().Where(toggle => toggle.IsEffectivelyVisible && toggle.Classes.Contains("disclosure")).Take(3).ToList();
                foreach (var toggle in toggles) toggle.IsChecked = true;
                await Settle();
                Save(window, folder, $"{prefix}-{(int)page}-{page}-tall");
                // 펼친 것은 모델에 남는다. 다음 그림은 접힌 채로 뜬다.
                foreach (var toggle in toggles) toggle.IsChecked = false;
                window.Height = height;
            }
        }
    }

    /// <summary>적용한 장비 프리셋이 하나, 둘, 셋일 때의 성장과 기록. 여럿이면 하나를 고른 것도 그린다.</summary>
    [AvaloniaTheory]
    [InlineData(1200, 800)]
    [InlineData(1040, 680)]
    public async Task 프리셋_화면_캡처(int width, int height)
    {
        if (Environment.GetEnvironmentVariable("MAPLEDOCK_SHOTS") is not { Length: > 0 } root) return;
        var folder = Path.Combine(root, $"{width}x{height}");
        Directory.CreateDirectory(folder);
        for (var count = 1; count <= 3; count++)
        {
            using var store = new SnapshotStore(Path.Combine(Path.GetDirectoryName(File)!, $"{count}.sqlite"));
            await SeedPresets(store, count);
            var app = new TestApp(store, new MemoryKeyStore("dummy"), new StubTransport(address => Sample(address) is { } json ? (200, json) : Server.Answer(address)));
            var window = new MainWindow { DataContext = app.Main, Width = width, Height = height };
            window.Show();
            await Wait(() => app.Names.Any() && !app.Library.IsLoading);
            app.Main.Selected = app.Row("시험하나");
            var model = (CharacterModel)app.Main.Detail!;
            await Wait(() => model.Overview is OverviewModel && !model.IsRefreshing);
            await SaveBoth("4");
            app.Main.ToggleAuctionSplitCommand.Execute(null);
            await SaveBoth("4-split");
            window.Close();

            async Task SaveBoth(string prefix)
            {
                foreach (var page in new[] { CharacterPage.Growth, CharacterPage.History })
                {
                    await model.SelectPageCommand.ExecuteAsync(page);
                    // 기록은 날짜 줄까지 한 장에 들어오게 창을 늘린다.
                    window.Height = page == CharacterPage.History ? 1500 : height;
                    var presets = page == CharacterPage.Growth ? ((GrowthModel)model.PageContent!).Presets : ((HistoryModel)model.PageContent!).Presets;
                    await Settle();
                    Save(window, folder, $"{prefix}-{page}-presets{count}");
                    if (count == 1) continue;
                    presets.SelectCommand.Execute(2);
                    await Settle();
                    Save(window, folder, $"{prefix}-{page}-presets{count}-second");
                    presets.SelectCommand.Execute(null);
                }
            }
        }
    }

    /// <summary>강화 이력을 일부만 받은 90일과, 가장 최근 날이 빠진 기록. 받지 못한 까닭이 긴 때도 본다.</summary>
    [AvaloniaTheory]
    [InlineData(1200, 800)]
    [InlineData(1040, 680)]
    public async Task 받지_않은_날_캡처(int width, int height)
    {
        if (Environment.GetEnvironmentVariable("MAPLEDOCK_SHOTS") is not { Length: > 0 } root) return;
        var folder = Path.Combine(root, $"{width}x{height}");
        Directory.CreateDirectory(folder);
        var store = Open();
        await SeedEnhancements(store);
        await SeedPresets(store, 2, skipped: 1);
        var app = new TestApp(store, new MemoryKeyStore("dummy"), Server.Fixtures(), new AppSettings { IncludesSoulPotential = true });
        var window = new MainWindow { DataContext = app.Main, Width = width, Height = height };
        window.Show();
        await Wait(() => app.Names.Any() && !app.Library.IsLoading);
        app.Main.Selected = app.PageRow(Destination.Enhancement);
        await ((EnhancementModel)app.Main.Detail!).SelectPeriodCommand.ExecuteAsync(EnhancementPeriod.Quarter);
        await SaveBoth("5-enhancement-partial");
        await ((EnhancementModel)app.Main.Detail!).SelectDayCommand.ExecuteAsync(GameDate.LatestRecorded(DateTimeOffset.UtcNow).AddDays(-1));
        await SaveBoth("5-enhancement-day");
        await ((EnhancementModel)app.Main.Detail!).SelectDayCommand.ExecuteAsync(null);
        // 소울 잠재능력을 받은 날만 적어 숫자의 설명이 길다.
        var last = GameDate.LatestRecorded(DateTimeOffset.UtcNow);
        await Loader(Server.Fixtures(), store, perDay: 1000).LoadEnhancementsAsync(await store.EnhancementPlanAsync(app.Access.Account!, last.AddDays(-20), last));
        await ((EnhancementModel)app.Main.Detail!).SelectPeriodCommand.ExecuteAsync(EnhancementPeriod.Month);
        await ((EnhancementModel)app.Main.Detail!).SelectPeriodCommand.ExecuteAsync(EnhancementPeriod.Quarter);
        await SaveBoth("5-enhancement-soul");
        app.Main.Selected = app.Row("시험하나");
        var model = (CharacterModel)app.Main.Detail!;
        await Wait(() => model.Overview is OverviewModel && !model.IsRefreshing);
        await model.SelectPageCommand.ExecuteAsync(CharacterPage.History);
        await SaveBoth("5-history-lacking");
        app.Access.Apply(new CallLimits(1000, 0));
        await ((HistoryModel)model.PageContent).ReceiveCommand.ExecuteAsync(null);
        await SaveBoth("5-history-limit");
        window.Close();

        async Task SaveBoth(string name)
        {
            await Settle();
            Save(window, folder, name);
            app.Main.ToggleAuctionSplitCommand.Execute(null);
            await Settle();
            Save(window, folder, name + "-split");
            app.Main.ToggleAuctionSplitCommand.Execute(null);
        }
    }

    /// <summary>지난 서른 날. 이레마다 이틀씩 다른 프리셋을 쓰고, 둘 이상이면 번호가 비어 온 날도 하루 섞는다.</summary>
    /// <param name="skipped">비워 둘 최근 날의 수.</param>
    private static async Task SeedPresets(SnapshotStore store, int count, int skipped = 0)
    {
        const int days = 30;
        var today = GameDate.Containing(DateTimeOffset.UtcNow);
        for (var index = 0; index < days - skipped; index++)
        {
            var date = today.AddDays(index - days);
            var preset = index % 7 is 4 or 5 ? index / 7 % count + 1 : 1;
            var power = preset switch { 1 => 98_000_000, 2 => 61_000_000, _ => 84_000_000 } + index / 3 * 1_234_567L;
            string Gear(string name, int star) => $$"""[{"item_equipment_slot":"무기","item_name":"{{name}}","starforce":"{{star}}"}]""";
            await store.SaveRecordAsync(Stub.Utf8($$"""{"character_level":{{250 + index / 12}},"character_exp_rate":"{{index % 12 * 8}}.500"}"""), CharacterResource.Basic, "ocid-1", date);
            await store.SaveRecordAsync(Stub.Utf8($$"""{"final_stat":[{"stat_name":"전투력","stat_value":"{{power}}"}]}"""), CharacterResource.Stat, "ocid-1", date);
            await store.SaveRecordAsync(
                Stub.Utf8($$"""{"preset_no":{{(count > 1 && index == 16 ? "null" : preset)}},"item_equipment_preset_1":{{Gear("시험 지팡이", 12 + index / 6)}},"item_equipment_preset_2":{{Gear("사냥 지팡이", 5 + index / 9)}},"item_equipment_preset_3":{{Gear("보조 지팡이", 10)}}}"""),
                CharacterResource.ItemEquipment, "ocid-1", date);
        }
    }

    /// <summary>스무하루는 1%p, 마지막 이레는 2%p 씩 올라 다음 레벨을 예상하는 화면.</summary>
    [AvaloniaTheory]
    [InlineData(1200, 800)]
    [InlineData(1040, 680)]
    public async Task 다음_레벨_예상_캡처(int width, int height)
    {
        if (Environment.GetEnvironmentVariable("MAPLEDOCK_SHOTS") is not { Length: > 0 } root) return;
        var folder = Path.Combine(root, $"{width}x{height}");
        Directory.CreateDirectory(folder);
        var store = Open();
        var last = GameDate.LatestRecorded(DateTimeOffset.UtcNow);
        for (var day = 0; day <= 28; day++)
        {
            var date = last.AddDays(day - 28);
            await store.SaveRecordAsync(Stub.Utf8($$"""{"character_level":285,"character_exp_rate":"{{10 + day + Math.Max(day - 21, 0)}}.000"}"""), CharacterResource.Basic, "ocid-1", date);
            await store.SaveRecordAsync(Stub.Utf8("""{"final_stat":[{"stat_name":"전투력","stat_value":"98000000"}]}"""), CharacterResource.Stat, "ocid-1", date);
        }
        var app = new TestApp(store, new MemoryKeyStore("dummy"), Server.Fixtures());
        var window = new MainWindow { DataContext = app.Main, Width = width, Height = height };
        window.Show();
        await Wait(() => app.Names.Any() && !app.Library.IsLoading);
        app.Main.Selected = app.Row("시험하나");
        var model = (CharacterModel)app.Main.Detail!;
        await Wait(() => !model.IsRefreshing);
        await model.SelectPageCommand.ExecuteAsync(CharacterPage.Growth);
        await Settle();
        foreach (var scroller in window.GetVisualDescendants().OfType<ScrollViewer>()) scroller.Offset = new Avalonia.Vector(0, 300);
        await Settle();
        Save(window, folder, "2-growth-forecast");
        window.Close();
    }

    /// <summary>보여 줄 내용이 없을 때의 안내.</summary>
    [AvaloniaFact]
    public async Task 빈_화면_캡처()
    {
        if (Environment.GetEnvironmentVariable("MAPLEDOCK_SHOTS") is not { Length: > 0 } folder) return;
        Directory.CreateDirectory(folder);
        var noCharacter = new StubTransport(200, """{"account_list":[]}""");
        var offline = new StubTransport(_ => throw new HttpRequestException());
        var offlineLater = new StubTransport(address => address.AbsolutePath.EndsWith("character/list", StringComparison.Ordinal) ? Server.Answer(address) : throw new HttpRequestException());
        await Capture("key", new TestApp(Open(), new MemoryKeyStore(null), noCharacter));
        await Capture("key-wide", new TestApp(Open(), new MemoryKeyStore(null), noCharacter), width: 1200, height: 800);
        await Capture("key-split", new TestApp(Open(), new MemoryKeyStore(null), noCharacter, new AppSettings { IsAuctionSplit = true }));
        await Capture("key-rejected", new TestApp(Open(), new MemoryKeyStore("dummy"), new StubTransport(400, Stub.Error("OPENAPI00005")), new AppSettings { IsAuctionSplit = true }));
        await Capture("settings", new TestApp(Open(), new MemoryKeyStore("dummy"), noCharacter), destination: Destination.Settings);
        await Capture("character", new TestApp(Open(), new MemoryKeyStore("dummy"), noCharacter));
        await Capture("failed-list", new TestApp(Open(), new MemoryKeyStore("dummy"), new StubTransport(400, Stub.Error("OPENAPI00010"))));
        await Capture("offline", new TestApp(Open(), new MemoryKeyStore("dummy"), offline));
        await Capture("offline-character", new TestApp(Open(), new MemoryKeyStore("dummy"), offlineLater), CharacterPage.Skills);
        var maintenance = new StubTransport(address => address.AbsolutePath.EndsWith("character/list", StringComparison.Ordinal) ? Server.Answer(address) : (400, Stub.Error("OPENAPI00010")));
        await Capture("failed-character", new TestApp(Open(), new MemoryKeyStore("dummy"), maintenance));
        await Capture("failed-character-split", new TestApp(Open(), new MemoryKeyStore("dummy"), maintenance, new AppSettings { IsAuctionSplit = true }));
        var nothingExpires = new StubTransport(address => address.AbsolutePath.Split("v1/")[1] switch
        {
            "character/item-equipment" => (200, """{"item_equipment":[{"item_equipment_slot":"모자","item_equipment_part":"모자","item_name":"시험 모자"}]}"""),
            "character/pet-equipment" or "character/cashitem-equipment" => (200, "{}"),
            _ => Server.Answer(address),
        });
        await Capture("expiration", new TestApp(Open(), new MemoryKeyStore("dummy"), nothingExpires), CharacterPage.Expiration);
        // 세트 효과를 받지 못했고, 어빌리티는 몇 번이 적용 중인지 모른다.
        var unknownPreset = new StubTransport(address => address.Resource() switch
        {
            "set-effect" => (400, Stub.Error("OPENAPI00009")),
            "ability" => (200, Sample(address)!.Replace("\"preset_no\":1,\"ability_info\":[]", "\"preset_no\":null,\"ability_info\":[{\"ability_grade\":\"레어\",\"ability_value\":\"STR 5 증가\"}]")),
            _ => Sample(address) is { } json ? (200, json) : Server.Answer(address),
        });
        await Capture("loadout", new TestApp(Open(), new MemoryKeyStore("dummy"), unknownPreset), CharacterPage.Loadout, height: 1000);
        // 레벨이 낮아 주간 보스의 전체가 0 으로 오는 캐릭터.
        var noBossLimit = new StubTransport(address => address.AbsolutePath.EndsWith("scheduler/character-state", StringComparison.Ordinal)
            ? (200, """{"boss_contents":[{"content_name":"시험 보스","difficulty":"easy","cycle":"bossDaily"}],"weekly_boss_clear_count":0,"weekly_boss_clear_limit_count":0}""")
            : Server.Answer(address));
        await Capture("boss-limit", new TestApp(Open(), new MemoryKeyStore("dummy"), noBossLimit), CharacterPage.Scheduler);
        await Capture("history", new TestApp(Open(), new MemoryKeyStore("dummy"), Server.Fixtures()), CharacterPage.History);
        await Capture("growth", new TestApp(Open(), new MemoryKeyStore("dummy"), Server.Fixtures()), CharacterPage.Growth);
        var noEvents = new StubTransport(address => address.Resource() == "notice-event" ? (400, Stub.Error("OPENAPI00009")) : Server.Answer(address));
        await Capture("news", new TestApp(Open(), new MemoryKeyStore("dummy"), noEvents), destination: Destination.News);
        // 지난번에 연 뒤에 올라온 글이 있다.
        var seen = new AppSettings { NewsSeen = new[] { "notice-event", "notice-update" }.ToDictionary(name => name, _ => DateTimeOffset.UtcNow.AddDays(-3)) };
        await Capture("news-new", new TestApp(Open(), new MemoryKeyStore("dummy"), new StubTransport(address => Sample(address) is { } json ? (200, json) : Server.Answer(address)), seen), destination: Destination.News);
        await Capture("news-key", new TestApp(Open(), new MemoryKeyStore(null), noCharacter), destination: Destination.News);
        await Capture("enhancement", new TestApp(Open(), new MemoryKeyStore("dummy"), Server.Fixtures()), destination: Destination.Enhancement);
        await Capture("enhancement-key", new TestApp(Open(), new MemoryKeyStore(null), noCharacter), destination: Destination.Enhancement);
        await Capture("enhancement-failed", new TestApp(Open(), new MemoryKeyStore("dummy"), new StubTransport(400, Stub.Error("OPENAPI00010"))), destination: Destination.Enhancement);
        var unopened = new MainWindow { DataContext = AppServices.CannotOpen(new Microsoft.Data.Sqlite.SqliteException("", 26), "/Users/someone/Library/Application Support/MapleDock/snapshots.sqlite"), Width = 1040, Height = 680 };
        unopened.Show();
        await Settle();
        Save(unopened, folder, "empty-broken-store");
        unopened.Close();
        // 같은 저장소를 쓰므로 닉네임으로 더한 캐릭터는 맨 끝에 둔다.
        var manual = Open();
        await manual.SaveCharacterAsync(new SavedCharacter("ocid-1", "시험하나", "크로아", "비숍", 251, CharacterOrigin.Manual));
        await Capture("schedule-manual", new TestApp(manual, new MemoryKeyStore("dummy"), Server.Fixtures()), CharacterPage.Scheduler);

        async Task Capture(string name, TestApp app, CharacterPage? page = null, Destination? destination = null, double width = 1040, double height = 680)
        {
            var window = new MainWindow { DataContext = app.Main, Width = width, Height = height };
            window.Show();
            await Settle();
            await Wait(() => !app.Library.IsLoading);
            if (page is { } tab)
            {
                app.Main.Selected = app.Row("시험하나");
                var model = (CharacterModel)app.Main.Detail!;
                await Wait(() => !model.IsRefreshing);
                await model.SelectPageCommand.ExecuteAsync(tab);
                await Wait(() => !model.IsRefreshing);
            }
            if (destination is { } target) app.Main.Selected = app.PageRow(target);
            await Settle();
            Save(window, folder, $"empty-{name}");
            window.Close();
        }
    }

    /// <summary>오래 접속하지 않아 보스가 빠져 온 캐릭터와, 개요에서 목표 보스로 갔을 때.</summary>
    [AvaloniaFact]
    public async Task 보스가_빠진_일정_캡처()
    {
        if (Environment.GetEnvironmentVariable("MAPLEDOCK_SHOTS") is not { Length: > 0 } folder) return;
        Directory.CreateDirectory(folder);
        var app = new TestApp(Open(), new MemoryKeyStore("dummy"), new StubTransport(address => address.Resource() == "character-state"
            ? (200, """{"weekly_contents":[{"content_name":"시험 주간","now_count":0,"max_count":3}],"weekly_boss_clear_count":0,"weekly_boss_clear_limit_count":0}""")
            : Server.Answer(address)));
        var window = new MainWindow { DataContext = app.Main, Width = 1040, Height = 680 };
        window.Show();
        await Settle();
        await Wait(() => !app.Library.IsLoading);
        app.Main.Selected = app.Row("시험하나");
        var model = (CharacterModel)app.Main.Detail!;
        await Wait(() => !model.IsRefreshing);
        await model.SelectPageCommand.ExecuteAsync(CharacterPage.Scheduler);
        await Wait(() => !model.IsRefreshing);
        await Settle();
        Save(window, folder, "schedule-filled");
        await model.SelectPageCommand.ExecuteAsync(CharacterPage.Overview);
        await model.ShowBossesCommand.ExecuteAsync(BossTable.Current.Find("루시드", "hard"));
        await Settle();
        Save(window, folder, "schedule-sought");
        window.Close();
    }

    /// <summary>숨긴 캐릭터를 접고 펼친 고르기, 안내를 펼친 키 화면과 설정, 키 없이 연 옥션.</summary>
    [AvaloniaTheory]
    [InlineData(1200, 800)]
    [InlineData(1040, 680)]
    public async Task 고르기와_키_캡처(int width, int height)
    {
        if (Environment.GetEnvironmentVariable("MAPLEDOCK_SHOTS") is not { Length: > 0 } root) return;
        var folder = Path.Combine(root, $"{width}x{height}");
        Directory.CreateDirectory(folder);
        var store = Open();
        // 서른째부터 열은 직접 숨긴 것이고, 레벨 250 미만은 저절로 숨는다. 즐겨찾기 둘은 레벨이 낮아도 맨 앞에 모인다.
        var app = new TestApp(store, new MemoryKeyStore(), Server.Fixtures(), new AppSettings { FavoriteOcids = ["many-3", "many-58"] });
        var window = new MainWindow { DataContext = app.Main, Width = width, Height = height };
        window.Show();
        await Settle();
        await SaveBoth("5-key");
        Press("DetailToggle");
        await SaveBoth("5-key-detail");
        app.Main.Selected = app.PageRow(Destination.Auction);
        await Settle();
        Save(window, folder, "5-key-auction");
        app.Main.Selected = app.PageRow(Destination.Settings);
        await SaveBoth("5-key-settings");
        for (var index = 0; index < 60; index++)
        {
            await store.SaveCharacterAsync(new SavedCharacter($"many-{index}", $"시험{index}", index % 6 == 5 ? "크로아" : "스카니아", "비숍", 290 - index, CharacterOrigin.Account));
            if (index is >= 30 and < 40) await store.SetHiddenAsync(true, $"many-{index}");
        }
        await app.Library.LoadAsync();
        app.Main.Selected = app.Main.Worlds[0];
        await SaveBoth("5-picker-hidden");
        Press("HiddenButton");
        await Settle();
        Save(window, folder, "5-picker-hidden-open");
        // 폭이 바뀌면 밀어 둔 자리가 달라져, 접었다가 나란히 연 뒤에 다시 펼친다.
        Press("HiddenButton");
        app.Main.ToggleAuctionSplitCommand.Execute(null);
        await Settle();
        Press("HiddenButton");
        await Settle();
        Save(window, folder, "5-picker-hidden-open-split");
        window.Close();

        void Press(string name)
        {
            window.GetVisualDescendants().OfType<Button>().Single(button => button.Name == name).Focus();
            window.KeyPressQwerty(Avalonia.Input.PhysicalKey.Enter, Avalonia.Input.RawInputModifiers.None);
        }

        async Task SaveBoth(string name)
        {
            await Settle();
            Save(window, folder, name);
            app.Main.ToggleAuctionSplitCommand.Execute(null);
            await Settle();
            Save(window, folder, name + "-split");
            app.Main.ToggleAuctionSplitCommand.Execute(null);
        }
    }

    /// <summary>주간 보스에 상태마다 한 줄씩 놓고 그린다. 고르는 칸, 받는 중, 멈춘 뒤와 옥션을 옆에 연 폭도 본다.</summary>
    [AvaloniaTheory]
    [InlineData(1200, 800)]
    [InlineData(1040, 680)]
    public async Task 주간_보스_캡처(int width, int height)
    {
        if (Environment.GetEnvironmentVariable("MAPLEDOCK_SHOTS") is not { Length: > 0 } root) return;
        var folder = Path.Combine(root, $"{width}x{height}");
        Directory.CreateDirectory(folder);
        var now = DateTimeOffset.UtcNow;
        // 오래 접속하지 않은 캐릭터에 줄어들어 오는 응답.
        const string Reduced = """{"boss_contents":[{"content_name":"검은 마법사","difficulty":"hard","cycle":"bossMonthly","registration_flag":"false","complete_flag":"false"}],"weekly_boss_clear_count":0,"weekly_boss_clear_limit_count":0}""";
        var many = Json(7, Boss("스우", "hard"), Boss("가디언 엔젤 슬라임", "chaos"), Boss("루시드", "hard"), Boss("진 힐라", "normal"), Boss("윌", "normal"), Boss("이름이 긴 시험 보스 다", "extreme"), Boss("카링", "easy"), Boss("검은 마법사", "hard", "bossMonthly"));
        (string Name, string? Body, DateTimeOffset At)[] samples =
        [
            ("시험다끝냄", Json(12, Boss("스우", "hard", clear: true)), now), ("시험많이남음", many, now), ("시험안받음", null, now),
            ("WWWWWWWWWWWW", Json(3, Boss("루시드", "hard")), GameDate.Containing(now).BossWeekStart().Start), ("시험지난해", many, now.AddDays(-400)),
            ("시험월간만", Json(5, Boss("스우", "hard", clear: true), Boss("검은 마법사", "hard", "bossMonthly")), now), ("시험빈응답", "{}", now),
            ("시험등록없음", Json(0, Boss("스우", "hard", registered: false)), now), ("시험지난주", many, now.AddDays(-7)),
            ("시험오래쉼", Reduced, now),
        ];
        var store = Open();
        foreach (var (index, sample) in samples.Index())
        {
            if (sample.Body is { } body) await store.SaveLatestAsync(Stub.Utf8(body), CharacterResource.Scheduler, $"boss-{index}", sample.At);
        }
        var list = string.Join(",", Enumerable.Range(0, 30).Select(n =>
            $$"""{"ocid":"boss-{{n}}","character_name":"{{(n < samples.Length ? samples[n].Name : $"시험{n}")}}","world_name":"{{(n % 5 == 4 ? "크로아" : "스카니아")}}","character_class":"비숍","character_level":{{290 - n}}}"""));
        await store.SaveCharacterAsync(new SavedCharacter("manual", "닉네임추가", "스카니아", "비숍", 260, CharacterOrigin.Manual));
        // 셋째 캐릭터는 실패하고, 넷째에서 잠깐 기다렸다가 점검이 된다.
        var isBusy = true;
        var server = new StubTransport(address => address.Resource() switch
        {
            "list" => (200, $$"""{"account_list":[{"account_id":"account","character_list":[{{list}}]}]}"""),
            "character-state" when address.Query("ocid") == "boss-2" => (400, Stub.Error("OPENAPI00004")),
            "character-state" when isBusy => (429, Stub.Error("OPENAPI00007")),
            "character-state" => (400, Stub.Error("OPENAPI00010")),
            _ => Server.Answer(address),
        });
        var settings = new AppSettings();
        var app = new TestApp(store, new MemoryKeyStore("dummy"), server, settings);
        var window = new MainWindow { DataContext = app.Main, Width = width, Height = height };
        window.Show();
        await Settle();
        await app.Library.SyncAccountAsync();
        app.Main.Selected = app.PageRow(Destination.WeeklyBoss);
        await SaveBoth("4-weekly-boss-picking");
        settings.WeeklyBossPicks = [.. samples.Index().Select(sample => $"boss-{sample.Index}")];
        var model = (WeeklyBossModel)app.Main.Detail!;
        await model.LoadAsync();
        if (model.IsPicking) model.TogglePickingCommand.Execute(null);
        await SaveBoth("4-weekly-boss");
        var fetching = model.FetchCommand.ExecuteAsync(null);
        await SaveBoth("4-weekly-boss-fetching");
        isBusy = false;
        await fetching;
        await SaveBoth("4-weekly-boss-stopped");
        // 받을 것이 없으면 받기가 주요 버튼이 아니다.
        settings.WeeklyBossPicks = ["boss-0", "boss-1"];
        await model.LoadAsync();
        await SaveBoth("4-weekly-boss-fetched");
        window.Close();

        async Task SaveBoth(string name)
        {
            await Settle();
            Save(window, folder, name);
            app.Main.ToggleAuctionSplitCommand.Execute(null);
            await Settle();
            Save(window, folder, name + "-split");
            app.Main.ToggleAuctionSplitCommand.Execute(null);
        }

        static string Json(int cleared, params string[] bosses) => $$"""{"boss_contents":[{{string.Join(",", bosses)}}],"weekly_boss_clear_count":{{cleared}},"weekly_boss_clear_limit_count":12}""";

        static string Boss(string name, string difficulty, string cycle = "bossWeekly", bool clear = false, bool registered = true) =>
            $$"""{"content_name":"{{name}}","difficulty":"{{difficulty}}","cycle":"{{cycle}}","registration_flag":"{{(registered ? "true" : "false")}}","complete_flag":"{{(clear ? "true" : "false")}}"}""";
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
                        // 조회 시각이 없는 것은 지난 기록이다.
                        Banner(banner with { CombatPower = "1억 2345만 6780", SummaryText = "", CharacterImage = new("https://open.api.nexon.com/person.png") }),
                        Banner(banner with { Note = "12월 23일 16:54 조회", CombatPower = "123억 4567만 8901", SummaryText = "", CharacterImage = new("https://open.api.nexon.com/person.png") }),
                        Banner(banner with { Note = "12월 23일 16:54 조회", CombatPower = "1억 2345만 6780", SummaryText = "", CharacterImage = new("https://open.api.nexon.com/person-wide.png") }),
                        Banner(banner with { Note = "12월 23일 16:54 조회" }),
                    },
                });
                CharacterBanner Banner(BannerModel model) => new() { Width = width, DataContext = model };
            }
            var window = new Window { Width = 2650, Height = 2600, Content = rows };
            window.Show();
            await Settle();
            Save(window, folder, $"banner-{job}");
            window.Close();
        }
    }

    /// <summary>모든 직업의 배너. 일러스트의 얼굴이 보이는지, 내 캐릭터가 얼굴을 가리지 않는지 본다.</summary>
    [AvaloniaFact]
    public async Task 직업_캡처()
    {
        if (Environment.GetEnvironmentVariable("MAPLEDOCK_SHOTS") is not { Length: > 0 } folder) return;
        Directory.CreateDirectory(folder);
        foreach (var (index, jobs) in MapleImage.Jobs.Select(job => job.Name).Where(name => name.Length > 0).Chunk(12).Index())
        {
            var full = new WrapPanel { ItemSpacing = 10, LineSpacing = 10, Margin = new(10) };
            var thin = new WrapPanel { ItemSpacing = 10, LineSpacing = 10, Margin = new(10) };
            foreach (var job in jobs)
            {
                var banner = new BannerModel { Name = "시험캐릭터", Affiliation = $"스카니아 · {job} · 여섯글자길드 길드", Job = job };
                var mine = banner with { Note = "12월 23일 16:54 조회", CombatPower = "1억 2345만 6780", SummaryText = "", CharacterImage = new("https://open.api.nexon.com/person.png") };
                foreach (var width in new[] { 928, 768, 368 }) full.Children.Add(new CharacterBanner { Width = width, DataContext = mine });
                foreach (var width in new[] { 928, 768, 368 }) thin.Children.Add(new CharacterBanner { Width = width, DataContext = banner with { Note = "12월 23일 16:54 조회" } });
            }
            await Capture($"jobs-full-{index + 1}", full, 12 * 280 + 10);
            await Capture($"jobs-thin-{index + 1}", thin, 12 * 94 + 10);
        }

        async Task Capture(string name, Control content, double height)
        {
            var window = new Window { Width = 2104, Height = height, Content = content };
            window.Show();
            await Settle();
            Save(window, folder, name);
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

    /// <summary>시험 자료에 없는 스킬·심볼·HEXA·세팅·펫·캐시·일정. 모두 지어낸 값이다.</summary>
    internal static string? Sample(Uri address)
    {
        const string icon = "https://example.com/icon.png";
        string Day(int days) => DateTimeOffset.Now.AddDays(days).ToString("yyyy-MM-ddT23:59+09:00");
        string Each(int count, Func<int, string> item) => string.Join(",", Enumerable.Range(0, count).Select(item));
        string Skill(string name, int level) =>
            $$"""{"skill_name":"{{name}}","skill_level":{{level}},"skill_icon":"{{icon}}","skill_description":"[마스터 레벨 : 30]\n앞에 있는 적을 여러 번 공격한다.","skill_effect":"MP 120 소비, 최대 8명의 적을 450%의 데미지로 6번 공격","skill_effect_next":{{(level < 30 ? "\"MP 125 소비, 최대 8명의 적을 465%의 데미지로 6번 공격\"" : "null")}}}""";
        string Boss(int index, string name, string difficulty, string cycle, bool clear) =>
            $$"""{"content_name":"{{name}}","difficulty":"{{difficulty}}","cycle":"{{cycle}}","list_order_no":{{index}},"registration_flag":"true","complete_flag":"{{(clear ? "true" : "false")}}"}""";
        string Content(string name, int now, int max) => $$"""{"content_name":"{{name}}","type":"contents","registration_flag":"true","now_count":{{now}},"max_count":{{max}} }""";
        string Stat(int slot, string main, int level) =>
            $$"""{"slot_id":{{slot}},"main_stat_name":"{{main}}","main_stat_level":{{level}},"sub_stat_name_1":"보스 데미지 증가","sub_stat_level_1":6,"sub_stat_name_2":"주력 스탯 증가","sub_stat_level_2":7,"stat_grade":20}""";
        string HyperStats(int preset) => string.Join(",", new[] { "STR", "INT", "크리티컬 데미지", "방어율 무시", "보스 몬스터 공격 시 데미지 증가", "일반 몬스터 공격 시 데미지 증가", "획득 경험치", "아케인포스" }.Select((name, n) =>
        {
            var level = n == 0 || (n + preset) % 3 == 0 ? 0 : (n * 4 + preset * 3) % 15 + 1;
            return $$"""{"stat_type":"{{name}}","stat_level":{{level}},"stat_increase":{{(level == 0 ? "null" : $"\"{name} {level * 3}% 증가\"")}}}""";
        }));
        string Ability(string grade, params string[] values) =>
            $$"""{"ability_preset_grade":"{{grade}}","ability_info":[{{string.Join(",", values.Select((value, n) => $$"""{"ability_no":"{{n + 1}}","ability_grade":"{{(n == 0 ? grade : n == 1 ? "유니크" : "에픽")}}","ability_value":"{{value}}"}"""))}}]}""";
        string Stage(int count) => $$"""{"set_count":{{count}},"set_option":"공격력 +{{count * 10}}, 마력 +{{count * 10}}, 보스 몬스터 공격 시 데미지 +10%"}""";
        string Set(string name, int count, int full) =>
            $$"""{"set_name":"{{name}}","total_set_count":{{count}},"set_effect_info":[{{Each(Math.Max(0, count - 1), n => Stage(n + 2))}}],"set_option_full":[{{Each(full, n => Stage(n + 2))}}]}""";
        string Texts(params string[] texts) => $"[{string.Join(",", texts.Select(text => $"\"{text}\""))}]";
        string UnionStats(int preset) => Texts([.. new[] { "STR {0} 증가", "INT {0} 증가", "마력 {0} 증가", "크리티컬 데미지 {0}.00% 증가", "보스 몬스터 공격 시 데미지 {0}% 증가", "방어율 무시 {0}% 증가", "버프 지속시간 {0}% 증가", "획득 경험치 {0}.00% 증가" }
            .Where((_, n) => (n + preset) % 4 != 0).Select((text, n) => string.Format(System.Globalization.CultureInfo.InvariantCulture, text, 10 + n * 3 + preset))]);
        string Artifact(int preset) =>
            $$"""[{{string.Join(",", new[] { "올스탯 {0} 증가", "공격력, 마력 {0} 증가", "보스 몬스터 공격 시 데미지 {0}.00% 증가", "아이템 드롭률 {0}% 증가, 메소 획득량 {0}% 증가" }.Where((_, n) => n != preset).Select((text, n) => $$"""{"name":"{{string.Format(System.Globalization.CultureInfo.InvariantCulture, text, 15 * (n + preset))}}","level":{{n + preset}}}"""))}}]""";
        string Post(int number, string title, string rest = "") =>
            $$"""{"title":"{{title}}","url":"https://maplestory.nexon.com/News/{{number}}","notice_id":{{number}},"date":"{{Day(-number)}}"{{rest}}}""";
        string Event(int number, string title, int start, int? end) =>
            Post(number, title, $",\"date_event_start\":\"{Day(start)}\",\"date_event_end\":{(end is { } days ? $"\"{Day(days)}\"" : "null")}");
        return address.AbsolutePath.Split("v1/")[1] switch
        {
            "notice-event" => $$"""{"event_notice":[{{Event(1, "시험 출석 이벤트", -20, 0)}},{{Event(2, "이름이 아주 긴 시험 이벤트의 안내와 보상 교환 기한, 참여할 수 있는 캐릭터의 조건을 모두 적은 제목", -10, 5)}},{{Event(3, "시험 겨울 이벤트", -7, 40)}},{{Event(4, "시험 새해 이벤트", 3, 30)}},{{Event(5, "시험 상시 이벤트", -30, null)}},{{Event(6, "시험 가을 이벤트", -60, -2)}}]}""",
            "notice-update" => $$"""{"update_notice":[{{Each(12, n => Post(n + 1, n == 2 ? "이름이 아주 긴 시험 업데이트의 안내와 바뀐 점을 모두 적은 제목" : $"시험 업데이트 {n + 1}"))}}]}""",
            "notice" => $$"""{"notice":[{{Each(4, n => Post(n + 1, $"시험 점검 안내 {n + 1}"))}}]}""",
            "character/skill" => $$"""{"character_skill":[{{Each(address.Query("character_skill_grade") switch { "6" => 6, "5" => 14, "4" => 11, "hyperpassive" => 9, "1.5" or "2.5" => 0, _ => 5 }, n => Skill($"{address.Query("character_skill_grade")}차 {(n % 4 == 1 ? "아주 긴 이름의 " : "")}시험 스킬 {n + 1}", n * 7 % 30 + 1))}}]}""",
            "character/link-skill" => $$"""{"character_link_skill":[{{Each(12, n => Skill($"시험 링크 {n + 1}", n % 3 + 1))}}],"character_owned_link_skill":{{Skill("시험 내 링크", 2)}} }""",
            "character/symbol-equipment" => $$"""{"symbol":[{{Each(9, n => $$"""{"symbol_name":"{{(n < 6 ? "아케인심볼" : "어센틱심볼")}} : 시험 지역 {{n + 1}}","symbol_icon":"{{icon}}","symbol_force":"{{(n < 6 ? 220 : 70)}}","symbol_level":{{(n < 5 ? 20 : n == 5 ? 14 : n + 3)}},"symbol_other_effect_description":{{(n < 6 ? "null" : "\"성장 레벨 11 이상: 시험 보스 공격 시 데미지 +20%, 추가 경험치 획득 +10%\"")}},"symbol_int":"{{(n < 6 ? 2200 : 1700)}}","symbol_growth_count":{{(n == 5 ? 373 : n < 8 ? 60 * n : 0)}},"symbol_require_growth_count":{{(n == 5 ? 207 : n is 6 or 7 ? 900 : 0)}} }""")}}]}""",
            "character/hexamatrix" => $$"""{"character_hexa_core_equipment":[{{Each(9, n => $$"""{"hexa_core_name":"시험 코어 {{n + 1}}","hexa_core_level":{{(n == 8 ? 0 : n * 3 + 1)}},"hexa_core_event_level":{{(n < 7 ? 0 : 30)}},"hexa_core_type":"{{(n < 2 ? "스킬 코어" : n < 5 ? "마스터리 코어" : n < 8 ? "강화 코어" : "공용 코어")}}","linked_skill":["시험 스킬 {{n + 1}}","시험 스킬 {{n + 2}}"]}""")}}]}""",
            "character/hexamatrix-stat" => $$"""{"character_hexa_stat_core":[{{Stat(0, "크리티컬 데미지 증가", 8)}}],"character_hexa_stat_core_2":[{{Stat(0, "방어율 무시", 5)}}],"preset_hexa_stat_core":[{{Stat(0, "크리티컬 데미지 증가", 8)}},{{Stat(1, "공격력 증가", 6)}}],"preset_hexa_stat_core_2":[{{Stat(0, "방어율 무시", 5)}},{"slot_id":"1","main_stat_name":null,"main_stat_level":0}]}""",
            "character/hyper-stat" => $$"""{"use_preset_no":"2","hyper_stat_preset_1":[{{HyperStats(0)}}],"hyper_stat_preset_1_remain_point":1234,"hyper_stat_preset_2":[{{HyperStats(1)}}],"hyper_stat_preset_2_remain_point":15,"hyper_stat_preset_3":[{{HyperStats(2)}}],"hyper_stat_preset_3_remain_point":0}""",
            "character/ability" => $$"""{"preset_no":1,"ability_info":[],"remain_fame":1234567,"ability_preset_1":{{Ability("레전드리", "메소 획득량 20% 증가", "아이템 드롭률 15% 증가", "버프 스킬의 지속 시간 30% 증가")}},"ability_preset_2":{{Ability("유니크", "보스 몬스터 공격 시 데미지 10% 증가", "크리티컬 확률 20% 증가", "모든 능력치 10 증가, 최대 HP 300 증가")}},"ability_preset_3":null}""",
            "character/set-effect" => $$"""{"set_effect":[{{Set("시험 주화 세트", 1, 0)}},{{Set("시험 방어구 세트(마법사)", 4, 4)}},{{Set("이름이 아주 길어서 한 줄에 들어가지 않는 시험 장신구 세트", 7, 6)}},{{Set("시험 무기 세트", 2, 3)}}]}""",
            "user/union" => """{"union_level":8512,"union_grade":"시험 그랜드 마스터 유니온 3"}""",
            "user/union-raider" => $$"""{"use_preset_no":2,"union_state_stat":{{UnionStats(2)}},"union_raider_stat":{{Texts("STR, DEX, LUK 310 증가", "INT 420 증가", "크리티컬 확률 5% 증가", "보스 몬스터 공격 시 데미지 6% 증가", "공격 시 20%의 확률로 데미지 20% 증가", "적 공격마다 70%의 확률로 순수 HP의 8% 회복")}},"union_state_stat_preset":[{{string.Join(",", Enumerable.Range(1, 10).Select(n => $$"""{"preset_no":{{n}},"union_state_stat":{{(n <= 5 ? UnionStats(n) : "[]")}}}"""))}}]}""",
            "user/union-artifact" => $$"""{"use_preset_no":1,"union_artifact_effect":{{Artifact(1)}},"union_artifact_remain_ap":3,"union_artifact_preset_1":{"union_artifact_effect":{{Artifact(1)}},"union_artifact_remain_ap":3},"union_artifact_preset_2":{"union_artifact_effect":{{Artifact(2)}},"union_artifact_remain_ap":0},"union_artifact_preset_3":{"union_artifact_effect":[],"union_artifact_remain_ap":null} }""",
            "user/union-champion" => """{"champion_badge_total_info":[{"stat":"올스탯 40, 최대 HP/MP 2000 증가"},{"stat":"공격력/마력 20 증가"},{"stat":"보스 몬스터 공격 시 데미지 10% 증가"}]}""",
            "character/item-equipment" when address.Query("ocid") != "ocid-1" => OtherGear(),
            "character/item-equipment" => Gear().Replace("\"date_option_expire\":null", $"\"date_option_expire\":\"{Day(3)}\""),
            "character/pet-equipment" => $$"""{"pet_1_name":"시험 펫","pet_1_nickname":"별명","pet_1_icon":"{{icon}}","pet_1_date_expire":"{{Day(5)}}","pet_1_equipment":{"item_name":"시험 펫 장비","item_icon":"{{icon}}","item_date_expire":"{{Day(20)}}"} }""",
            "character/cashitem-equipment" => $$"""{"cash_item_equipment_base":[{"cash_item_equipment_part":"모자","cash_item_equipment_slot":"모자","cash_item_name":"시험 캐시 모자","cash_item_icon":"{{icon}}","date_expire":"expired"},{"cash_item_equipment_part":"망토","cash_item_equipment_slot":"망토","cash_item_name":"시험 캐시 망토","cash_item_icon":"{{icon}}","date_option_expire":"{{Day(2)}}"}]}""",
            "scheduler/character-state" => $$"""
                {"daily_contents":[{{Content("시험 사냥터", 2, 7)}},{{Content("시험 일일 퀘스트", 1, 1)}},{{Content("이름이 꽤 긴 시험 지역의 일일 퀘스트", 0, 1)}}],
                 "weekly_contents":[{{Content("시험 던전", 1, 1)}},{{Content("시험 주간 퀘스트", 1, 3)}},{{Content("시험 수로", 12500, 0)}},{{Content("시험 도장", 0, 0)}}],
                 "boss_contents":[{{Boss(1, "시험 보스 가", "hard", "bossWeekly", true)}},{{Boss(2, "시험 보스 나", "chaos", "bossWeekly", false)}},{{Boss(3, "이름이 긴 시험 보스 다", "normal", "bossWeekly", false)}},{{Boss(4, "시험 보스 라", "extreme", "bossMonthly", false)}},{{Boss(5, "시험 보스 마", "easy", "bossDaily", true)}},{{Boss(6, "스우", "hard", "bossWeekly", true)}},{{Boss(7, "가디언 엔젤 슬라임", "chaos", "bossWeekly", false)}},{{Boss(8, "루시드", "hard", "bossWeekly", false)}},{{Boss(9, "진 힐라", "normal", "bossWeekly", false)}},{{Boss(10, "검은 마법사", "hard", "bossMonthly", false)}},{{Boss(11, "윌", "normal", "bossWeekly", false)}},{{Boss(12, "카링", "easy", "bossWeekly", false)}},{{Boss(13, "림보", "normal", "bossWeekly", false)}},{{Boss(14, "벨로나", "easy", "bossWeekly", false)}},{{Boss(15, "자쿰", "easy", "bossDaily", true)}}],
                 "weekly_boss_clear_count":1,"weekly_boss_clear_limit_count":12}
                """,
            _ => null,
        };
    }

    /// <summary>처음 보이는 무기에 봉인, 소울 잠재능력, 익셉셔널을 더한다. 실제 응답에서 본 적이 없는 값이다.</summary>
    private static string Gear()
    {
        var gear = JsonNode.Parse(Stub.FixtureText("item-equipment"))!;
        var weapon = gear["item_equipment_preset_1"]!.AsArray().First(item => (string?)item!["item_equipment_slot"] == "무기")!;
        weapon["additional_potential_option_flag"] = "true";
        weapon["soul_potential_grade"] = "유니크";
        weapon["soul_potential_amplified_grade"] = 2;
        weapon["soul_potential_option_1"] = "공격력 +9%";
        weapon["soul_potential_option_2"] = "보스 몬스터 데미지 +20%";
        weapon["item_exceptional_option"] = JsonNode.Parse("""{"str":"15","dex":"15","int":"15","luk":"15","max_hp":"750","max_mp":"750","attack_power":"10","magic_power":"10","exceptional_upgrade":1}""");
        // 프리셋마다 다른 세트를 맞춘다.
        (int Preset, string Slot, string Name)[] sets =
        [
            (1, "모자", "에테르넬 시프반다나"), (1, "상의", "에테르넬 시프셔츠"), (1, "하의", "에테르넬 시프팬츠"), (1, "무기", "제네시스 가즈"),
            (1, "신발", "아케인셰이드 시프슈즈"), (1, "장갑", "아케인셰이드 시프글러브"), (1, "망토", "아케인셰이드 시프케이프"), (1, "어깨장식", "아케인셰이드 시프숄더"),
            (1, "눈장식", "마력이 깃든 안대"), (1, "벨트", "몽환의 벨트"), (1, "귀고리", "에스텔라 이어링"), (1, "얼굴장식", "트와일라이트 마크"),
            (2, "모자", "앱솔랩스 시프캡"), (2, "장갑", "앱솔랩스 시프글러브"),
        ];
        foreach (var (preset, slot, name) in sets) gear[$"item_equipment_preset_{preset}"]!.AsArray().First(item => (string?)item!["item_equipment_slot"] == slot)!["item_name"] = name;
        return gear.ToJsonString(new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
    }

    /// <summary>비교할 상대의 장비. 별과 잠재능력이 군데군데 다르고, 빈 자리와 긴 이름이 있다.</summary>
    private static string OtherGear()
    {
        var gear = JsonNode.Parse(Gear())!;
        foreach (var items in new[] { "item_equipment", "item_equipment_preset_1", "item_equipment_preset_2", "item_equipment_preset_3" }.Select(name => gear[name]?.AsArray()).OfType<JsonArray>())
        {
            foreach (var (index, item) in items.ToList().Index())
            {
                if (index % 3 == 0) item!["starforce"] = "22";
                if (index % 4 == 1) item!["potential_option_grade"] = "레전드리";
                if ((string?)item!["item_equipment_slot"] == "신발") item["item_name"] = "이름이 아주 길어 한 줄에 다 들어가지 않는 시험 신발";
                if ((string?)item["item_equipment_slot"] == "장갑") items.Remove(item);
            }
        }
        return gear.ToJsonString(new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
    }

    /// <summary>시험하나(ocid-1)의 지난 열흘. 장비를 바꾼 날, 레벨이 오른 날, 둘 다인 날, 심볼을 올린 날, 프리셋을 바꾼 날을 섞는다.</summary>
    private static async Task SeedHistory(SnapshotStore store)
    {
        var today = GameDate.Containing(DateTimeOffset.UtcNow);
        (int Level, long Power, int Star, string Grade, string Hat, int Preset)[] days =
        [
            (250, 98_000_000, 17, "유니크", "낡은 모자", 1), (250, 98_000_000, 17, "유니크", "낡은 모자", 1),
            (250, 104_500_000, 18, "유니크", "낡은 모자", 1), (251, 105_100_000, 18, "유니크", "낡은 모자", 1),
            (251, 105_100_000, 18, "유니크", "낡은 모자", 1), (251, 112_800_000, 18, "레전드리", "새 모자", 1),
            (251, 61_000_000, 18, "레전드리", "새 모자", 2), (251, 112_800_000, 18, "레전드리", "새 모자", 1),
            (251, 113_400_000, 18, "레전드리", "새 모자", 1), (252, 123_456_780, 19, "레전드리", "새 모자", 1),
        ];
        foreach (var (index, day) in days.Index())
        {
            var date = today.AddDays(index - days.Length);
            // 마지막에서 둘째 날에는 추가옵션과 특수 반지만 바뀐다.
            var (added, ring) = index >= 8 ? (45, 4) : (30, 3);
            string Item(string slot, string name, int star, string grade) =>
                $$"""{"item_equipment_slot":"{{slot}}","item_name":"{{name}}","starforce":"{{star}}","item_add_option":{"int":"{{added}}","magic_power":"5","all_stat":"3"},"special_ring_level":{{(slot == "반지1" ? ring : 0)}},"potential_option_grade":"{{grade}}","potential_option_1":"INT +12%","potential_option_2":"INT +9%"}""";
            var boss = $"[{Item("무기", "시험 지팡이", day.Star, day.Grade)},{Item("모자", day.Hat, 17, "유니크")},{Item("반지1", "시험 특수 반지", 0, "유니크")}]";
            var hunt = $"[{Item("무기", "사냥 지팡이", 12, "에픽")}]";
            await store.SaveRecordAsync(Stub.Utf8($$"""{"character_level":{{day.Level}},"character_exp_rate":"{{40 + index}}.500"}"""), CharacterResource.Basic, "ocid-1", date);
            await store.SaveRecordAsync(Stub.Utf8($$"""{"final_stat":[{"stat_name":"전투력","stat_value":"{{day.Power}}"},{"stat_name":"INT","stat_value":"{{day.Power / 2500}}"},{"stat_name":"LUK","stat_value":"{{4000 + index * 12}}"},{"stat_name":"HP","stat_value":"{{1_050_000 + index * 2400}}"},{"stat_name":"마력","stat_value":"{{4200 + day.Star * 10}}"},{"stat_name":"보스 몬스터 데미지","stat_value":"{{300 + day.Star}}.00"},{"stat_name":"크리티컬 데미지","stat_value":"{{(index == 9 ? "82.50" : "85.00")}}"},{"stat_name":"방어율 무시","stat_value":"{{90 + day.Star / 10m}}"}]}"""), CharacterResource.Stat, "ocid-1", date);
            await store.SaveRecordAsync(Stub.Utf8($$"""{"preset_no":{{day.Preset}},"item_equipment_preset_1":{{boss}},"item_equipment_preset_2":{{hunt}}}"""), CharacterResource.ItemEquipment, "ocid-1", date);
            if (index is 7 or 8)
            {
                await store.SaveRecordAsync(
                    Stub.Utf8($$"""{"symbol":[{"symbol_name":"아케인심볼 : 시험 지역","symbol_level":{{index + 5}}}]}"""), CharacterResource.SymbolEquipment, "ocid-1", date);
            }
        }
    }

    /// <summary>지난 엿새의 스타포스, 큐브, 소울 잠재능력 이력.</summary>
    private static async Task SeedEnhancements(SnapshotStore store)
    {
        var last = GameDate.LatestRecorded(DateTimeOffset.UtcNow);
        var id = 0;
        string Star(string date, int before, string result, string character) =>
            $$"""{"id":"s{{id++}}","target_item":"시험 모자","item_upgrade_result":"{{result}}","before_starforce_count":{{before}},"after_starforce_count":{{(result == "성공" ? before + 1 : result == "파괴" ? 12 : before)}},"upgrade_item":"","character_name":"{{character}}","date_create":"{{date}}T17:28:31.000+09:00"}""";
        string Cube(string date, string name, string old, string current, string character, string item, int stack, string side = "") =>
            $$"""{"id":"c{{id++}}","cube_type":"{{name}}","target_item":"{{item}}","upgrade_guarantee_count":{{stack}},"character_name":"{{character}}","date_create":"{{date}}T01:00:00.000+09:00","before_{{side}}potential_option":[{"value":"a","grade":"{{old}}"}],"after_{{side}}potential_option":[{"value":"b","grade":"{{current}}"}]}""";
        string Soul(string date, string result, string old, string current, int stack) =>
            $$"""{"id":"p{{id++}}","item_upgrade_result":"{{result}}","target_item":"시험 무기","upgrade_guarantee_count":{{stack}},"character_name":"시험하나","date_create":"{{date}}T00:30:00.000+09:00","before_soul_potential_option":[{"value":"a","grade":"{{old}}"}],"after_soul_potential_option":[{"value":"b","grade":"{{current}}"}]}""";
        var server = new StubTransport(address =>
        {
            var date = address.Query("date")!;
            var day = (int)(DateOnly.Parse(last.ToString()).DayNumber - DateOnly.Parse(date).DayNumber);
            string[] items = (address.Resource(), day) switch
            {
                ("starforce", 0) => [.. Enumerable.Range(0, 14).Select(n => Star(date, 17, n % 3 == 0 ? "성공" : "실패", "시험하나")), Star(date, 18, "성공", "시험하나"), Star(date, 18, "파괴", "시험하나")],
                ("starforce", 2) => [.. Enumerable.Range(0, 9).Select(n => Star(date, 15 + n % 3, n % 2 == 0 ? "성공" : "실패", "시험둘"))],
                ("starforce", 5) => [.. Enumerable.Range(0, 22).Select(n => Star(date, 12 + n % 6, n % 4 != 0 ? "성공" : "실패", "시험하나"))],
                ("cube", 1) => [.. Enumerable.Range(0, 18).Select(n => Cube(date, "블랙 큐브", "유니크", n == 17 ? "레전드리" : "유니크", "시험하나", n < 12 ? "시험 모자" : "이름이 조금 긴 시험 장갑", n < 12 ? 12 - n : 0))],
                ("cube", 3) => [.. Enumerable.Range(0, 7).Select(n => Cube(date, "화이트 에디셔널 큐브", "에픽", n == 3 ? "유니크" : "에픽", "시험둘", "시험 무기", 7 - n, "additional_"))],
                ("soul-potential", 1) => [Soul(date, "성공", "에픽", "유니크", 0), Soul(date, "실패", "에픽", "에픽", 2), .. Enumerable.Range(0, 2).Select(_ => Soul(date, "모르는 결과", "에픽", "에픽", 1))],
                _ => [],
            };
            return (200, $$"""{"count":{{items.Length}},"next_cursor":null,"{{address.Resource().Replace('-', '_')}}_history":[{{string.Join(",", items)}}]}""");
        });
        var account = AccountId.Parse("account")!;
        await Loader(server, store, perDay: 1000).LoadEnhancementsAsync(await store.EnhancementPlanAsync(account, last.AddDays(-5), last, includesSoul: true));
    }

    /// <summary>키 없이 닉네임으로 보는 앱. 첫 화면부터 한도를 다 쓴 알림까지.</summary>
    [AvaloniaTheory]
    [InlineData(1200, 800)]
    [InlineData(1040, 600)]
    public async Task 키_없는_화면_캡처(int width, int height)
    {
        if (Environment.GetEnvironmentVariable("MAPLEDOCK_SHOTS") is not { Length: > 0 } root) return;
        var folder = Path.Combine(root, $"{width}x{height}");
        Directory.CreateDirectory(folder);
        var refusal = default((int, string)?);
        var app = new TestApp(Open(), new MemoryKeyStore(), Server.Fixtures(), lookup: new StubTransport(address => refusal ?? LookupServer.Answer(address)));
        var window = new MainWindow { DataContext = app.Main, Width = width, Height = height };
        window.Show();
        await Wait(() => app.Main.Detail is LookupForm);
        Save(window, folder, "k0-first");
        refusal = (429, LookupServer.Error("VISITOR_LIMIT", "오늘 볼 수 있는 만큼 다 봤습니다. 내 API 키를 넣으면 바로 볼 수 있습니다."));
        app.Main.NewName = "시험하나";
        await app.Main.AddCommand.ExecuteAsync(null);
        await Settle();
        Save(window, folder, "k0-refused");
        app.Access.AskKeyCommand.Execute(null);
        await Settle();
        Save(window, folder, "k0-key");
        ((KeyForm)app.Main.Detail!).CloseCommand!.Execute(null);
        refusal = null;
        app.Main.NewName = "시험하나";
        await app.Main.AddCommand.ExecuteAsync(null);
        var model = (CharacterModel)app.Main.Detail!;
        await Wait(() => model.Overview is OverviewModel && !model.IsRefreshing);
        foreach (var page in new[] { CharacterPage.Overview, CharacterPage.Skills, CharacterPage.Growth, CharacterPage.History, CharacterPage.Loadout, CharacterPage.Scheduler })
        {
            await model.SelectPageCommand.ExecuteAsync(page);
            await Settle();
            Save(window, folder, $"k1-{page}");
        }
        await model.SelectPageCommand.ExecuteAsync(CharacterPage.Loadout);
        window.Height = 1500;
        await Settle();
        Save(window, folder, "k1-Loadout-tall");
        window.Height = height;
        refusal = (429, LookupServer.Error("SHARED_LIMIT", "지금은 찾는 사람이 많습니다. 내 API 키를 넣으면 바로 볼 수 있습니다."));
        await model.SelectPageCommand.ExecuteAsync(CharacterPage.Symbols);
        await Settle();
        Save(window, folder, "k2-limit");
        refusal = null;
        app.Main.Selected = app.Main.Worlds[0];
        await Settle();
        Save(window, folder, "k3-picker");
        // 키보드로 온 카드에는 숨기거나 빼는 버튼이 보인다.
        window.GetVisualDescendants().OfType<Button>().First(button => button.Classes.Contains("hide")).Focus(NavigationMethod.Tab);
        await Settle();
        Save(window, folder, "k3-picker-focus");
        foreach (var destination in new[] { Destination.WeeklyBoss, Destination.Enhancement, Destination.News, Destination.DummyDamage, Destination.Settings })
        {
            app.Main.Selected = app.PageRow(destination);
            if (app.Main.Detail is MapleDock.App.News.NewsModel news) await Wait(() => !news.IsRefreshing);
            await Settle();
            Save(window, folder, $"k3-{destination}");
        }
        window.Close();
    }

    internal static void Save(TopLevel window, string folder, string name)
    {
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        using var frame = window.CaptureRenderedFrame();
        // 파일로 바로 쓰는 쪽은 곧 없어진다고 하지만 시험 도구에는 충분하다.
#pragma warning disable CS0618
        frame?.Save(Path.Combine(folder, name + ".png"));
#pragma warning restore CS0618
    }

    internal static async Task Settle()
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
