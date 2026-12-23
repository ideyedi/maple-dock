using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using MapleDock.App.Hexa;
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

    private static SchedulerModel Model(IEnumerable<string> daily) =>
        new(new CharacterScheduler([.. daily.Select(name => Entry(name, isRegistered: true))], [], [], null, null));

    private static SchedulerEntry Entry(string name, bool isRegistered) =>
        new(name, "quest", null, null, null, isRegistered, 0, 1, "1", false);

    private static IEnumerable<string> Names(SchedulerModel model) => model.Sections.Single().Entries.Select(entry => entry.Name);
}
