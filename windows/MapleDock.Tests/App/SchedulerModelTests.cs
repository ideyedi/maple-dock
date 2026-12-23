using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using MapleDock.App.Hexa;
using MapleDock.Core.Bosses;
using MapleDock.Core.Models;

namespace MapleDock.Tests.App;

public class SchedulerModelTests
{
    [Fact]
    public void 되풀이되는_말머리는_떼고_온_이름은_따로_둔다()
    {
        var model = Model(["[일일 퀘스트] 첫째 마을 돕기", "몬스터파크", "[일일 퀘스트] 둘째 마을 돕기"]);
        Assert.Equal(["첫째 마을 돕기", "몬스터파크", "둘째 마을 돕기"], Names(model));
        Assert.Equal(
            ["[일일 퀘스트] 첫째 마을 돕기", "몬스터파크", "[일일 퀘스트] 둘째 마을 돕기"],
            model.Sections.Single().Entries.Select(entry => entry.FullName));
    }

    [Theory]
    // 말머리가 없다.
    [InlineData("몬스터파크|시험 던전", "몬스터파크|시험 던전")]
    // 한 번만 나온 말머리는 그 항목만의 정보다.
    [InlineData("[일일 퀘스트] 첫째|몬스터파크", "[일일 퀘스트] 첫째|몬스터파크")]
    // 말머리만 있는 항목은 빈칸으로 만들지 않는다.
    [InlineData("[일일 퀘스트]|[일일 퀘스트] 첫째|[일일 퀘스트] ", "[일일 퀘스트]|첫째|[일일 퀘스트] ")]
    // 섞여 있으면 말머리마다 되풀이되는지 따로 본다.
    [InlineData("[일일 퀘스트] 첫째|[길드] 둘째|[일일 퀘스트] 셋째|[길드] 넷째|[이벤트] 다섯째", "첫째|둘째|셋째|넷째|[이벤트] 다섯째")]
    // 떼면 같아지는 이름은 가릴 수 있게 그대로 둔다.
    [InlineData("[가] 마을|[나] 마을|[가] 첫째|[나] 둘째", "[가] 마을|[나] 마을|첫째|둘째")]
    [InlineData("[가] 마을|마을|[가] 첫째", "[가] 마을|마을|첫째")]
    // 띄어쓰기가 없거나 말머리가 둘이어도 맨 앞 하나만 뗀다.
    [InlineData("[가]첫째|[가] [나] 둘째", "첫째|[나] 둘째")]
    // 말머리 모양이 아닌 대괄호는 건드리지 않는다.
    [InlineData("[] 첫째|[] 둘째|[열린 첫째|[열린 둘째|던전 [상급]|탑 [상급]", "[] 첫째|[] 둘째|[열린 첫째|[열린 둘째|던전 [상급]|탑 [상급]")]
    // 같은 항목이 두 번 와도 오류가 나지 않는다.
    [InlineData("[가] 첫째|[가] 첫째||", "첫째|첫째||")]
    public void 말머리의_여러_모양(string names, string expected) => Assert.Equal(expected.Split('|'), Names(Model(names.Split('|'))));

    [Fact]
    public void 등록한_것만_보아도_이름이_바뀌지_않는다()
    {
        var model = new SchedulerModel(new CharacterScheduler(
            [Entry("[일일 퀘스트] 첫째", isRegistered: true), Entry("[일일 퀘스트] 둘째", isRegistered: false)], [], [], null, null));
        model.RegisteredOnly = true;
        Assert.Equal(["첫째"], Names(model));
    }

    [AvaloniaFact]
    public void 칸에는_줄인_이름이_툴팁에는_온_이름이_보인다()
    {
        var window = new Window
        {
            Width = 500,
            Height = 600,
            Content = new SchedulerView { DataContext = Model(["[일일 퀘스트] 첫째 마을 돕기", "[일일 퀘스트] 둘째 마을 돕기"]) },
        };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var name = window.GetVisualDescendants().OfType<TextBlock>().Single(text => text.Text == "첫째 마을 돕기");
        Assert.Equal("[일일 퀘스트] 첫째 마을 돕기", ToolTip.GetTip(name));
        window.Close();
    }

    [AvaloniaTheory]
    [InlineData(0, false)]
    [InlineData(12, true)]
    public void 주간_보스의_전체가_0이면_횟수와_진행_막대를_숨긴다(int limit, bool isShown)
    {
        var model = new SchedulerModel(new CharacterScheduler([], [], [Entry("시험 보스", isRegistered: true)], 0, limit));
        var window = new Window { Width = 500, Height = 600, Content = new SchedulerView { DataContext = model } };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var shown = window.GetVisualDescendants().OfType<Control>().Where(control => control.IsEffectivelyVisible).ToList();
        Assert.Equal(isShown, shown.OfType<ProgressBar>().Any());
        Assert.Equal(isShown, shown.OfType<TextBlock>().Any(text => text.Text == $"0 / {limit} 완료"));
        Assert.Equal(isShown, model.HasCrystalSummary);
        Assert.Contains(shown.OfType<TextBlock>(), text => text.Text == "시험 보스");
        window.Close();
    }

    [Fact]
    public async Task 잡아_본_보스를_적으면_나머지_보스의_시간이_칸에_보인다()
    {
        var saved = new List<(DopingKind Doping, BossReference? Reference)>();
        var model = new SchedulerModel(Bosses, Cut(new(265, 92, 1350, 200, 50_000_000), saved));
        Assert.Equal(["입장 295"], Lines(model, "유피테르"));
        Assert.Empty(Lines(model, "진 힐라"));
        Assert.Null(Row(model, "시험 보스").Cut);
        Assert.DoesNotContain(model.Sections.Single().BossFilters, tab => tab.Filter == BossFilter.Clearable);

        var form = model.Sections.Single().Cut!.Forms[0];
        Assert.False(form.SaveCommand.CanExecute(null));
        form.Choice = form.Choices.Single(choice => choice.Title == "하드 진 힐라");
        form.Minutes = 10;
        await form.SaveCommand.ExecuteAsync(null);

        Assert.Equal("진 힐라", saved.Single().Reference!.Name);
        Assert.Equal(["노도핑 10분"], Lines(model, "진 힐라"));
        Assert.Contains("기준으로 적은 보스", Row(model, "진 힐라").Cut!.Tip);
        Assert.StartsWith("노도핑 ", Lines(model, "스우").Single());

        model.SelectBossFilterCommand.Execute(BossFilter.Clearable);
        Assert.DoesNotContain(model.Sections.Single().Entries, row => row.FullName is "유피테르" or "시험 보스");
        Assert.Contains(model.Sections.Single().Entries, row => row.FullName == "진 힐라");

        await form.ClearCommand.ExecuteAsync(null);
        Assert.Null(saved[^1].Reference);
        Assert.Equal(BossFilter.All, model.BossFilter);
        Assert.Empty(Lines(model, "진 힐라"));
    }

    [Fact]
    public async Task 노도핑과_흙도핑을_따로_적고_함께_보인다()
    {
        var model = new SchedulerModel(Bosses, Cut(new(265, 92, 1350, 200, 50_000_000), []));
        foreach (var (form, minutes) in model.Sections.Single().Cut!.Forms.Zip([14m, 9m]))
        {
            form.Choice = form.Choices.Single(choice => choice.Title == "하드 진 힐라");
            form.Minutes = minutes;
            await form.SaveCommand.ExecuteAsync(null);
        }
        Assert.Equal(["노도핑 14분", "흙도핑 9분"], Lines(model, "진 힐라"));
    }

    [Fact]
    public async Task 저장하지_못하면_적은_것으로_치지_않는다()
    {
        var cut = new BossCutModel(BossTable.Current, Bosses.Boss, new(265, 92, 1350, 200, 1), default, [], (_, _) => Task.FromResult(false));
        cut.Forms[0].Choice = cut.Forms[0].Choices[0];
        cut.Forms[0].Minutes = 5;
        await cut.Forms[0].SaveCommand.ExecuteAsync(null);
        Assert.False(cut.HasReference);
        Assert.Equal(5, cut.Forms[0].Minutes);
    }

    [Fact]
    public void 포스가_모자라거나_방어율_무시가_모자라면_그렇게_적는다()
    {
        var model = new SchedulerModel(Bosses, Cut(new(265, 70, 700, 200, 50_000_000), []));
        Assert.Equal("하드 · 주간 · 포스 -200", Row(model, "진 힐라").Detail);
        Assert.Equal(["방무 부족"], Lines(model, "선택받은 세렌"));
        Assert.DoesNotContain(model.Sections.Single().Cut!.Forms[0].Choices, choice => choice.Boss.Name is "선택받은 세렌" or "유피테르");
    }

    [Fact]
    public void 적어_둔_보스는_목록에_없어도_칸에_보인다()
    {
        var state = new CombatState(265, 70, 700, 200, 1);
        var cut = new BossCutModel(BossTable.Current, [], state, default, [new(DopingKind.None, "루시드", "normal", 5, state, default)], (_, _) => Task.FromResult(true));
        Assert.Equal("노멀 루시드", cut.Forms[0].Choice?.Title);
        Assert.Null(cut.Forms[1].Choice);
    }

    [Fact]
    public void 데미지가_들어가지_않는_스탯으로는_저장하지_못한다()
    {
        var before = new CombatState(265, 95, 700, 200, 1);
        var cut = new BossCutModel(BossTable.Current, Bosses.Boss, before with { IgnoreDefence = 70 }, default,
            [new(DopingKind.None, "선택받은 세렌", "hard", 9, before, default)], (_, _) => Task.FromResult(true));
        Assert.Equal("하드 선택받은 세렌", cut.Forms[0].Choice?.Title);
        Assert.False(cut.Forms[0].SaveCommand.CanExecute(null));
        cut.Forms[0].Choice = cut.Forms[0].Choices.Single(choice => choice.Boss.Name == "진 힐라");
        Assert.True(cut.Forms[0].SaveCommand.CanExecute(null));
    }

    [Fact]
    public void 새로_받아도_필터와_적다_만_기록이_남는다()
    {
        var state = new CombatState(265, 92, 1350, 200, 50_000_000);
        BossReference[] saved = [new(DopingKind.None, "진 힐라", "hard", 10, state, default)];
        SchedulerModel? model = null;
        model = new SchedulerModel(Bosses, With(state)) { RegisteredOnly = true };
        model.SelectBossFilterCommand.Execute(BossFilter.Clearable);
        var forms = model.Sections.Single().Cut!.Forms;
        forms[1].Choice = forms[1].Choices.Single(choice => choice.Boss.Name == "스우");
        forms[1].Minutes = 3;

        model.Update(Bosses, With(state with { Power = 100_000_000 }));
        Assert.True(model.RegisteredOnly);
        Assert.Equal(BossFilter.Clearable, model.BossFilter);
        Assert.Equal(["노도핑 5분"], Lines(model, "진 힐라"));
        forms = model.Sections.Single().Cut!.Forms;
        Assert.Equal(("하드 진 힐라", 10m), (forms[0].Choice!.Title, forms[0].Minutes));
        Assert.Equal(("하드 스우", 3m), (forms[1].Choice!.Title, forms[1].Minutes));

        // 데미지가 들어가지 않는 스탯이 와도 고르던 보스는 남는다. 저장만 막는다.
        model.Update(Bosses, With(state with { IgnoreDefence = 60 }));
        forms = model.Sections.Single().Cut!.Forms;
        Assert.Equal(("하드 스우", 3m), (forms[1].Choice!.Title, forms[1].Minutes));
        Assert.False(forms[1].SaveCommand.CanExecute(null));

        BossCutModel With(CombatState now) => new(BossTable.Current, Bosses.Boss, now, default, saved, (_, _) => Task.FromResult(true), model?.PickedBosses);
    }

    [Theory]
    [InlineData(94, "낮습니다"), InlineData(95, null), InlineData(120, null), InlineData(132, "32% 높습니다")]
    public void 전투력이_적을_때와_크게_다르면_프리셋을_확인하게_한다(int power, string? expected)
    {
        var state = new CombatState(265, 92, 1350, 200, 100);
        var cut = new BossCutModel(BossTable.Current, Bosses.Boss, state with { Power = power }, default,
            [new(DopingKind.None, "진 힐라", "hard", 10, state, default)], (_, _) => Task.FromResult(true));
        Assert.Equal(expected is not null, cut.Forms[0].SavedText!.Contains("프리셋", StringComparison.Ordinal));
        Assert.Contains(expected ?? "스탯 기준", cut.Forms[0].SavedText, StringComparison.Ordinal);
    }

    [Fact]
    public void 스탯이_없으면_보스컷을_보이지_않는다()
    {
        var section = new SchedulerModel(Bosses).Sections.Single();
        Assert.Null(section.Cut);
        Assert.All(section.Entries, row => Assert.Null(row.Cut));
    }

    [AvaloniaTheory]
    [InlineData(460), InlineData(1000)]
    public void 보스컷이_폭을_벗어나지_않는다(int width)
    {
        var state = new CombatState(265, 92, 1350, 200, 50_000_000);
        BossReference[] references = [new(DopingKind.None, "진 힐라", "hard", 14, state, default), new(DopingKind.Cheap, "진 힐라", "hard", 9, state, default)];
        var cut = new BossCutModel(BossTable.Current, Bosses.Boss, state, default, references, (_, _) => Task.FromResult(true));
        var window = new Window { Width = width, Height = 700, Content = new SchedulerView { DataContext = new SchedulerModel(Bosses, cut) } };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var shown = window.GetVisualDescendants().OfType<Control>().Where(control => control.IsEffectivelyVisible && control is ComboBox or Button or TextBlock).ToList();
        Assert.Equal(2, shown.OfType<ComboBox>().Count());
        Assert.Contains(shown.OfType<TextBlock>(), text => text.Text == "흙도핑 9분");
        Assert.Empty(shown.Where(control => control.TranslatePoint(new(control.Bounds.Width, 0), window)!.Value.X > width).Select(control => $"{control.GetType().Name} {(control as TextBlock)?.Text}"));
        window.Close();
    }

    [AvaloniaFact]
    public void 보스컷_버튼을_누르면_보스로_내려간다()
    {
        var scheduler = Bosses with { Daily = [.. Enumerable.Range(0, 60).Select(index => Entry($"시험 {index}", isRegistered: true))] };
        var cut = new BossCutModel(BossTable.Current, scheduler.Boss, new(265, 92, 1350, 200, 1), default, [], (_, _) => Task.FromResult(true));
        var window = new Window { Width = 600, Height = 500, Content = new SchedulerView { DataContext = new SchedulerModel(scheduler, cut) } };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var title = window.GetVisualDescendants().OfType<TextBlock>().Single(text => text.Text == "보스" && text.Classes.Contains("section"));
        Assert.True(title.TranslatePoint(default, window)!.Value.Y > 500);
        window.GetVisualDescendants().OfType<Button>().Single(button => button.Name == "BossButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
        Assert.InRange(title.TranslatePoint(default, window)!.Value.Y, 0, 250);
        window.Close();
    }

    private static readonly CharacterScheduler Bosses = new([], [],
        [Boss("진 힐라"), Boss("스우"), Boss("선택받은 세렌"), Boss("유피테르"), Boss("시험 보스")], 0, 12);

    private static SchedulerEntry Boss(string name) => new(name, null, "hard", "bossWeekly", null, true, null, null, null, false);

    private static BossCutModel Cut(CombatState state, List<(DopingKind, BossReference?)> saved) =>
        new(BossTable.Current, Bosses.Boss, state, default, [], (doping, reference) =>
        {
            saved.Add((doping, reference));
            return Task.FromResult(true);
        });

    private static SchedulerEntryRow Row(SchedulerModel model, string name) => model.Sections.Single().Entries.Single(row => row.FullName == name);

    private static IEnumerable<string> Lines(SchedulerModel model, string name) => Row(model, name).Cut!.Lines.Select(line => line.Text);

    private static SchedulerModel Model(IEnumerable<string> daily) =>
        new(new CharacterScheduler([.. daily.Select(name => Entry(name, isRegistered: true))], [], [], null, null));

    private static SchedulerEntry Entry(string name, bool isRegistered) =>
        new(name, "quest", null, null, null, isRegistered, 0, 1, "1", false);

    private static IEnumerable<string> Names(SchedulerModel model) => model.Sections.Single().Entries.Select(entry => entry.Name);
}
