using MapleDock.Core.Bosses;

namespace MapleDock.Tests;

public class NextBossTests
{
    private static readonly BossTable Table = BossTable.Current;
    private static readonly CombatState State = new(285, 95, 1450, 500, 60_000_000);

    private static BossCut? Cut(Boss boss, CombatState state) => BossCut.Make(boss, state, DopingKind.Cheap, Table.Minutes);

    private static Boss Single(BossForce force = BossForce.None, int needed = 0, int defence = 300, string name = "시험 보스", double hp = 500) =>
        new(name, "hard", 260, 6, [new(275, defence, hp, needed)], force);

    private static BossTable Only(params Boss[] bosses) => Table with { Bosses = bosses };

    [Theory]
    [InlineData(20_000_000), InlineData(60_000_000), InlineData(150_000_000)]
    public void 모자란_전투력을_채우면_그_보스를_잡을_수_있다(long power)
    {
        var state = State with { Power = power };
        var next = NextBoss.Find(Table, state)!;
        var boss = Table.Bosses.Single(boss => $"{boss.Name} {Core.Models.SchedulerEntry.LabelOf(boss.Difficulty)}" == next.Name);
        var cut = Cut(boss, state)!;
        Assert.True(cut.Low > power);
        Assert.StartsWith("전투력 약 ", next.Shortage);
        Assert.True(Cut(boss, state with { Power = cut.Low })!.Verdict is BossVerdict.Ample or BossVerdict.Varies);
        // 더 가까운 보스를 건너뛰지 않는다.
        Assert.DoesNotContain(Table.Bosses, other => other.Caution != BossCaution.NoCut && state.Level >= other.EntryLevel
            && Cut(other, state) is { } own && own.Low > power && own.Low < cut.Low);
    }

    [Fact]
    public void 포스가_모자라면_전투력_대신_포스를_말한다()
    {
        var next = NextBoss.Find(Only(Single(BossForce.Authentic, 400)), State with { Authentic = 280 })!;
        Assert.Equal(("시험 보스 하드", "어센틱포스 120 더 필요", "지금 280, 요구치 400"), (next.Name, next.Shortage, next.Detail));
        Assert.Equal("아케인포스 1120 더 필요", NextBoss.Find(Only(Single(BossForce.Arcane, 1320)), State with { Arcane = 200 })!.Shortage);
    }

    [Fact]
    public void 포스가_조금_모자라면_전투력과_함께_말한다()
    {
        var next = NextBoss.Find(Only(Single(BossForce.Arcane, 1320)), State with { Arcane = 1000 })!;
        Assert.StartsWith("전투력 약 ", next.Shortage);
        Assert.EndsWith("(흙도핑) · 아케인포스도 320 부족", next.Detail);
    }

    [Fact]
    public void 방어율_무시가_모자라면_얼마부터인지_말한다()
    {
        var next = NextBoss.Find(Only(Single(defence: 380)), State with { IgnoreDefence = 80 })!;
        Assert.Equal(("방어율 무시 86.9%부터 (지금\u00a080%)", "이 값부터 데미지가 절반 이상 들어갑니다. 스킬에 붙은 방어율 무시는 빠져 있습니다"), (next.Shortage, next.Detail));
        // 포스 배율이 0.4 면 방어율을 다 무시해도 절반이 되지 않는다.
        var boss = new Boss("시험 보스", "hard", 260, 6, [new(275, 400, 500, 400)], BossForce.Authentic);
        Assert.Equal("방어율 무시 부족", NextBoss.Find(Only(boss), State with { IgnoreDefence = 80, Authentic = 340 })!.Shortage);
    }

    [Fact]
    public void 방무_물약을_켜면_그것까지_넣은_값으로_말한다()
    {
        var state = State with { IgnoreDefence = 80, Damage = new DamageStats(5000, 400, 80) };
        var boss = Only(Single(defence: 380));
        // 파란별의 20% 는 남은 20% 에 곱해져 84% 다.
        Assert.Equal("방어율 무시 86.9%부터 (지금\u00a084%, 물약\u00a0포함)", NextBoss.Find(boss, state, Potion.Of(["blue-star"]))!.Shortage);
        Assert.Equal("방어율 무시 86.9%부터 (지금\u00a080%)", NextBoss.Find(boss, state, Potion.Of(Potion.Cheap))!.Shortage);
    }

    [Fact]
    public void 들어갈_수_없거나_식이_맞지_않는_보스와_다_잡는_캐릭터는_없다()
    {
        Assert.Null(NextBoss.Find(Only(Single()), State with { Level = 259 }));
        Assert.Null(NextBoss.Find(Only(Single() with { Caution = BossCaution.NoCut }), State));
        Assert.Null(NextBoss.Find(Only(Single()), State with { Power = 90_000_000_000 }));
        Assert.Null(NextBoss.Find(Table, null));
    }

    /// <summary>보스컷에 나오는 경고가 개요에서 빠지면 숫자를 그대로 믿는다.</summary>
    [Theory]
    [InlineData("비숍", 60_000_000, 3, null)]
    [InlineData("비숍", 19_990_000, 3, "이 전투력대에서 혼자 잡은 기록이 적어 덜 정확합니다")]
    [InlineData("비숍", 300_010_000, 3, "이 전투력대에서 혼자 잡은 기록이 적어 덜 정확합니다")]
    [InlineData("제논", 60_000_000, 0, "제논은 12월 17일에 전투력 계산이 바뀌어 덜 정확합니다")]
    [InlineData("데몬어벤져", 60_000_000, 3, "데몬어벤져는 12월 17일에 전투력 계산이 바뀌어 덜 정확합니다")]
    [InlineData("비숍", 60_000_000, 0, "이 보스를 혼자 잡은 기록이 없어 덜 정확합니다")]
    public void 전투력을_말할_때만_덜_정확한_까닭을_적는다(string job, long power, int clears, string? expected)
    {
        var (state, boss) = (State with { Power = power }, Single(hp: 50_000) with { Clears = clears });
        var next = NextBoss.Find(Only(boss), state, job: job)!;
        Assert.StartsWith("전투력 약 ", next.Shortage);
        Assert.Equal(expected, next.Warning);
        if (clears > 0) Assert.Equal(expected, new BossCutModel(Table, state, job, default, default).Warning);

        boss = boss with { Force = BossForce.Authentic, Phases = [new(275, 300, 50_000, 400)] };
        next = NextBoss.Find(Only(boss), state with { Authentic = 100 }, job: job)!;
        Assert.Equal(("어센틱포스 300 더 필요", null), (next.Shortage, next.Warning));
        Assert.Null(NextBoss.Find(Only(Single(defence: 380) with { Clears = clears }), state with { IgnoreDefence = 80 }, job: job)!.Warning);
    }

    [Fact]
    public void 고른_물약으로_셈한다()
    {
        var state = State with { Damage = new DamageStats(5000, 400, 80) };
        var boss = Only(Single());
        Assert.EndsWith("(노도핑)", NextBoss.Find(boss, state, [])!.Detail);
        Assert.EndsWith("(흙도핑)", NextBoss.Find(boss, state, Potion.Of(Potion.Cheap))!.Detail);
        Assert.EndsWith("(내 도핑)", NextBoss.Find(boss, state, [.. Potion.Of(Potion.Cheap).Skip(1)])!.Detail);
        // 물약을 셈할 수 없으면 흙도핑이다.
        Assert.EndsWith("(흙도핑)", NextBoss.Find(boss, State, [])!.Detail);
    }
}
