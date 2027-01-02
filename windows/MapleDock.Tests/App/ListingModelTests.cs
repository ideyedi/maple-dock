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
using MapleDock.App.Listing;
using MapleDock.Core.Models;
using MapleDock.Core.Storage;

namespace MapleDock.Tests.App;

/// <summary>매물 추옵 계산. 급을 세는 규칙은 AdditionalGradeTests 가 본다.</summary>
public class ListingModelTests : StoreTests
{
    [Fact]
    public void 처음에는_STR_과_방어구이고_결과가_없다()
    {
        var model = new ListingModel();
        Assert.Equal(["STR", "DEX", "INT", "LUK"], model.MainStats.Select(tab => tab.Title));
        Assert.Equal(["방어구·장신구", "무기"], model.Kinds.Select(tab => tab.Title));
        Assert.Equal(("STR", "방어구·장신구"), Selected(model));
        Assert.Equal(["추가 STR", "추가 공격력", "추가 올스탯 %"], Labels(model));
        AssertShows(model);
    }

    [Fact]
    public void 주스탯을_바꾸면_숫자는_그대로고_칸의_이름과_기준이_바뀐다()
    {
        var model = new ListingModel();
        model.SelectMainCommand.Execute(ItemOption.Luk);
        Write(model, "60", "5", "1");
        Assert.Equal(new AdditionalGrade("추가옵션 90급", "LUK 1 = 1급, 공격력 1 = 4급, 올스탯 1% = 10급"), model.Grade);

        model.SelectMainCommand.Execute(ItemOption.Int);
        Assert.Equal(["추가 INT", "추가 마력", "추가 올스탯 %"], Labels(model));
        Assert.Equal(["60", "5", "1"], model.Fields.Select(field => field.Text));
        Assert.Equal(new AdditionalGrade("추가옵션 90급", "INT 1 = 1급, 마력 1 = 4급, 올스탯 1% = 10급"), model.Grade);
    }

    [Fact]
    public void 무기는_추로_세고_표에_없으면_알린다()
    {
        var model = new ListingModel();
        model.SelectMainCommand.Execute(ItemOption.Int);
        model.SelectKindCommand.Execute(true);
        Assert.Equal(["요구 레벨", "기본 마력", "추가 마력"], Labels(model));
        AssertShows(model);

        // 레벨만 적은 도중에도 알린다. 웹과 같다.
        Write(model, "200", null, null);
        AssertShows(model, notInTable: ListingText.NotInTable);
        Write(model, "200", "283", "136");
        AssertShows(model, "추가옵션 2추");
        Write(model, "200", "283", "135");
        AssertShows(model, notInTable: ListingText.NotInTable);

        // 추가옵션이 없는 무기는 잘못 적은 것이 아니다.
        Write(model, "200", "283", "0");
        AssertShows(model, notInTable: "마력 추가옵션이 없습니다.");
        model.SelectMainCommand.Execute(ItemOption.Luk);
        AssertShows(model, notInTable: "공격력 추가옵션이 없습니다.");
    }

    [Theory]
    [InlineData("육십"), InlineData("-5"), InlineData("+5"), InlineData("1.5"), InlineData("1 2"), InlineData("１２")]
    public void 숫자가_아니면_어느_칸인지_알린다(string text)
    {
        var model = new ListingModel();
        Write(model, "60", null, text);
        AssertShows(model, wrong: "추가 올스탯 칸에는 숫자만 적어 주세요.");
        // 여럿이면 앞 칸만 적는다.
        Write(model, text, null, text);
        AssertShows(model, wrong: "추가 STR 칸에는 숫자만 적어 주세요.");

        // 무기에서는 표에 없다는 말과 겹치지 않는다.
        model.SelectKindCommand.Execute(true);
        Write(model, "200", text, null);
        AssertShows(model, wrong: "기본 공격력 칸에는 숫자만 적어 주세요.");
    }

    [Fact]
    public void 비운_칸은_0_이고_모두_비우면_결과를_지운다()
    {
        var model = new ListingModel();
        Write(model, " 60 ", null, " ");
        AssertShows(model, "추가옵션 60급");
        Write(model, "0", "", null);
        AssertShows(model, "추가옵션 0급");
        Write(model, "", " ", null);
        AssertShows(model);
    }

    [Fact]
    public void 장비_종류를_바꿨다_돌아와도_적은_것이_남는다()
    {
        var model = new ListingModel();
        Write(model, "60", "5", "1");
        model.SelectKindCommand.Execute(true);
        AssertShows(model);
        Write(model, "200", "283", "136");
        model.SelectKindCommand.Execute(false);
        AssertShows(model, "추가옵션 90급");
        model.SelectKindCommand.Execute(true);
        AssertShows(model, "추가옵션 2추");
    }

    [Fact]
    public void 보던_캐릭터가_바뀔_때만_주스탯을_맞춘다()
    {
        var model = new ListingModel();
        model.Follow(null);
        Assert.Equal("STR", Selected(model).Main);
        model.Follow(Character("ocid-1", "비숍"));
        Assert.Equal("INT", Selected(model).Main);

        model.SelectMainCommand.Execute(ItemOption.Dex);
        model.Follow(Character("ocid-1", "비숍"));
        Assert.Equal("DEX", Selected(model).Main);

        // 셀 기준이 없는 직업이면 고른 것을 둔다.
        model.Follow(Character("ocid-2", "제논"));
        Assert.Equal("DEX", Selected(model).Main);
        model.Follow(Character("ocid-3", "나이트로드"));
        Assert.Equal("LUK", Selected(model).Main);
    }

    [AvaloniaFact]
    public async Task 키보드로_차례대로_옮기고_골라도_초점이_남는다()
    {
        var window = await OpenListing();
        Buttons(window).First().Focus(NavigationMethod.Tab);
        var passed = new List<string?> { FocusedName(window) };
        for (var i = 0; i < 8; i++)
        {
            Press(window, PhysicalKey.Tab);
            passed.Add(FocusedName(window));
        }
        Assert.Equal(["STR, 선택됨", "DEX", "INT", "LUK", "방어구·장신구, 선택됨", "무기", "추가 STR", "추가 공격력", "추가 올스탯 %"], passed);

        foreach (var (title, key) in new[] { ("INT", PhysicalKey.Enter), ("무기", PhysicalKey.Space) })
        {
            Buttons(window).Single(button => button.Content is string text && text == title).Focus(NavigationMethod.Tab);
            Press(window, key);
            await Until(() => FocusedName(window) == $"{title}, 선택됨");
            await ScreenCaptures.Settle();
            Assert.Equal($"{title}, 선택됨", FocusedName(window));
        }
        // 고른 뒤의 Tab 은 새로 놓인 칸으로 간다.
        Press(window, PhysicalKey.Tab);
        Assert.Equal("요구 레벨", FocusedName(window));
        window.KeyTextInput("200");
        Press(window, PhysicalKey.Enter);
        Assert.Equal(("요구 레벨", "200"), (FocusedName(window), (window.FocusManager?.GetFocusedElement() as TextBox)?.Text));
        window.Close();
    }

    /// <summary>폭이 셋으로 나누어떨어지지 않아도 마지막 칸의 테두리가 잘리지 않는다.</summary>
    [AvaloniaTheory]
    [InlineData(400), InlineData(401), InlineData(402), InlineData(479), InlineData(480), InlineData(481), InlineData(960)]
    public void 칸_셋이_카드_안쪽에_꼭_맞는다(double width)
    {
        var model = new ListingModel();
        var window = new Window { Width = width, Height = 600, Content = new ListingView { DataContext = model } };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var card = window.GetVisualDescendants().OfType<Border>().Single(border => border.Classes.Contains("panel"));
        var last = window.GetVisualDescendants().OfType<TextBox>().Last();
        Assert.Equal(card.Bounds.Width - card.Padding.Right, last.TranslatePoint(new Point(last.Bounds.Width, 0), card)!.Value.X);

        // 급과 추는 게임에 없는 말이라 누구의 기준인지 함께 보인다.
        Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(), text => text.IsEffectivelyVisible && text.Text?.Contains("유저들이 쓰는 기준") == true);

        // 결과의 글이 길어져도 카드의 폭은 그대로다.
        var before = card.Bounds.Width;
        model.SelectKindCommand.Execute(true);
        Write(model, "200");
        Dispatcher.UIThread.RunJobs();
        Assert.NotNull(model.NotInTable);
        Assert.Equal(before, card.Bounds.Width);
        window.Close();
    }

    /// <summary>MAPLEDOCK_SHOTS 에 폴더를 주었을 때만 상태마다 그림으로 뜬다(<see cref="ScreenCaptures"/>).</summary>
    [AvaloniaTheory]
    [InlineData(1040, 680), InlineData(1600, 1000)]
    public async Task 상태마다_캡처(int width, int height)
    {
        if (Environment.GetEnvironmentVariable("MAPLEDOCK_SHOTS") is not { Length: > 0 } root) return;
        var folder = Path.Combine(root, $"{width}x{height}");
        Directory.CreateDirectory(folder);
        var window = await OpenListing(width, height);
        var main = (MainModel)window.DataContext!;
        var model = (ListingModel)main.Detail!;
        foreach (var prefix in new[] { "listing", "listing-split" })
        {
            model.SelectKindCommand.Execute(false);
            model.SelectMainCommand.Execute(ItemOption.Luk);
            await Save(prefix, "empty", null, null, null);
            await Save(prefix, "gear", "48", "5", "6");
            await Save(prefix, "wrong", "육십", null, null);
            model.SelectKindCommand.Execute(true);
            model.SelectMainCommand.Execute(ItemOption.Int);
            await Save(prefix, "weapon", "200", "283", "136");
            await Save(prefix, "not-in-table", "200", "283", "135");
            await Save(prefix, "no-added", "200", "283", "0");
            main.ToggleAuctionSplitCommand.Execute(null);
        }
        window.Close();

        async Task Save(string prefix, string state, params string?[] texts)
        {
            Write(model, texts);
            await ScreenCaptures.Settle();
            ScreenCaptures.Save(window, folder, $"{prefix}-{state}");
        }
    }

    private async Task<MainWindow> OpenListing(int width = 1200, int height = 800)
    {
        var app = new TestApp(Open(), new MemoryKeyStore(), Server.Fixtures());
        var window = new MainWindow { DataContext = app.Main, Width = width, Height = height };
        window.Show();
        app.Main.Selected = app.PageRow(Destination.Listing);
        await ScreenCaptures.Settle();
        return window;
    }

    private static void Write(ListingModel model, params string?[] texts)
    {
        foreach (var (field, text) in model.Fields.Zip(texts)) field.Text = text;
    }

    /// <summary>결과 자리에는 하나만 보인다.</summary>
    private static void AssertShows(ListingModel model, string? grade = null, string? wrong = null, string? notInTable = null) =>
        Assert.Equal((grade, wrong, notInTable), (model.Grade?.Title, model.Wrong, model.NotInTable));

    private static IEnumerable<string> Labels(ListingModel model) => model.Fields.Select(field => field.Label);

    private static (string Main, string Kind) Selected(ListingModel model) =>
        (model.MainStats.Single(tab => tab.IsSelected).Title, model.Kinds.Single(tab => tab.IsSelected).Title);

    private static SavedCharacter Character(string ocid, string job) => new(ocid, "시험", "루나", job, 260, CharacterOrigin.Account);

    private static IEnumerable<Button> Buttons(Window window) =>
        window.GetVisualDescendants().OfType<ListingView>().Single().GetVisualDescendants().OfType<Button>().Where(button => button.Classes.Contains("choice"));

    private static string? FocusedName(Window window) =>
        window.FocusManager?.GetFocusedElement() is Control control ? AutomationProperties.GetName(control) ?? (control as Button)?.Content as string : null;

    private static void Press(Window window, PhysicalKey key)
    {
        window.KeyPressQwerty(key, RawInputModifiers.None);
        window.KeyReleaseQwerty(key, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
    }
}
