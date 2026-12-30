using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using MapleDock.App.Characters;
using MapleDock.App.Enhancement;
using MapleDock.App.Hexa;
using MapleDock.App.Settings;
using MapleDock.App.Shared;
using MapleDock.App.Skills;
using MapleDock.Core.Bosses;
using MapleDock.Core.Models;

namespace MapleDock.Tests.App;

/// <summary>화면 읽기가 읽는 이름.</summary>
public class AccessibleNameTests : StoreTests
{
    private static readonly Skill First = new("시험 스킬", 11, null, null, null, null);
    private static readonly Skill Second = new("다른 스킬", 13, null, null, null, null);

    [AvaloniaFact]
    public void 스킬_칸은_이름과_레벨로_읽고_고른_것을_알린다()
    {
        var model = new SkillsModel([("5차 스킬", [First, Second])]);
        var window = Show(new SkillsView { DataContext = model });
        Assert.Equal(["시험 스킬, 레벨 11, 선택됨", "다른 스킬, 레벨 13"], Cells());
        model.SelectCommand.Execute(Second);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(["시험 스킬, 레벨 11", "다른 스킬, 레벨 13, 선택됨"], Cells());
        window.Close();

        IEnumerable<string?> Cells() => window.GetVisualDescendants().OfType<Button>().Where(button => button.Tag is Skill).Select(Name);
    }

    [AvaloniaFact]
    public void 거르는_버튼은_고른_것을_알린다()
    {
        var model = new ExpirationModel([], DateTimeOffset.UnixEpoch);
        var window = Show(new ExpirationView { DataContext = model });
        Assert.Equal(["전체 (0), 선택됨", "장비 (0)", "펫 (0)", "캐시 (0)"], Choices());
        model.SelectCategoryCommand.Execute(ExpirationCategory.Pet);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(["전체 (0)", "장비 (0)", "펫 (0), 선택됨", "캐시 (0)"], Choices());
        window.Close();

        IEnumerable<string?> Choices() => window.GetVisualDescendants().OfType<Button>().Where(button => button.Classes.Contains("choice")).Select(Name);
    }

    [Theory]
    [InlineData(false, "", "만료"), InlineData(true, "", "만료, 선택됨")]
    [InlineData(false, "2", "만료, 곧 만료 2건"), InlineData(true, "2", "만료, 곧 만료 2건, 선택됨")]
    public void 캐릭터_탭은_고른_것을_알린다(bool isSelected, string badge, string expected) =>
        Assert.Equal(expected, new CharacterPageTab(CharacterPage.Expiration, "만료", isSelected, badge).AccessibleName);

    [AvaloniaFact]
    public void 호출_한도의_입력_칸은_무엇의_한도인지_읽는다()
    {
        var window = Show(new SettingsView());
        // 초점은 안쪽 글자 칸으로 간다.
        var boxes = window.GetVisualDescendants().OfType<TextBox>().Where(box => box.FindAncestorOfType<NumericUpDown>() is not null);
        Assert.Equal(["초당 호출 한도", "하루 호출 한도"], boxes.Select(Name));
        window.Close();
    }

    [AvaloniaFact]
    public void 강화_통계의_고르는_칸은_캐릭터로_읽는다()
    {
        var window = Show(new EnhancementView());
        Assert.Equal("캐릭터", Name(window.GetVisualDescendants().OfType<ComboBox>().Single()));
        window.Close();
    }

    [AvaloniaFact]
    public void 보스컷의_설명을_여는_자리를_이름으로_읽는다()
    {
        SchedulerEntry Boss(string? difficulty) => new("스우", null, difficulty, "bossWeekly", null, true, null, null, null, false);
        var cut = new BossCutModel(BossTable.Current, new CombatState(275, 95.8, 1350, 300, 45_000_000), "비숍", default, default);
        var window = Show(new SchedulerView { DataContext = new SchedulerModel(new CharacterScheduler([], [], [Boss("hard"), Boss("normal")], 0, 12), cut, new AppSettings()) });
        var tips = window.GetVisualDescendants().OfType<TipButton>().Where(tip => tip.IsEffectivelyVisible).ToList();
        Assert.Equal([cut.Basis, "스우 하드 보스컷 자세히", "스우 노멀 보스컷 자세히"], tips.Select(Name));
        Assert.All(tips, tip => Assert.Equal(ToolTip.GetTip(tip), AutomationProperties.GetHelpText(tip)));
        window.Close();
    }

    private static Window Show(Control view)
    {
        var window = new Window { Width = 1000, Height = 700, Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    internal static string? Name(Control control) => ControlAutomationPeer.CreatePeerForElement(control).GetName();
}
