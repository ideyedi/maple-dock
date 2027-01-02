using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using MapleDock.App.Hexa;
using MapleDock.App.Potions;
using MapleDock.App.Settings;
using MapleDock.App.Shared;
using MapleDock.Core.Bosses;
using MapleDock.Core.Models;
using MapleDock.Core.OpenApi;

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
        var model = New(new CharacterScheduler(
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

    [AvaloniaFact]
    public void 끝냈는지_모르는_항목에는_동그라미를_두지_않는다()
    {
        var scheduler = Endpoint.Character(CharacterResource.Scheduler, "test").Decode(Stub.Utf8("""
            {"weekly_contents":[{"content_name":"점수만 오는 것","now_count":12500,"max_count":0},{"content_name":"남은 것","now_count":0,"max_count":1}]}
            """));
        var window = new Window { Width = 500, Height = 600, Content = new SchedulerView { DataContext = New(scheduler) } };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var circle = Assert.Single(window.GetVisualDescendants().OfType<Ellipse>(), circle => circle.IsEffectivelyVisible);
        Assert.Equal("남은 것", ((SchedulerEntryRow)circle.DataContext!).Name);
        window.Close();
    }

    [AvaloniaTheory]
    [InlineData(0, false)]
    [InlineData(12, true)]
    public void 주간_보스의_전체가_0이면_횟수와_진행_막대를_숨긴다(int limit, bool isShown)
    {
        var model = New(new CharacterScheduler([], [], [Entry("시험 보스", isRegistered: true)], 0, limit));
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

    private static readonly CombatState State = new(275, 95.8, 1350, 300, 45_000_000);
    private static readonly CombatState Dosed = State with { Damage = new(4500, 360, 80) };

    [Fact]
    public void 필요한_전투력과_견준_결과가_칸에_보인다()
    {
        var model = New(Bosses, Cut(State));
        Assert.Equal(["노도핑 갈림", "흙도핑 갈림"], Lines(model, "진 힐라"));
        Assert.All(Row(model, "진 힐라").Cut!.Rows, row => Assert.Matches("^[0-9.,]+[만억]~[0-9.,]+[만억]$", row.Range));
        Assert.Matches("^갈림: 전투력은 되지만 실패할 수도 있습니다\n내 전투력 4,500만\n필요한 전투력 [^ ]+ \\(흙도핑\\)\n노도핑 [^ ]+ · 풀도핑 [^ ]+$", Row(model, "진 힐라").Cut!.Tip);
        Assert.Equal(["입장 295"], Lines(model, "유피테르"));
        Assert.Null(Row(model, "시험 보스").Cut);

        model.SelectBossFilterCommand.Execute(BossFilter.WorthTrying);
        Assert.Equal(["진 힐라", "스우"], model.Sections.Single().Entries.Select(row => row.FullName));
    }

    [Fact]
    public void 남은_보스와_해볼_만에는_잡은_보스가_없다()
    {
        SchedulerEntry Entry(string name, string difficulty, string cycle, bool isComplete) => new(name, null, difficulty, cycle, null, true, null, null, null, isComplete);
        IReadOnlyList<SchedulerEntry> bosses =
        [
            Entry("스우", "normal", "bossWeekly", true), Entry("스우", "hard", "bossWeekly", false),
            Entry("진 힐라", "normal", "bossWeekly", false),
            Entry("검은 마법사", "hard", "bossMonthly", true), Entry("검은 마법사", "extreme", "bossMonthly", false),
            // 같은 보스라도 일간과 주간은 따로 잡는다.
            Entry("매그너스", "easy", "bossDaily", true), Entry("매그너스", "normal", "bossDaily", false), Entry("매그너스", "hard", "bossWeekly", false),
            Entry("자쿰", "easy", "bossDaily", false), Entry("시즌 보스 힐데", "normal", "bossWeekly", false),
        ];
        var model = New(new CharacterScheduler([], [], bosses, 1, 12), Cut(State with { Power = 900_000_000 }));
        Assert.Equal(["전체", "남은 보스", "해볼 만", "완료", "주간", "월간", "일간"], model.Sections.Single().BossFilters.Select(tab => tab.Title));

        model.SelectBossFilterCommand.Execute(BossFilter.Remaining);
        Assert.Equal(["진 힐라 노멀", "매그너스 하드", "자쿰 이지", "시즌 보스 힐데 노멀"], Shown());
        model.SelectBossFilterCommand.Execute(BossFilter.WorthTrying);
        Assert.Equal(["진 힐라 노멀"], Shown());
        model.SelectBossFilterCommand.Execute(BossFilter.Completed);
        Assert.Equal(["스우 노멀", "검은 마법사 하드", "매그너스 이지"], Shown());

        // 열둘을 다 잡으면 주간 보스는 더 도전할 수 없다. 시즌 보스는 세지 않는다.
        model.Update(new CharacterScheduler([], [], bosses, 12, 12), Cut(State with { Power = 900_000_000 }));
        model.SelectBossFilterCommand.Execute(BossFilter.Remaining);
        Assert.Equal(["자쿰 이지", "시즌 보스 힐데 노멀"], Shown());
        // 레벨이 낮은 캐릭터는 0 / 0 으로 온다.
        model.Update(new CharacterScheduler([], [], bosses, 0, 0), null);
        Assert.Equal(4, Shown().Count());

        IEnumerable<string> Shown() => model.Sections.Single().Entries.Select(row => $"{row.FullName} {row.Difficulty}");
    }

    [Fact]
    public void 노도핑과_흙도핑의_결과가_다르면_따로_적는다()
    {
        var boss = BossTable.Current.Find("진 힐라", "hard")!;
        var power = Enumerable.Range(1000, 6000).Select(power => power * 10_000L).First(power =>
            BossCut.Make(boss, State with { Power = power }, DopingKind.Cheap, 20)!.Verdict == BossVerdict.Varies);
        Assert.Equal(["노도핑 빠듯함", "흙도핑 갈림"], Lines(New(Bosses, Cut(State with { Power = power })), "진 힐라"));
    }

    [Fact]
    public void 식이_맞지_않는_보스는_아주_크게_남거나_모자랄_때만_결과를_말한다()
    {
        var cell = Row(New(Bosses, Cut(State)), "루시드").Cut!;
        Assert.Empty(cell.Rows);
        Assert.Equal("어림 못 함", cell.Lines.Single().Text);
        Assert.False(cell.IsWorthTrying);
        Assert.Contains("45초", cell.Tip);
        Assert.DoesNotContain("혼자 잡은 기록", cell.Tip);
        Assert.Equal(["부족"], Lines(New(Bosses, Cut(State with { Power = 5_000_000 })), "루시드"));
        Assert.Equal(["넉넉함"], Lines(New(Bosses, Cut(State with { Power = 900_000_000 })), "루시드"));

        // 흙도핑으로만 크게 남을 때도 말하지 않는다. 노도핑이 "갈림"이라고 하면 셈한 값을 믿는 것이 된다.
        var easy = BossTable.Current.Find("루시드", "easy")!;
        var state = State with { Power = Enumerable.Range(500, 5000).Select(power => power * 10_000L).First(power => At(power, DopingKind.Cheap) == BossVerdict.Ample) };
        Assert.Equal(BossVerdict.Varies, At(state.Power, DopingKind.None));
        var mixed = Cut(state).Cell(new("루시드", null, "easy", "bossWeekly", null, true, null, null, null, false))!;
        Assert.Equal("어림 못 함", mixed.Lines.Single().Text);
        Assert.False(mixed.IsWorthTrying);

        BossVerdict At(long power, DopingKind doping) => BossCut.Make(easy, State with { Power = power }, doping, 20)!.Verdict;
    }

    [Fact]
    public void 포스가_모자라거나_방어율_무시가_모자라면_그렇게_적고_컷을_셈하지_않는다()
    {
        var model = New(Bosses, Cut(new(265, 80, 400, 200, 50_000_000)));
        Assert.Equal(("하드", "주간 · 포스 -500"), (Row(model, "진 힐라").Difficulty, Row(model, "진 힐라").Detail));
        Assert.Equal(["방무 부족"], Lines(model, "선택받은 세렌"));
        Assert.Empty(Row(model, "선택받은 세렌").Cut!.Rows);
        Assert.Equal(["포스 부족"], Lines(New(Bosses, Cut(State with { Arcane = 200 })), "진 힐라"));
    }

    [Fact]
    public void 배율과_그_내역을_칸에_적는다()
    {
        // 레벨은 5 이상 높고, 방어율은 1 - 3 × 0.05, 아케인포스는 요구치(900)의 110% 다.
        var state = new CombatState(280, 95, 990, 190, 45_000_000);
        Assert.Equal(("1.12배", "레벨\u00a01.2 ×\u00a0방어율\u00a00.85 ×\u00a0포스\u00a01.1"), RateOf("진 힐라", "hard"));
        // 포스를 보지 않는 보스에는 포스를 적지 않는다.
        Assert.Equal(("1.02배", "레벨\u00a01.2 ×\u00a0방어율\u00a00.85"), RateOf("스우", "hard"));
        // 페이즈마다 다르면 필요 전투력을 셈하는 평균을 앞에, 범위를 내역에 적는다.
        Assert.Equal(("0.94배", "페이즈마다 0.87~1.17배"), RateOf("선택받은 세렌", "hard"));
        Assert.DoesNotContain("배율", CellOf("선택받은 세렌", "hard").Tip);
        // 셈하지 않는 보스에도 왜 모자란지 보이게 배율은 적고, 들어갈 수 없는 보스에는 적지 않는다.
        Assert.StartsWith("0.", Cut(state with { Arcane = 200 }).Cell(EntryOf("진 힐라", "hard"))!.Rates.Single().Text);
        Assert.Empty(CellOf("유피테르", "normal").Rates);

        (string, string?) RateOf(string name, string difficulty) => CellOf(name, difficulty).Rates.Single() is var rate ? (rate.Text, rate.Parts) : default;
        BossCutCell CellOf(string name, string difficulty) => Cut(state).Cell(EntryOf(name, difficulty))!;
        SchedulerEntry EntryOf(string name, string difficulty) => new(name, null, difficulty, "bossWeekly", null, true, null, null, null, false);
    }

    [Fact]
    public void 새로_받아도_필터가_남고_스탯이_없는_동안에는_전체로_보인다()
    {
        var model = New(Bosses, Cut(State));
        model.RegisteredOnly = true;
        model.SelectBossFilterCommand.Execute(BossFilter.WorthTrying);
        model.Update(Bosses, Cut(State with { Power = 900_000_000 }));
        Assert.True(model.RegisteredOnly);
        Assert.Equal(BossFilter.WorthTrying, model.BossFilter);
        Assert.Contains("선택받은 세렌", model.Sections.Single().Entries.Select(row => row.FullName));
        model.Update(Bosses, null);
        Assert.Equal(BossFilter.All, model.BossFilter);
        Assert.Equal(["전체"], model.Sections.Single().BossFilters.Where(tab => tab.IsSelected).Select(tab => tab.Title));
        model.Update(Bosses, Cut(State));
        Assert.Equal(BossFilter.WorthTrying, model.BossFilter);
    }

    [Theory]
    [InlineData(19_999_999, "비숍", true), InlineData(20_000_000, "비숍", false), InlineData(300_000_001, "비숍", true), InlineData(50_000_000, "제논", true)]
    public void 근거가_적은_전투력과_직업에는_그렇게_적는다(long power, string job, bool expected) =>
        Assert.Equal(expected, new BossCutModel(BossTable.Current, State with { Power = power }, job, default, default).Warning is not null);

    [Theory]
    [InlineData(35_064_700, "3,600만"), InlineData(35_000_000, "3,500만"), InlineData(99_600_000, "1억"), InlineData(142_160_000, "1.5억")]
    [InlineData(1_240_000_000, "13억"), InlineData(4_310_000, "440만"), InlineData(12_000, "2만")]
    public void 필요_전투력은_두_자리로_올려_보인다(long power, string expected) =>
        Assert.Equal(expected, BossCutModel.PowerLabel(power, 2, MidpointRounding.ToPositiveInfinity));

    [Theory]
    [InlineData(123_460_000, "1.234억"), InlineData(30_019_527, "3,001만"), InlineData(37_999_999, "3,799만"), InlineData(38_000_000, "3,800만")]
    public void 내_전투력은_네_자리로_내려_보인다(long power, string expected) =>
        Assert.Equal($"내 전투력 {expected}", Cut(State with { Power = power }).PowerText);

    [Theory]
    [InlineData(38_100_000, 47_200_000, "3,900만~4,800만"), InlineData(99_600_000, 124_000_000, "1억~1.3억")]
    // 어림하고 나면 같아질 수 있다.
    [InlineData(38_100_000, 38_900_000, "3,900만"), InlineData(10_100, 12_400, "2만")]
    public void 앞값과_뒷값이_같아지면_하나만_적는다(long low, long high, string expected) =>
        Assert.Equal(expected, BossCutModel.Range(new BossCut(low, high, BossVerdict.Varies)));

    /// <summary>보이는 숫자끼리 견주어 앞값을 넘겼는데 "빠듯함"이라고 적으면 틀린 것으로 보인다.</summary>
    [Fact]
    public void 보이는_내_전투력이_보이는_앞값_이상이면_어느_보스도_빠듯함이나_부족이_아니다()
    {
        var checkedRows = 0;
        foreach (var boss in BossTable.Current.Bosses)
        {
            var entry = new SchedulerEntry(boss.Name, null, boss.Difficulty, "bossWeekly", null, true, null, null, null, false);
            for (var ignore = 90; ignore <= 98; ignore++)
            {
                var state = new CombatState(295, ignore, 1500, 800, 1);
                foreach (var row in Cut(state).Cell(entry)!.Rows)
                {
                    var low = Number(row.Range.Split('~')[0]);
                    Assert.True(At(low).Verdict is BossVerdict.Ample or BossVerdict.Varies, $"{boss.Name} {boss.Difficulty} {row.Range}");
                    // 앞값에 1 이라도 모자라면 내 전투력도 앞값보다 작게 보여야 한다.
                    Assert.True(Number(Cut(state with { Power = low - 1 }).PowerText["내 전투력 ".Length..]) < low, row.Range);
                    checkedRows++;

                    BossCutRow At(long power) => Cut(state with { Power = power }).Cell(entry)!.Rows.Single(same => same.Doping == row.Doping);
                }
            }
        }
        Assert.True(checkedRows > 500);

        static long Number(string text) => (long)(decimal.Parse(text[..^1], System.Globalization.CultureInfo.InvariantCulture) * (text[^1] == '억' ? 100_000_000 : 10_000));
    }

    [Fact]
    public void 스탯이_없으면_보스컷을_보이지_않는다()
    {
        var section = New(Bosses).Sections.Single();
        Assert.Null(section.Cut);
        Assert.All(section.Entries, row => Assert.Null(row.Cut));
    }

    [AvaloniaTheory]
    [InlineData(460), InlineData(1000)]
    public void 보스컷이_폭을_벗어나지_않는다(int width)
    {
        var window = new Window { Width = width, Height = 700, Content = new SchedulerView { DataContext = New(Bosses, Cut(State)) } };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var shown = window.GetVisualDescendants().OfType<Control>().Where(control => control.IsEffectivelyVisible && control is Button or TextBlock).ToList();
        Assert.Contains(shown.OfType<TextBlock>(), text => text.Text == "흙도핑");
        Assert.Empty(shown.Where(control => control.TranslatePoint(new(control.Bounds.Width, 0), window)!.Value.X > width).Select(control => $"{control.GetType().Name} {(control as TextBlock)?.Text}"));
        window.Close();
    }

    [AvaloniaTheory]
    [InlineData(460), InlineData(1000)]
    public void 숫자_보는_법만_접혀_있고_펼치면_새로_받거나_다른_탭에_다녀와도_남는다(int width)
    {
        var old = new BossCutModel(BossTable.Current, Dosed, "비숍", default, GameDate.Parse($"{BossTable.Current.Date:yyyy-MM-dd}")!.Value.AddDays(64));
        var model = new SchedulerModel(Bosses, old, new AppSettings(), "사냥 세팅일 수 있습니다");
        var window = new Window { Width = width, Height = 900, Content = new SchedulerView { DataContext = model } };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        string[] folded = [BossCutText.Explanation, BossCutText.PickedDoping, BossCutText.Rate, BossCutText.Ample, BossCutText.Varies, BossCutText.Tight, BossCutText.Short, BossCutText.Unknown, BossCutText.Limit];
        Assert.Empty(Texts().Intersect(folded));
        Assert.Empty(new[] { old.PowerText, old.OldTableText, "사냥 세팅일 수 있습니다", old.Basis }.Except(Texts()));

        Toggle().IsChecked = true;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(folded, Texts().Where(folded.Contains));
        Assert.Empty(window.GetVisualDescendants().OfType<TextBlock>().Where(text => text.IsEffectivelyVisible && text.TranslatePoint(new(text.Bounds.Width, 0), window)!.Value.X > width).Select(text => text.Text));
        var before = Toggle();
        model.Update(Bosses, old);
        Dispatcher.UIThread.RunJobs();
        Assert.NotSame(before, Toggle());
        Assert.Equal(folded, Texts().Where(folded.Contains));
        // 다른 탭에 다녀오면 화면이 새로 놓인다.
        window.Content = null;
        Dispatcher.UIThread.RunJobs();
        window.Content = new SchedulerView { DataContext = model };
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(folded, Texts().Where(folded.Contains));
        window.Close();

        ToggleButton Toggle() => window.GetVisualDescendants().OfType<ToggleButton>().Single(button => button.Name == "HelpToggle");
        IEnumerable<string?> Texts() => window.GetVisualDescendants().OfType<TextBlock>().Where(text => text.IsEffectivelyVisible).Select(text => text.Text);
    }

    [AvaloniaTheory]
    [InlineData(460), InlineData(1000)]
    public void 보스_칸과_계산_근거를_누르거나_키보드로_열어_본다(int width)
    {
        var model = Unfolded();
        var window = new Window { Width = width, Height = 900, Content = new SchedulerView { DataContext = model } };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var tips = window.GetVisualDescendants().OfType<TipButton>().Where(tip => tip.IsEffectivelyVisible).ToList();
        // 표에 없는 보스는 설명이 없어 누를 자리도 없다.
        string[] texts = [BossCutText.Source, BossCutText.PotionSource, .. model.Sections.Single().Entries.Select(row => row.Cut?.Tip).OfType<string>()];
        Assert.Equal(texts, tips.Select(ToolTip.GetTip));
        foreach (var (tip, text) in tips.Zip(texts))
        {
            tip.BringIntoView();
            Dispatcher.UIThread.RunJobs();
            // 칸의 빈 곳을 눌러도 열린다.
            var point = tip.TranslatePoint(new(tip.Bounds.Width - 3, tip.Bounds.Height - 3), window)!.Value;
            window.MouseMove(point);
            window.MouseDown(point, MouseButton.Left);
            window.MouseUp(point, MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
            AssertShown(tip, text);
            Press(PhysicalKey.Escape);
            Assert.False(tip.Flyout!.IsOpen);

            tip.Focus(NavigationMethod.Tab);
            Press(PhysicalKey.Enter);
            AssertShown(tip, text);
            Press(PhysicalKey.Escape);
            Assert.False(tip.Flyout!.IsOpen);
            Assert.Same(tip, window.FocusManager?.GetFocusedElement());
        }
        window.Close();

        static void AssertShown(TipButton tip, string text)
        {
            Assert.True(tip.Flyout!.IsOpen);
            var shown = (TextBlock)((Flyout)tip.Flyout).Content!;
            Assert.Equal(text, shown.Text);
            // 가로로 굴리게 두면 긴 글이 한 줄로 남아 잘린다.
            var scroller = shown.FindAncestorOfType<ScrollViewer>()!;
            Assert.True(scroller.Extent.Width <= scroller.Viewport.Width);
        }

        void Press(PhysicalKey key)
        {
            window.KeyPressQwerty(key, RawInputModifiers.None);
            window.KeyReleaseQwerty(key, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
        }
    }

    [AvaloniaFact]
    public void 물약을_바꾸면_보스_칸의_설명도_바뀌고_새로_받으면_닫힌다()
    {
        var model = New(Bosses, Cut(Dosed));
        var window = new Window { Width = 1000, Height = 900, Content = new SchedulerView { DataContext = model } };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var tip = window.GetVisualDescendants().OfType<TipButton>().First(tip => tip.DataContext is SchedulerEntryRow { FullName: "진 힐라" });
        var before = ToolTip.GetTip(tip);
        model.Sections.Single().Picker!.PickNoneCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.NotEqual(before, ToolTip.GetTip(tip));
        Assert.Equal(Row(model, "진 힐라").Cut!.Tip, ToolTip.GetTip(tip));

        // 열어 둔 사이에 일정을 새로 받으면 칸이 새로 놓인다. 없어진 칸의 설명만 떠 있지 않는다.
        tip.Flyout!.ShowAt(tip);
        Dispatcher.UIThread.RunJobs();
        model.Update(Bosses, Cut(Dosed));
        Dispatcher.UIThread.RunJobs();
        Assert.False(tip.Flyout.IsOpen);
        window.Close();
    }

    [AvaloniaFact]
    public void 스탯이_없으면_보스_칸을_누르지_않는다()
    {
        var window = new Window { Width = 1000, Height = 900, Content = new SchedulerView { DataContext = New(Bosses) } };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        Assert.DoesNotContain(window.GetVisualDescendants().OfType<TipButton>(), tip => tip.IsEffectivelyVisible);
        window.Close();
    }

    [AvaloniaFact]
    public void 보스_칸에_아는_결정_값만_적는다()
    {
        var model = New(new CharacterScheduler([], [], [Boss("스우", "hard"), Boss("벨로나", "hard")], null, null));
        Assert.Equal(["결정 4890만", null], model.Sections.Single().Entries.Select(row => row.CrystalText));
        Assert.Equal("결정은 혼자 잡았을 때의 값입니다", model.Sections.Single().CrystalNote);
        var window = new Window { Width = 700, Height = 600, Content = new SchedulerView { DataContext = model } };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(["결정은 혼자 잡았을 때의 값입니다", "결정 4890만"],
            window.GetVisualDescendants().OfType<TextBlock>().Where(text => text.IsEffectivelyVisible && text.Text?.StartsWith("결정") == true).Select(text => text.Text));
        window.Close();

        static SchedulerEntry Boss(string name, string difficulty) => BossTable.Schedule.Boss.Single(entry => entry.Name == name && entry.Difficulty == difficulty);
    }

    /// <summary>접은 것, 펼친 것, 누른 설명을 그린다. MAPLEDOCK_SHOTS 에 폴더를 주었을 때만 돈다(<see cref="ScreenCaptures"/>).</summary>
    [AvaloniaTheory]
    [InlineData(400, 600), InlineData(1000, 600)]
    public async Task 보스컷_캡처(int width, int height)
    {
        if (Environment.GetEnvironmentVariable("MAPLEDOCK_SHOTS") is not { Length: > 0 } root) return;
        Directory.CreateDirectory(root);
        var window = new Window { Width = width, Height = height, Content = new SchedulerView { DataContext = New(Bosses, Cut(Dosed)) } };
        window.Show();
        await Save("1-folded");
        var tips = window.GetVisualDescendants().OfType<TipButton>().Where(tip => tip.IsEffectivelyVisible).ToList();
        foreach (var (name, tip) in new[] { ("2-basis", tips[0]), ("3-boss", tips[1]) })
        {
            tip.Focus(NavigationMethod.Tab);
            await Save($"{name}-focus");
            tip.Flyout!.ShowAt(tip);
            await Save(name);
            tip.Flyout.Hide();
        }
        window.GetVisualDescendants().OfType<ToggleButton>().Single(button => button.Name == "HelpToggle").IsChecked = true;
        window.GetVisualDescendants().OfType<ScrollViewer>().First().Offset = default;
        await Save("4-help");
        window.Close();

        async Task Save(string name)
        {
            await ScreenCaptures.Settle();
            ScreenCaptures.Save(window, root, $"bosscut-{width}-{name}");
        }
    }

    [Fact]
    public void 물약을_켜고_끄면_보스컷만_바뀌고_저장된다()
    {
        var settings = new AppSettings();
        var model = new SchedulerModel(Bosses, Cut(Dosed), settings);
        var section = model.Sections.Single();
        var before = Row(model, "진 힐라").Cut!.Rows;
        Assert.Equal(["세이람의 영약", "익스트림 레드·블루", "반짝이는 빨간별"], On());
        Assert.Null(settings.Potions);

        section.Picker!.Potions.Single(potion => potion.Name == "명예의 영약").IsOn = true;
        Assert.Equal(["seiram", "extreme", "red-star", "honor"], settings.Potions);
        Assert.Same(section, model.Sections.Single());
        var after = Row(model, "진 힐라").Cut!.Rows;
        Assert.Equal(before[0], after[0]);
        Assert.Contains($"필요한 전투력 {after[1].Range} (내 도핑)", Row(model, "진 힐라").Cut!.Tip);

        // 하나를 켜서 다른 것이 꺼지면 그 체크도 풀린다.
        section.Picker!.Potions.Single(potion => potion.Name == "반짝이는 파란별").IsOn = true;
        Assert.Equal(["세이람의 영약", "익스트림 레드·블루", "명예의 영약", "반짝이는 파란별"], On());

        model.Sections.Single().Picker!.PickNoneCommand.Execute(null);
        Assert.Empty(On());
        Assert.Equal(["노도핑"], Row(model, "진 힐라").Cut!.Rows.Select(row => row.Doping));
        // 다른 캐릭터를 열어도 고른 그대로다.
        Assert.DoesNotContain(new SchedulerModel(Bosses, Cut(Dosed), settings).Sections.Single().Picker!.Potions, potion => potion.IsOn);

        model.Sections.Single().Picker!.PickCheapCommand.Execute(null);
        Assert.Equal(before, Row(model, "진 힐라").Cut!.Rows);

        IEnumerable<string> On() => section.Picker!.Potions.Where(potion => potion.IsOn).Select(potion => potion.Name);
    }

    [Fact]
    public void 이제는_함께_쓸_수_없는_물약을_저장해_두었어도_체크와_셈이_같다()
    {
        var settings = new AppSettings { Potions = ["seiram", "boss-killer", "penetration", "great-hero", "없어진 물약"] };
        var model = new SchedulerModel(Bosses, Cut(Dosed), settings);
        Assert.Equal(["세이람의 영약", "고급 대영웅"], On());
        var same = new SchedulerModel(Bosses, Cut(Dosed), new AppSettings { Potions = ["seiram", "great-hero"] });
        Assert.Equal(Row(same, "진 힐라").Cut!.Rows, Row(model, "진 힐라").Cut!.Rows);

        // 저장한 것은 물약을 누를 때 고친다.
        Assert.Equal(5, settings.Potions.Count);
        model.Sections.Single().Picker!.Potions.Single(potion => potion.Name == "고급 대영웅").IsOn = false;
        Assert.Equal(["seiram"], settings.Potions);
        Assert.Equal(["세이람의 영약"], On());

        IEnumerable<string> On() => model.Sections.Single().Picker!.Potions.Where(potion => potion.IsOn).Select(potion => potion.Name);
    }

    [Theory]
    [InlineData("red-star,legend", "blue-star", "함께 먹을 수 없어 꺼졌습니다: 반짝이는 빨간별")]
    // 하나가 둘을 밀어내기도 한다.
    [InlineData("red-star,great-hero", "boss-killer", "함께 먹을 수 없어 꺼졌습니다: 반짝이는 빨간별, 고급 대영웅")]
    [InlineData("red-star,great-hero", "whetstone", "둘까지라 먼저 고른 것이 꺼졌습니다: 반짝이는 빨간별")]
    // 스스로 끈 것과 자리가 남은 것은 알리지 않는다.
    [InlineData("red-star,great-hero", "red-star", null)]
    [InlineData("red-star", "great-hero", null)]
    public void 저절로_꺼진_물약과_까닭을_알린다(string picked, string id, string? expected)
    {
        var model = new SchedulerModel(Bosses, Cut(Dosed), new AppSettings { Potions = [.. picked.Split(',')] });
        var section = model.Sections.Single();
        Press(id);
        Assert.Equal(expected, section.Picker!.Notice);
        // 다음에 누르면 지난 알림은 지운다.
        Press("honor");
        Assert.Null(section.Picker!.Notice);
        Press(id);
        Press("gold-star");
        Press("red-star");
        Assert.NotNull(section.Picker!.Notice);
        model.Sections.Single().Picker!.PickNoneCommand.Execute(null);
        Assert.Null(section.Picker!.Notice);

        void Press(string id)
        {
            var check = section.Picker!.Potions.Single(potion => potion.Name == Potion.All.Single(potion => potion.Id == id).Name);
            check.IsOn = !check.IsOn;
        }
    }

    [Fact]
    public void 꺼진_알림은_누른_직후에_남고_일정을_다시_놓으면_지운다()
    {
        var model = new SchedulerModel(Bosses, Cut(Dosed), new AppSettings());
        var picker = model.Sections.Single().Picker!;
        picker.Potions.Single(potion => potion.Name == "반짝이는 파란별").IsOn = true;
        Assert.NotNull(picker.Notice);
        model.Update(Bosses, Cut(Dosed));
        Assert.Same(picker, model.Sections.Single().Picker);
        Assert.Null(picker.Notice);
    }

    [Fact]
    public void 바뀐_것을_받은_쪽이_글을_다시_넣어도_꺼진_알림은_남는다()
    {
        PotionPickerModel? picker = null;
        picker = new PotionPickerModel(new AppSettings(), "", "", () => picker!.Show(_ => null, "글", null));
        picker.Potions.Single(potion => potion.Name == "반짝이는 파란별").IsOn = true;
        Assert.Equal(("글", "함께 먹을 수 없어 꺼졌습니다: 반짝이는 빨간별"), (picker.Note, picker.Notice));
    }

    [Fact]
    public void 켠_물약은_고른_차례만_저장하고_거른_것은_저장하지_않는다()
    {
        var file = System.IO.Path.GetTempFileName();
        try
        {
            var settings = AppSettings.Load(file);
            Assert.Equal(Potion.Cheap, settings.PickedPotions.Select(potion => potion.Id));
            settings.Potions = ["honor", "없어진 물약"];
            settings.Save();
            Assert.Equal(["명예의 영약"], AppSettings.Load(file).PickedPotions.Select(potion => potion.Name));
            Assert.DoesNotContain(nameof(AppSettings.PickedPotions), System.IO.File.ReadAllText(file));
        }
        finally
        {
            System.IO.File.Delete(file);
        }
    }

    [Fact]
    public void 칸의_증가율은_켠_것과_상관없고_스탯이_바뀌면_따라_바뀐다()
    {
        var model = new SchedulerModel(Bosses, Cut(Dosed), new AppSettings());
        var before = Gains();
        Assert.Equal(Potion.All.Select(potion => Cut(Dosed).GainOf(potion)!).Select(gain => gain.IsCounted ? gain.Text : null), before);
        var blue = model.Sections.Single().Picker!.Potions.Single(potion => potion.Name == "반짝이는 파란별");
        Assert.Equal((null, "방무 20% · 보스마다 다름", "방무 20% · 보스마다 다름"), (blue.GainText, blue.Detail, blue.HelpText));
        var honor = model.Sections.Single().Picker!.Potions.Single(potion => potion.Name == "명예의 영약");
        Assert.Equal(("공마 60", $"{honor.GainText} 공마 60"), (honor.Detail, honor.HelpText));

        model.Sections.Single().Picker!.PickNoneCommand.Execute(null);
        Assert.Equal(before, Gains());
        List<string?> changed = [];
        honor.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        model.Update(Bosses, Cut(Dosed with { Damage = Dosed.Damage! with { Attack = Dosed.Damage.Attack * 2 } }));
        Assert.NotEqual(before, Gains());
        Assert.Equal(["GainText", "Detail", "HelpText"], changed);

        IReadOnlyList<string?> Gains() => [.. model.Sections.Single().Picker!.Potions.Select(potion => potion.GainText)];
    }

    [Fact]
    public void 해볼_만은_고른_물약으로_가린다()
    {
        var boss = BossTable.Current.Find("진 힐라", "hard")!;
        // 노도핑으로는 모자라고 흙도핑이면 되는 전투력.
        var state = Dosed with { Power = Enumerable.Range(1000, 9000).Select(power => power * 10_000L).First(power => BossCut.Make(boss, Dosed with { Power = power }, DopingKind.Cheap, 20)!.Verdict == BossVerdict.Varies) };
        var model = new SchedulerModel(Bosses, Cut(state), new AppSettings());
        model.SelectBossFilterCommand.Execute(BossFilter.WorthTrying);
        Assert.Contains("진 힐라", Shown());
        model.Sections.Single().Picker!.PickNoneCommand.Execute(null);
        Assert.DoesNotContain("진 힐라", Shown());

        IEnumerable<string> Shown() => model.Sections.Single().Entries.Select(row => row.FullName);
    }

    [AvaloniaTheory]
    [InlineData(400), InlineData(1000)]
    public void 물약_칸은_접혀_있고_펼치면_눌러도_새로_받아도_펼친_채로_남는다(int width)
    {
        var scheduler = Bosses with { Boss = [.. Enumerable.Range(0, 40).Select(index => Boss($"시험 보스 {index}"))] };
        var model = new SchedulerModel(scheduler, Cut(Dosed), new AppSettings());
        var window = Open();
        // 접혀 있으면 칸을 만들지 않아 그림도 받지 않는다. 합계는 보인다.
        Assert.Empty(window.GetVisualDescendants().OfType<RemoteImage>());
        Assert.True(Total().IsEffectivelyVisible);
        Assert.InRange(Total().TranslatePoint(new(Total().Bounds.Width, 0), window)!.Value.X, 0, width);
        Press();
        Assert.Equal(Potion.All.Count, Potions().Count);

        var before = Total().Text;
        Potions().Single(check => check.DataContext is PotionCheck { Name: "명예의 영약" }).IsChecked = true;
        Dispatcher.UIThread.RunJobs();
        Assert.NotEqual(before, Total().Text);
        Assert.Equal(Potion.All.Count, Potions().Count);
        var old = Toggle();
        model.Update(scheduler, Cut(Dosed));
        Dispatcher.UIThread.RunJobs();
        Assert.NotSame(old, Toggle());
        Assert.Equal(Potion.All.Count, Potions().Count);
        window.Close();
        window = Open();
        Assert.Equal(Potion.All.Count, Potions().Count);

        // 접어도 단추의 자리와 초점이 그대로다.
        var scroller = window.GetVisualDescendants().OfType<ScrollViewer>().First();
        scroller.Offset = new Vector(0, 100);
        Dispatcher.UIThread.RunJobs();
        var top = Top();
        Press();
        Assert.Empty(Potions());
        Assert.Equal(new Vector(0, 100), scroller.Offset);
        // 누른 단추는 살짝 줄었다가 돌아온다.
        Assert.Equal(top, Top(), tolerance: 0.5);
        Assert.Same(Toggle(), window.FocusManager?.GetFocusedElement());
        Space();
        Assert.Equal(Potion.All.Count, Potions().Count);
        Space();
        Assert.Empty(Potions());
        Assert.Equal(new Vector(0, 100), scroller.Offset);
        model.Update(scheduler, Cut(Dosed));
        Dispatcher.UIThread.RunJobs();
        Assert.Empty(Potions());
        window.Close();

        Window Open()
        {
            var opened = new Window { Width = width, Height = 700, Content = new SchedulerView { DataContext = model } };
            opened.Show();
            Dispatcher.UIThread.RunJobs();
            return opened;
        }

        ToggleButton Toggle() => window.GetVisualDescendants().OfType<ToggleButton>().Single(button => button.Name == "PotionToggle");
        double Top() => Toggle().TranslatePoint(default, window)!.Value.Y;
        TextBlock Total() => window.GetVisualDescendants().OfType<TextBlock>().Single(text => text.Text?.StartsWith("내 도핑:", StringComparison.Ordinal) == true);
        List<CheckBox> Potions() => [.. window.GetVisualDescendants().OfType<CheckBox>().Where(check => check.IsEffectivelyVisible && check.DataContext is PotionCheck)];

        void Press()
        {
            var point = Toggle().TranslatePoint(new(5, 5), window)!.Value;
            window.MouseDown(point, MouseButton.Left);
            window.MouseUp(point, MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
        }

        void Space()
        {
            window.KeyPressQwerty(PhysicalKey.Space, RawInputModifiers.None);
            window.KeyReleaseQwerty(PhysicalKey.Space, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
        }
    }

    [AvaloniaTheory]
    [InlineData(460), InlineData(1000)]
    public void 물약의_체크_상자를_누르면_칸의_글이_바뀌고_폭을_벗어나지_않는다(int width)
    {
        var window = new Window { Width = width, Height = 900, Content = new SchedulerView { DataContext = Unfolded() } };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var checks = window.GetVisualDescendants().OfType<CheckBox>().Where(check => check.DataContext is PotionCheck).ToList();
        Assert.Equal(Potion.All.Count, checks.Count);
        Assert.Contains("내 도핑", Texts());
        var red = checks.Single(check => check.DataContext is PotionCheck { Name: "반짝이는 빨간별" });
        var blue = checks.Single(check => check.DataContext is PotionCheck { Name: "반짝이는 파란별" });
        Assert.True(red.IsChecked);
        blue.IsChecked = true;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal((false, true), (red.IsChecked, blue.IsChecked));
        Assert.Contains("함께 먹을 수 없어 꺼졌습니다: 반짝이는 빨간별", Texts());
        // 끈 것을 다시 눌러도 이어진다.
        red.IsChecked = true;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal((true, false), (red.IsChecked, blue.IsChecked));
        Assert.Empty(window.GetVisualDescendants().OfType<Control>().Where(control => control.IsEffectivelyVisible && control is Button or TextBlock)
            .Where(control => control.TranslatePoint(new(control.Bounds.Width, 0), window)!.Value.X > width).Select(control => $"{control.GetType().Name} {(control as TextBlock)?.Text}"));
        window.Close();

        IEnumerable<string?> Texts() => window.GetVisualDescendants().OfType<TextBlock>().Where(text => text.IsEffectivelyVisible).Select(text => text.Text);
    }

    [AvaloniaFact]
    public void 장비가_없어_공격력_퍼센트를_가정했으면_읽는_법을_알린다()
    {
        var model = Unfolded();
        var window = new Window { Width = 1000, Height = 900, Content = new SchedulerView { DataContext = model } };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        Assert.Contains("장비 탭을 열면 장비에서 읽어 다시 계산합니다.", Texts());
        model.Update(Bosses, Cut(Dosed with { Damage = Dosed.Damage! with { AttackPercent = new(30, false) } }));
        Dispatcher.UIThread.RunJobs();
        Assert.Contains("장비에서 읽은 공격력% 30%", Texts());
        Assert.DoesNotContain("장비 탭을 열면 장비에서 읽어 다시 계산합니다.", Texts());
        window.Close();

        IEnumerable<string?> Texts() => window.GetVisualDescendants().OfType<TextBlock>().Where(text => text.IsEffectivelyVisible).Select(text => text.Text);
    }

    [AvaloniaTheory]
    [InlineData(400, 2), InlineData(1000, 5)]
    public void 물약의_칸은_폭을_고르게_나눠_쓴다(int width, int columns)
    {
        var window = new Window { Width = width, Height = 900, Content = new SchedulerView { DataContext = Unfolded() } };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var cells = window.GetVisualDescendants().OfType<CheckBox>().Where(check => check.DataContext is PotionCheck).ToList();
        Assert.Equal(columns, cells.Select(cell => cell.TranslatePoint(default, window)!.Value.X).Distinct().Count());
        Assert.Single(cells.Select(cell => cell.Bounds.Width).Distinct());
        window.Close();
    }

    /// <summary>시험에서는 그림을 받지 못한다(<see cref="NoNetwork"/>).</summary>
    [AvaloniaFact]
    public void 물약의_그림을_받지_못하면_첫_글자가_보이고_파일로_둔_것은_그림이_보인다()
    {
        var window = new Window { Width = 1000, Height = 900, Content = new SchedulerView { DataContext = Unfolded() } };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var cells = window.GetVisualDescendants().OfType<CheckBox>().Where(check => check.DataContext is PotionCheck).ToList();
        Assert.Equal(["익", "유", "마", "M", "V", "빨", "파", "황", "전", "보", "관", "대", "무"], cells.Where(cell => !HasPicture(cell)).Select(Initial));
        Assert.Equal(["세이람의 영약", "명예의 영약", "달콤한 붕어빵(붕뿌)", "콜렉터의 영약"], cells.Where(HasPicture).Select(cell => ((PotionCheck)cell.DataContext!).Name));
        Assert.All(cells.Where(HasPicture), cell => Assert.Null(Initial(cell)));
        window.Close();

        static bool HasPicture(CheckBox cell) => cell.GetVisualDescendants().OfType<Image>().Any(image => image.IsEffectivelyVisible && image.Source is not null);
        static string? Initial(CheckBox cell) => cell.GetVisualDescendants().OfType<TextBlock>().SingleOrDefault(text => text.IsEffectivelyVisible && text.Text?.Length == 1)?.Text;
    }

    [AvaloniaFact]
    public void 필터를_바꾸면_칸을_다시_만들지_않고_보이기만_바꾼다()
    {
        var scheduler = Bosses with
        {
            Boss = [Boss("진 힐라") with { IsComplete = true }, Boss("스우"), Boss("루시드") with { Cycle = "bossMonthly" }, Boss("윌") with { IsRegistered = false }],
        };
        var model = New(scheduler);
        model.SelectBossFilterCommand.Execute(BossFilter.Completed);
        var window = new Window { Width = 1000, Height = 700, Content = new SchedulerView { DataContext = model } };
        window.Show();
        // 거른 채로 열면 보이는 칸만 만들고 그 그림만 받는다.
        Assert.Equal(["진 힐라"], Portraits().Select(portrait => portrait.Boss));

        model.SelectBossFilterCommand.Execute(BossFilter.All);
        var all = Portraits();
        Assert.Equal(["진 힐라", "스우", "루시드", "윌"], all.Select(portrait => portrait.Boss));
        var gap = Places(all);
        foreach (var (filter, names) in new (BossFilter, string[])[]
        {
            (BossFilter.Remaining, ["스우", "루시드", "윌"]), (BossFilter.Completed, ["진 힐라"]), (BossFilter.Weekly, ["진 힐라", "스우", "윌"]),
            (BossFilter.Monthly, ["루시드"]), (BossFilter.Daily, []), (BossFilter.All, ["진 힐라", "스우", "루시드", "윌"]),
        })
        {
            model.SelectBossFilterCommand.Execute(filter);
            var shown = Portraits();
            Assert.Equal(names, shown.Select(portrait => portrait.Boss));
            Assert.Equal(names, model.Sections.Single().Entries.Select(row => row.FullName));
            Assert.All(shown, portrait => Assert.Contains(portrait, all));
            // 숨은 칸의 자리와 간격이 남지 않는다.
            Assert.Equal(gap.Take(names.Length), Places(shown));
        }
        model.RegisteredOnly = true;
        Assert.Equal(["진 힐라", "스우", "루시드"], Portraits().Select(portrait => portrait.Boss));
        window.Close();

        List<BossPortrait> Portraits()
        {
            Dispatcher.UIThread.RunJobs();
            return [.. window.GetVisualDescendants().OfType<BossPortrait>().Where(portrait => portrait.IsEffectivelyVisible)];
        }

        List<Point> Places(List<BossPortrait> portraits) => [.. portraits.Select(portrait => portrait.TranslatePoint(default, window)!.Value)];
    }

    [Fact]
    public void 서버가_센_수가_없으면_보이는_보스를_센다()
    {
        var model = New(Bosses with { Boss = [Boss("진 힐라") with { IsComplete = true }, Boss("스우")], WeeklyBossClearCount = null, WeeklyBossClearLimitCount = null });
        Assert.Equal("1 / 2 완료", model.Sections.Single().Summary);
        model.SelectBossFilterCommand.Execute(BossFilter.Completed);
        Assert.Equal(("1 / 1 완료", false), (model.Sections.Single().Summary, model.Sections.Single().IsEmpty));
        model.SelectBossFilterCommand.Execute(BossFilter.Daily);
        Assert.Equal(("0 / 0 완료", true), (model.Sections.Single().Summary, model.Sections.Single().IsEmpty));
        Assert.False(model.IsEmpty);
    }

    [Fact]
    public void 등록한_것이_없는_묶음은_빼고_돌아오면_다시_보인다()
    {
        var model = New(new CharacterScheduler([Entry("첫째", isRegistered: false)], [Entry("둘째", isRegistered: true)], [], null, null));
        Assert.Equal(["일일 콘텐츠", "주간 콘텐츠"], model.Sections.Select(section => section.Title));
        model.RegisteredOnly = true;
        Assert.Equal(["주간 콘텐츠"], model.Sections.Select(section => section.Title));
        model.RegisteredOnly = false;
        Assert.Equal(["일일 콘텐츠", "주간 콘텐츠"], model.Sections.Select(section => section.Title));
    }

    /// <summary>오래 접속하지 않으면 일정이 비거나 보스만 빠져 온다. 표의 보스를 보이되 끝냈는지도 주간인지도 아는 척하지 않는다.</summary>
    [AvaloniaFact]
    public void 보스가_빠져_오면_까닭과_함께_표의_보스로_보스컷만_보인다()
    {
        var empty = new CharacterScheduler([], [], [], 0, 0);
        var model = New(empty, Cut(Dosed));
        model.SelectBossFilterCommand.Execute(BossFilter.Completed);
        model.RegisteredOnly = true;
        var window = new Window { Width = 400, Height = 900, Content = new SchedulerView { DataContext = model } };
        window.Show();
        Check(1);
        Assert.False(model.HasBossCut);
        Assert.DoesNotContain("인게임 등록 항목만 보기", Words());

        // 콘텐츠는 그대로 두고 보스만 바꾼다. 등록하지 않은 월간만 온 것도 줄어든 응답이다.
        var reduced = empty with { Weekly = [Entry("시험 주간", isRegistered: true)], Boss = [Boss("검은 마법사") with { Cycle = "bossMonthly", IsRegistered = false }] };
        model.Update(reduced, Cut(Dosed));
        Check(2);
        Assert.Equal(["시험 주간"], model.Sections[0].Entries.Select(row => row.Name));
        Assert.True(model.HasBossCut);
        Assert.Contains("인게임 등록 항목만 보기", Words());

        // 셈하지 못하거나 보스가 오면 온 것을 보인다. 레벨이 낮으면 일간 보스만 오고 상한은 0 이다.
        model.Update(reduced, null);
        Assert.Equal("보스", model.Sections[^1].Title);
        model.Update(empty with { Boss = [Boss("자쿰") with { Cycle = "bossDaily", IsRegistered = false }] }, Cut(Dosed));
        Assert.Equal((1, null), (model.Sections.Single().Cells.Count, model.Sections.Single().FilledText));
        Assert.Equal(BossFilter.Completed, model.BossFilter);
        window.Close();

        void Check(int sections)
        {
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(sections, model.Sections.Count);
            var bosses = model.Sections[^1];
            Assert.Equal(("보스컷", BossTable.Current.Bosses.Count, false), (bosses.Title, bosses.Entries.Count(), bosses.HasProgress));
            Assert.Equal(["전체", "해볼 만"], bosses.BossFilters.Select(filter => filter.Title));
            Assert.All(bosses.Entries, row => Assert.False(row.IsComplete || row.IsUndone));
            Assert.Contains(BossCutText.Filled, Words());
        }

        List<string?> Words() => [.. window.GetVisualDescendants().OfType<Control>().Where(control => control.IsEffectivelyVisible)
            .Select(control => control is TextBlock text ? text.Text : (control as CheckBox)?.Content as string)];
    }

    [AvaloniaFact]
    public void 보스컷_버튼을_누르면_보스로_내려간다()
    {
        var scheduler = Bosses with { Daily = [.. Enumerable.Range(0, 60).Select(index => Entry($"시험 {index}", isRegistered: true))] };
        var window = new Window { Width = 600, Height = 500, Content = new SchedulerView { DataContext = New(scheduler, Cut(State)) } };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var title = window.GetVisualDescendants().OfType<TextBlock>().Single(text => text.Text == "보스" && text.Classes.Contains("section"));
        Assert.True(title.TranslatePoint(default, window)!.Value.Y > 500);
        window.GetVisualDescendants().OfType<Button>().Single(button => button.Name == "BossButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
        // 이 폭에서는 거르기가 세 줄로 접히고 제목은 그 가운데에 놓인다.
        Assert.InRange(title.TranslatePoint(default, window)!.Value.Y, 0, 100);
        Assert.Same(title, window.FocusManager?.GetFocusedElement());
        window.Close();
    }

    [AvaloniaFact]
    public void 주간_보스에서_열면_한_번만_보스로_내려가고_새로_받아도_초점과_자리가_남는다()
    {
        var scheduler = Bosses with { Daily = [.. Enumerable.Range(0, 60).Select(index => Entry($"시험 {index}", isRegistered: true))] };
        // 스탯이 오기 전에는 보스컷이 없어 보스가 짧고, 제목이 위까지 오지 못한다.
        var model = New(scheduler, null);
        model.IsToBosses = true;
        var window = Open();
        Assert.Same(Title(), window.FocusManager?.GetFocusedElement());
        Assert.True(Top() > 100);
        model.Update(scheduler, Cut(State));
        Dispatcher.UIThread.RunJobs();
        Assert.InRange(Top(), 0, 100);
        Assert.Same(Title(), window.FocusManager?.GetFocusedElement());

        // 더 내려가 보는 사이에 새로 받아도 제목으로 끌려가지 않는다.
        var scroller = window.GetVisualDescendants().OfType<ScrollViewer>().First();
        scroller.Offset += new Vector(0, 200);
        Dispatcher.UIThread.RunJobs();
        var (old, seen) = (Title(), scroller.Offset);
        model.Update(scheduler, Cut(State));
        Dispatcher.UIThread.RunJobs();
        Assert.NotSame(old, Title());
        Assert.Same(Title(), window.FocusManager?.GetFocusedElement());
        Assert.Equal(seen, scroller.Offset);
        window.Close();

        // 다른 탭에 다녀오면 맨 위부터 보인다.
        window = Open();
        Assert.True(Top() > 500);
        Assert.Null(window.FocusManager?.GetFocusedElement());
        // 보스로 내린 적이 없으면 제목에 초점이 있어도 끌어 내리지 않는다.
        Title().Focus();
        window.GetVisualDescendants().OfType<ScrollViewer>().First().Offset = default;
        Dispatcher.UIThread.RunJobs();
        model.Update(scheduler, Cut(State));
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(default, window.GetVisualDescendants().OfType<ScrollViewer>().First().Offset);
        window.Close();

        Window Open()
        {
            var opened = new Window { Width = 600, Height = 900, Content = new SchedulerView { DataContext = model } };
            opened.Show();
            Dispatcher.UIThread.RunJobs();
            return opened;
        }

        TextBlock Title() => window.GetVisualDescendants().OfType<TextBlock>().Single(text => text.Text == "보스" && text.Classes.Contains("section"));
        double Top() => Title().TranslatePoint(default, window)!.Value.Y;
    }

    [Fact]
    public void 목표_보스를_가리는_거르기만_이번에_풀고_누르면_저장한_값으로_돌아간다()
    {
        var settings = new AppSettings { BossFilter = BossFilter.Weekly, RegisteredOnly = true };
        var model = new SchedulerModel(Bosses with { Boss = [Boss("루시드"), Boss("스우") with { IsRegistered = false }, Boss("진 힐라") with { IsComplete = true }] }, Cut(State), settings);
        // 이미 보이면 건드리지 않는다.
        model.Seek(Target("루시드"));
        Assert.Equal((BossFilter.Weekly, true, "루시드"), (model.BossFilter, model.RegisteredOnly, Sought()));
        model.Seek(Target("스우"));
        Assert.Equal((BossFilter.Weekly, false, "스우"), (model.BossFilter, model.RegisteredOnly, Sought()));
        // 거르기를 누르면 등록한 것만 보기도 저장한 값으로 돌아간다.
        var changed = new List<string?>();
        model.PropertyChanged += (_, change) => changed.Add(change.PropertyName);
        model.SelectBossFilterCommand.Execute(BossFilter.Completed);
        Assert.Equal((BossFilter.Completed, true, null), (model.BossFilter, model.RegisteredOnly, Sought()));
        Assert.Contains(nameof(SchedulerModel.RegisteredOnly), changed);

        model.Seek(Target("루시드"));
        Assert.Equal((BossFilter.All, true, "루시드"), (model.BossFilter, model.RegisteredOnly, Sought()));
        // 새로 받아도 푼 채로 남고, 저장한 값은 그대로다.
        model.Update(Bosses, Cut(Dosed));
        Assert.Equal((BossFilter.All, "루시드", BossFilter.Completed), (model.BossFilter, Sought(), settings.BossFilter));
        model.Seek(Target("스우"));
        model.RegisteredOnly = false;
        Assert.Equal((BossFilter.Completed, false, null), (model.BossFilter, settings.RegisteredOnly, Sought()));

        string? Sought() => model.Sections.Single().Cells.SingleOrDefault(cell => cell.IsSought) is { IsShown: true } cell ? cell.Entry.Name : null;
    }

    [AvaloniaFact]
    public void 목표_보스의_칸으로_바로_내려가고_새로_받아도_초점이_남는다()
    {
        var table = BossTable.Fill(Bosses) with { Daily = [.. Enumerable.Range(0, 60).Select(index => Entry($"시험 {index}", isRegistered: true))] };
        var model = new SchedulerModel(table, Cut(State), new AppSettings { BossFilter = BossFilter.Completed });
        model.Seek(Target("선택받은 세렌"));
        var window = new Window { Width = 600, Height = 700, Content = new SchedulerView { DataContext = model } };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        Check();
        var old = window.FocusManager?.GetFocusedElement();
        model.Update(table with { Daily = [] }, Cut(Dosed));
        Dispatcher.UIThread.RunJobs();
        Assert.NotSame(old, window.FocusManager?.GetFocusedElement());
        Check();
        // 일정에 그 보스가 없으면 보스의 머리로 간다.
        window.Close();
        model.Update(Bosses with { Boss = [Boss("스우")] }, Cut(State));
        model.Seek(Target("루시드"));
        window = new Window { Width = 600, Height = 700, Content = new SchedulerView { DataContext = model } };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("보스", Assert.IsType<TextBlock>(window.FocusManager?.GetFocusedElement()).Text);
        // 새로 받은 일정에 있으면 그 칸으로 간다.
        model.Seek(Target("선택받은 세렌"));
        model.Update(table, Cut(State));
        Dispatcher.UIThread.RunJobs();
        Check();
        // 눌러 연 설명은 그대로 남는다.
        var opened = (TipButton)window.FocusManager!.GetFocusedElement()!;
        window.KeyPressQwerty(Avalonia.Input.PhysicalKey.Enter, Avalonia.Input.RawInputModifiers.None);
        window.KeyReleaseQwerty(Avalonia.Input.PhysicalKey.Enter, Avalonia.Input.RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
        Assert.True(opened.Flyout!.IsOpen);
        opened.Flyout.Hide();
        Dispatcher.UIThread.RunJobs();
        Check();
        // 있던 보스가 새로 받은 일정에 없으면 보스의 머리로 간다. 그 뒤로 굴렸으면 다시 와도 보던 자리에 둔다.
        var others = table with { Boss = [Boss("스우")] };
        model.Update(others, Cut(State));
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("보스", Assert.IsType<TextBlock>(window.FocusManager?.GetFocusedElement()).Text);
        var scroller = window.GetVisualDescendants().OfType<ScrollViewer>().First(scroll => scroll.Name == "Scroller");
        scroller.Offset = new(0, 100);
        Dispatcher.UIThread.RunJobs();
        model.Update(table, Cut(State));
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(100, scroller.Offset.Y);
        window.Close();

        void Check()
        {
            var tip = Assert.IsType<TipButton>(window.FocusManager?.GetFocusedElement());
            Assert.Equal("선택받은 세렌 하드 보스컷 자세히", Avalonia.Automation.AutomationProperties.GetName(tip));
            Assert.InRange(tip.TranslatePoint(new(0, tip.Bounds.Height / 2), window)!.Value.Y, 300, 400);
            Assert.Single(window.GetVisualDescendants().OfType<Border>(), border => border.Name == "SoughtMark" && border.IsEffectivelyVisible);
            Assert.False(tip.Flyout!.IsOpen);
        }
    }

    private static Boss Target(string name) => BossTable.Current.Find(name, "hard")!;

    [AvaloniaTheory]
    [InlineData(1000, 63, false), InlineData(1000, 64, true), InlineData(400, 64, true)]
    public void 보스_표가_낡았을_때만_보스컷에_한_줄을_적는다(double width, int days, bool isShown)
    {
        var cut = new BossCutModel(BossTable.Current, State, "비숍", default, GameDate.Parse($"{BossTable.Current.Date:yyyy-MM-dd}")!.Value.AddDays(days));
        var view = new SchedulerView { DataContext = New(Bosses, cut) };
        var window = new Window { Width = width, Height = 700, Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var line = view.GetVisualDescendants().OfType<TextBlock>().SingleOrDefault(text => text.IsEffectivelyVisible && text.Text?.Contains("기준 보스 정보입니다", StringComparison.Ordinal) == true);
        Assert.Equal(isShown, line is not null);
        if (line is not null) Assert.True(line.TranslatePoint(new(line.Bounds.Width, 0), view)!.Value.X <= width - 16);
        window.Close();
    }

    private static readonly CharacterScheduler Bosses = new([], [],
        [Boss("진 힐라"), Boss("스우"), Boss("선택받은 세렌"), Boss("유피테르"), Boss("루시드"), Boss("시험 보스")], 0, 12);

    private static SchedulerEntry Boss(string name) => new(name, null, "hard", "bossWeekly", null, true, null, null, null, false);

    private static SchedulerModel New(CharacterScheduler scheduler, BossCutModel? cut = null) => new(scheduler, cut, new AppSettings());

    /// <summary>물약 칸을 펼쳐 둔 일정.</summary>
    private static SchedulerModel Unfolded()
    {
        var model = New(Bosses, Cut(Dosed));
        model.Sections.Single().Picker!.IsOpen = true;
        return model;
    }

    private static BossCutModel Cut(CombatState state) => new(BossTable.Current, state, "비숍", default, default);

    private static SchedulerEntryRow Row(SchedulerModel model, string name) => model.Sections.Single().Entries.Single(row => row.FullName == name);

    private static IEnumerable<string> Lines(SchedulerModel model, string name) => Row(model, name).Cut is { } cut
        ? [.. cut.Rows.Select(row => $"{row.Doping} {row.Text}"), .. cut.Lines.Select(line => line.Text)] : (string[])[];

    private static SchedulerModel Model(IEnumerable<string> daily) =>
        New(new CharacterScheduler([.. daily.Select(name => Entry(name, isRegistered: true))], [], [], null, null));

    private static SchedulerEntry Entry(string name, bool isRegistered) =>
        new(name, "quest", null, null, null, isRegistered, 0, 1, "1", false);

    private static IEnumerable<string> Names(SchedulerModel model) => model.Sections.Single().Entries.Select(entry => entry.Name);
}
