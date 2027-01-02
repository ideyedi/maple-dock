using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using MapleDock.App.Characters;
using MapleDock.App.Compare;
using MapleDock.App.Dummy;
using MapleDock.App.Enhancement;
using MapleDock.App.Hexa;
using MapleDock.App.History;
using MapleDock.App.Settings;
using MapleDock.App.Shared;
using MapleDock.App.Skills;
using MapleDock.Core.Bosses;
using MapleDock.Core.Models;
using MapleDock.Core.Storage;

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

    /// <summary>탭 두 줄로 읽는다.</summary>
    [AvaloniaFact]
    public async Task 만료_배지는_장비_탭과_그_안의_만료에서_함께_읽는다()
    {
        var store = Open();
        await store.SaveLatestAsync(Stub.Fixture("basic"), CharacterResource.Basic, "a", DateTimeOffset.UtcNow);
        await store.SaveLatestAsync(Stub.Utf8($$"""{"pet_1_name":"가","pet_1_date_expire":"{{DateTimeOffset.UtcNow.AddDays(2):yyyy-MM-ddTHH:mm}}+00:00"}"""), CharacterResource.PetEquipment, "a", DateTimeOffset.UtcNow);
        var model = new CharacterModel("a", new TestApp(store, new MemoryKeyStore(), Server.Fixtures()).Access, store);
        var window = Show(new CharacterView { DataContext = model });
        await model.OpenAsync();
        Assert.Equal(["개요, 선택됨", "장비, 곧 만료 1건", "스킬", "세팅", "성장", "일정"], Row("Tabs"));
        Assert.Empty(Row("Choices"));
        await model.SelectTabCommand.ExecuteAsync(CharacterPage.Equipment);
        Assert.Equal(["장비, 선택됨", "심볼", "만료, 곧 만료 1건"], Row("Choices"));
        await model.SelectPageCommand.ExecuteAsync(CharacterPage.Expiration);
        Assert.Equal(["개요", "장비, 곧 만료 1건, 선택됨", "스킬", "세팅", "성장", "일정"], Row("Tabs"));
        Assert.Equal(["장비", "심볼", "만료, 곧 만료 1건, 선택됨"], Row("Choices"));
        window.Close();

        List<string?> Row(string name)
        {
            Dispatcher.UIThread.RunJobs();
            var row = window.GetVisualDescendants().OfType<ItemsControl>().Single(list => list.Name == name);
            Assert.Equal(AutomationControlType.Tab, ControlAutomationPeer.CreatePeerForElement(row).GetAutomationControlType());
            var buttons = row.GetVisualDescendants().OfType<Button>().Where(button => button.IsEffectivelyVisible).ToList();
            Assert.All(buttons, button => Assert.Equal(AutomationControlType.TabItem, ControlAutomationPeer.CreatePeerForElement(button).GetAutomationControlType()));
            return [.. buttons.Select(Name)];
        }
    }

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
    public void 목표를_고르는_칸은_어느_코어의_것인지_읽고_모자란_수는_바뀌면_알린다()
    {
        HexaCore Core(string name, int level) => new(name, level, 0, "스킬 코어", []);
        var model = new HexaModel(new HexaMatrix([Core("가", 9), Core("나", 30)]), null);
        var window = Show(new HexaView { DataContext = model });
        var box = window.GetVisualDescendants().OfType<GoalBox>().Single(box => box.IsEffectivelyVisible);
        Assert.Equal(("가 목표 레벨", "목표 없음"), (Name(box), Value(box)));
        Assert.Equal(["모든 코어 목표 Lv. 10", "모든 코어 목표 Lv. 20", "모든 코어 목표 Lv. 30", "모든 코어 목표 없음"], window.GetVisualDescendants().OfType<Button>().Where(button => button.DataContext is HexaGoalButton).Select(Name));
        model.OwnedFragments = "1";
        model.PickAllCommand.Execute(10);
        Dispatcher.UIThread.RunJobs();
        var shortage = window.GetVisualDescendants().OfType<TextBlock>().Single(text => text.Text == "조각 199개가 모자랍니다");
        Assert.Equal((true, AutomationLiveSetting.Polite), (shortage.IsEffectivelyVisible, AutomationProperties.GetLiveSetting(shortage)));
        Assert.Equal("Lv. 10", Value(box));

        // 더 올릴 코어가 없으면 통째로 없다.
        model.Update(new HexaMatrix([Core("가", 30), Core("나", 30)]), null);
        Dispatcher.UIThread.RunJobs();
        Assert.DoesNotContain(window.GetVisualDescendants().OfType<TextBlock>(), text => text.IsEffectivelyVisible && text.Text == HexaGoal.Title);
        Assert.DoesNotContain(window.GetVisualDescendants().OfType<GoalBox>(), box => box.IsEffectivelyVisible);
        window.Close();
    }

    /// <summary>고르는 칸의 값은 고른 것의 ToString 으로 읽는다. 두지 않으면 ocid 까지 읽는다.</summary>
    [AvaloniaFact]
    public void 캐릭터를_고르는_칸은_보이는_글만_읽는다()
    {
        object[] choices = [new CompareChoice("ocid-1", "시험하나"), new DummyCharacterChoice("ocid-1", "시험하나"), new CharacterFilterChoice("이름", "시험하나"), new DayChoice(GameDate.FirstRecorded, "시험하나")];
        var box = new ComboBox { ItemsSource = choices };
        var window = Show(box);
        foreach (var choice in choices)
        {
            box.SelectedItem = choice;
            Assert.Equal("시험하나", Value(box));
        }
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

    private static string? Value(ComboBox box) => ((IValueProvider)ControlAutomationPeer.CreatePeerForElement(box)).Value;
}
