using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CommunityToolkit.Mvvm.Input;
using MapleDock.App.Characters;
using MapleDock.App.Growth;
using MapleDock.App.Hexa;
using MapleDock.App.Skills;
using MapleDock.Core.Models;
using MapleDock.Core.Storage;

namespace MapleDock.Tests.App;

/// <summary>좁은 폭에서 잘리거나 어긋나지 않는지.</summary>
public class NarrowLayoutTests : StoreTests
{
    /// <summary>최소 창에서 옥션을 나눈 폭.</summary>
    private const double SplitWidth = 400;
    private const double Margin = 16;

    [AvaloniaFact]
    public async Task 심볼과_HEXA_를_채우는_동안_멈추기가_화면_안에_든다()
    {
        var store = Open();
        var app = new TestApp(store, new MemoryKeyStore("dummy"), Server.Fixtures());
        await app.Access.LoadAsync();
        var runner = new BackfillRunner(app.Access, store);
        using var model = new GrowthModel("a", null, store, runner, app.Access);
        var window = Show(new GrowthView { DataContext = model }, SplitWidth);
        var last = GameDate.LatestRecorded(DateTimeOffset.UtcNow);
        var running = runner.Start(new BackfillPlan(last.AddDays(-364), last, [], 365, 0), "a");
        // 받을 것이 없어 곧 끝나므로, 끝났다는 소식을 받기 전에 놓인 자리를 본다.
        window.UpdateLayout();
        Assert.Equal("심볼·HEXA 0 / 365일", model.ProgressText);
        var stop = window.GetVisualDescendants().OfType<Button>().Single(button => button.Content is "멈추기");
        var text = window.GetVisualDescendants().OfType<TextBlock>().Single(text => text.Text == model.ProgressText);
        // 시험 글꼴은 실제보다 넓다. 글자를 뺀 자리로 재고, 가장 긴 "심볼·HEXA 1000 / 1095일"의 실제 폭 156 이 들어가는지 본다.
        var left = SplitWidth - Margin - (Right(stop, window) - text.Bounds.Width);
        Assert.True(left >= 160, $"글자에 남는 폭 {left}");
        window.Close();
        await running;
    }

    [AvaloniaFact]
    public void 고른_스킬의_긴_이름은_줄을_바꾼다()
    {
        var skill = new Skill("이름이 아주 길어서 설명 칸 한 줄에는 다 들어가지 않는 시험용 스킬의 이름", 1, null, null, null, null);
        var window = Show(new SkillsView { DataContext = new SkillsModel([("5차 스킬", [skill])]) }, 800);
        var name = window.GetVisualDescendants().OfType<TextBlock>().Single(text => text.Text == skill.Name && text.FontSize == 19);
        Assert.True(Right(name, window) <= 800 - Margin * 2, $"{Right(name, window)}");
        Assert.True(name.TextLayout.TextLines.Count > 1);
        window.Close();
    }

    [AvaloniaFact]
    public void 만료의_줄인_이름은_도구_설명으로_다시_본다()
    {
        const string name = "이름이 길어 한 줄에 다 들어가지 않는 시험용 펫";
        var item = new ExpirationItem("1", ExpirationCategory.Pet, "펫 1", name, null, new ItemExpiry(DateTimeOffset.UnixEpoch));
        var window = Show(new ExpirationView { DataContext = new ExpirationModel([item], DateTimeOffset.UnixEpoch) }, SplitWidth);
        var label = window.GetVisualDescendants().OfType<TextBlock>().Single(text => text.Text == name);
        Assert.Equal(name, ToolTip.GetTip(label));
        window.Close();
    }

    [AvaloniaTheory]
    [InlineData(SplitWidth), InlineData(320)]
    public void 목표_레벨은_좁아도_잘리지_않는다(double width)
    {
        var model = new HexaModel(new HexaMatrix([new("이름이 아주 길어서 한 줄에 다 들어가지 않는 시험 코어", 1, 0, "공용 코어", [])]), null) { OwnedFragments = "9999999" };
        var window = Show(new HexaView { DataContext = model }, width);
        model.PickAllCommand.Execute(30);
        Dispatcher.UIThread.RunJobs();
        var goals = window.GetVisualDescendants().OfType<StackPanel>().Single(panel => panel.Name == "Goals");
        Control[] shown = [.. goals.GetVisualDescendants().Concat(window.GetVisualDescendants().OfType<GoalBox>()).OfType<Control>().Where(control => control is TextBlock or Button or TextBox or GoalBox && control.IsEffectivelyVisible)];
        Assert.Contains(shown, control => control is TextBlock { Text: "가진 조각으로 모두 올릴 수 있습니다" });
        Assert.All(shown, control => Assert.InRange(Right(control, window), 0, width - Margin));
        window.Close();
    }

    /// <summary>탭 줄이 줄어드는 단계가 바뀌는 폭을 모두 지난다.</summary>
    [AvaloniaFact]
    public async Task 어느_폭에서도_마지막_탭이_탭_줄_안에_든다()
    {
        var app = new TestApp(Open(), new MemoryKeyStore("dummy"), Server.Fixtures());
        await app.Access.LoadAsync();
        using var model = new CharacterModel("a", app.Access, Open()) { AuctionCommand = new RelayCommand(() => { }) };
        var view = new CharacterView { DataContext = model };
        var window = Show(view, SplitWidth);
        for (var width = SplitWidth; width <= 1200; width += 4)
        {
            window.Width = width;
            Dispatcher.UIThread.RunJobs();
            var tabs = view.FindControl<ItemsControl>("Tabs")!;
            var last = tabs.GetVisualDescendants().OfType<Button>().Last();
            Assert.True(Right(last, tabs) <= tabs.Bounds.Width, $"폭 {width}: {Right(last, tabs)} > {tabs.Bounds.Width}");
            // 아무리 좁아도 이름은 남는다.
            Assert.Equal(CharacterTabs.All.Select(group => group.Title), tabs.GetVisualDescendants().OfType<TextBlock>().Where(text => text.IsEffectivelyVisible).Select(text => text.Text));
        }
        window.Close();
    }

    /// <summary>시험 글꼴은 폭이 정수라 화면으로는 드러나지 않는다.</summary>
    [Fact]
    public void 탭의_글자_폭은_놓일_때처럼_정수로_올려_센다()
    {
        // 여백 32 + 탭 (26 + 40) × 6 + 버튼 34
        Assert.Equal(TabBarFit.ActionIcons, TabBar.Fit(462, [.. Enumerable.Repeat(25.5, 6)], 0, [100]));
        Assert.Equal(TabBarFit.Names, TabBar.Fit(461, [.. Enumerable.Repeat(25.5, 6)], 0, [100]));
    }

    [AvaloniaTheory]
    [InlineData("daily"), InlineData("level")]
    public void 그래프의_날짜는_첫_점과_마지막_점에_맞춘다(string kind)
    {
        var first = GameDate.Parse("2026-10-01")!.Value;
        var chart = new GrowthChartCanvas
        {
            Kind = kind,
            Records = [new(first, 250, 10, null, null), new(first.AddDays(9), 251, 10, null, null)],
            Growth = [new(first, 0.5, null), new(first.AddDays(9), 0.5, null)],
        };
        var window = Show(chart, 336);
        var dates = chart.Children.OfType<TextBlock>().TakeLast(2).ToList();
        Assert.Equal((12, 336 - 12), (dates[0].Bounds.Left, Math.Round(dates[1].Bounds.Right, 3)));
        window.Close();
    }

    private static Window Show(Control view, double width)
    {
        var window = new Window { Width = width, Height = 700, Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    private static double Right(Control control, Visual within) => control.TranslatePoint(new(control.Bounds.Width, 0), within)!.Value.X;
}
