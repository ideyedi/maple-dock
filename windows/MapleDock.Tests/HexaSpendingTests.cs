using MapleDock.Core.Models;

namespace MapleDock.Tests;

public class HexaSpendingTests
{
    private static HexaSpending Spend(params (string Name, int Level, string Type)[] cores) =>
        HexaSpending.Of(new HexaMatrix([.. cores.Select(core => new HexaCore(core.Name, core.Level, 0, core.Type, []))]))!;

    /// <summary>공개된 표의 누적 값(1, 10, 20, 30레벨).</summary>
    [Theory]
    [InlineData("오리진", "스킬 코어", 5, 100, 30, 680, 80, 2110, 150, 4500)]
    [InlineData("쉐도우 리츄얼", "스킬 코어", 7, 140, 27, 572, 64, 1641, 117, 3442)]
    [InlineData("가 VI/나 VI", "마스터리 코어", 3, 50, 18, 342, 45, 1057, 83, 2252)]
    [InlineData("가 강화", "강화 코어", 4, 75, 27, 513, 67, 1588, 123, 3383)]
    [InlineData("솔 야누스", "공용 코어", 7, 125, 46, 903, 116, 2916, 208, 6268)]
    [InlineData("솔 헤카테", "공용 코어", 7, 125, 46, 903, 116, 2916, 208, 6268)]
    [InlineData("직업군의 공용 스킬 VI", "공용 코어", 4, 90, 28, 610, 74, 1886, 137, 4035)]
    public void 코어마다_공개된_표만큼_든다(string name, string type, params int[] expected)
    {
        int[] actual = [.. new[] { 1, 10, 20, 30 }.Select(level => Spend((name, level, type))).SelectMany(spending => new[] { (int)spending.Erda.Spent, (int)spending.Fragments.Spent })];
        Assert.Equal(expected, actual);
    }

    [Fact]
    public void 코어_열넷을_모두_올리면_전체와_같다()
    {
        var spending = Spend([
            ("가", 30, "스킬 코어"), ("나", 30, "스킬 코어"), ("[발현] 스트라이크 임팩트", 30, "스킬 코어"),
            .. Enumerable.Repeat(("다", 30, "마스터리 코어"), 4), .. Enumerable.Repeat(("라", 30, "강화 코어"), 4),
            ("솔 야누스", 30, "공용 코어"), ("솔 헤카테", 30, "공용 코어"), ("마", 30, "공용 코어")]);
        Assert.Equal(("1,794 / 1,794", "51,553 / 51,553"), (spending.Erda.AmountText, spending.Fragments.AmountText));
        Assert.Equal(("100%", false), (spending.Erda.PercentText, spending.HasUncounted));
        Assert.Equal(
            [new("스킬 코어", "417", "12,442"), new("마스터리 코어", "332", "9,008"), new("강화 코어", "492", "13,532"), new("공용 코어", "553", "16,571")],
            spending.Rows);
    }

    [Fact]
    public void 이상한_레벨과_더_많은_코어에도_전체를_넘지_않는다()
    {
        Assert.Equal((0, 150), (Spend(("가", -3, "스킬 코어")).Erda.Spent, Spend(("가", 99, "스킬 코어")).Erda.Spent));
        var spending = Spend([.. Enumerable.Repeat(("가", 30, "마스터리 코어"), 40)]);
        Assert.InRange(spending.Erda.Progress, 0, 1);
        Assert.Equal(40 * 83, spending.Erda.Spent);
    }

    [Fact]
    public void 이벤트_레벨과_모르는_코어는_세지_않는다()
    {
        var spending = HexaSpending.Of(new HexaMatrix([new("솔 야누스", 0, 30, "공용 코어", []), new("가", 9, 0, "새 코어", [])]))!;
        Assert.Equal((0, 0, "드는 양을 모르는 코어 1개는 빼고 셌습니다."), (spending.Erda.Spent, spending.Fragments.Spent, spending.UncountedText));
        Assert.Null(HexaSpending.Of(null));
        Assert.Null(HexaSpending.Of(new HexaMatrix([])));
    }

    [Fact]
    public void 다음_레벨에_드는_수는_누적한_것의_차이다()
    {
        foreach (var (name, type) in new[] { ("오리진", "스킬 코어"), ("쉐도우 리츄얼", "스킬 코어"), ("가", "마스터리 코어"), ("가", "강화 코어"), ("솔 야누스", "공용 코어"), ("가", "공용 코어") })
        {
            for (var level = 0; level < 30; level++)
            {
                var (now, then) = (Spend((name, level, type)), Spend((name, level + 1, type)));
                Assert.Equal(new(then.Erda.Spent - now.Erda.Spent, then.Fragments.Spent - now.Fragments.Spent), HexaSpending.NextOf(new(name, level, 0, type, []))!.Cost);
            }
        }
        Assert.Equal("다음 레벨: 솔 에르다 3, 조각 80", HexaSpending.NextOf(new("오리진", 10, 0, "스킬 코어", []))!.Text);
    }

    [Fact]
    public void 다_올렸거나_모르는_코어는_다음_레벨이_없다()
    {
        Assert.Null(HexaSpending.NextOf(new("가", 30, 0, "스킬 코어", [])));
        Assert.Null(HexaSpending.NextOf(new("가", 3, 0, "새 코어", [])));
        // 이벤트 레벨이 30 이어도 제 레벨은 더 올릴 수 있다.
        Assert.NotNull(HexaSpending.NextOf(new("솔 야누스", 0, 30, "공용 코어", [])));
    }

    [Fact]
    public void 목표까지_드는_수는_사이_레벨을_모두_더한_것이다()
    {
        var goals = HexaSpending.GoalsOf(new("오리진", 8, 0, "스킬 코어", []));
        Assert.Equal(Enumerable.Range(9, 22), goals.Select(goal => goal.Level));
        foreach (var goal in goals)
        {
            var (now, then) = (Spend(("오리진", 8, "스킬 코어")), Spend(("오리진", goal.Level, "스킬 코어")));
            Assert.Equal(new(then.Erda.Spent - now.Erda.Spent, then.Fragments.Spent - now.Fragments.Spent), goal.Cost);
        }
        Assert.Equal("Lv. 10까지: 솔 에르다 13, 조각 265", goals[1].Text);
        Assert.Equal((30, 1), (HexaSpending.GoalsOf(new("솔 야누스", 0, 30, "공용 코어", [])).Count, HexaSpending.GoalsOf(new("가", 29, 0, "강화 코어", [])).Count));
        Assert.Empty(HexaSpending.GoalsOf(new("가", 30, 0, "강화 코어", [])));
        Assert.Empty(HexaSpending.GoalsOf(new("가", 3, 0, "새 코어", [])));
    }

    [Fact]
    public void 고른_목표를_더하고_모자란_조각을_말한다()
    {
        HexaGoal[] goals = [new(10, new(13, 265)), new(20, new(100, 2_000))];
        Assert.Equal("코어 2개의 목표까지 솔 에르다 113, 조각 2,265", HexaGoal.SummaryOf(goals));
        Assert.Equal("조각 1,265개가 모자랍니다", HexaGoal.ShortageOf(goals, 1_000));
        Assert.Equal("가진 조각으로 모두 올릴 수 있습니다", HexaGoal.ShortageOf(goals, 2_265));
        Assert.Equal((null, null, null), (HexaGoal.SummaryOf([]), HexaGoal.ShortageOf([], 10), HexaGoal.ShortageOf(goals, null)));
    }

    [Fact]
    public void 목표는_다음_레벨을_차례로_더한_것이다()
    {
        foreach (var (name, type) in new[] { ("오리진", "스킬 코어"), ("쉐도우 리츄얼", "스킬 코어"), ("가", "마스터리 코어"), ("가", "강화 코어"), ("솔 야누스", "공용 코어"), ("가", "공용 코어") })
        {
            // 이벤트 레벨은 보지 않고, 0보다 작은 레벨은 0으로 본다.
            foreach (var start in new[] { int.MinValue, -3, 0, 1, 9, 29, 30, 31 })
            {
                var (cost, level, expected) = (new ErdaAmount(0, 0), start, new List<HexaGoal>());
                while (HexaSpending.NextOf(new(name, level, 30, type, [])) is { } next)
                {
                    level = Math.Max(level, 0) + 1;
                    expected.Add(new(level, cost += next.Cost));
                }
                Assert.Equal(expected, HexaSpending.GoalsOf(new(name, start, 30, type, [])));
            }
        }
    }
}
