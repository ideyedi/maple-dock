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
    public void 방어율_무시가_모자라면_그렇다고_말한다() =>
        Assert.Equal("방어율 무시 부족", NextBoss.Find(Only(Single(defence: 380)), State with { IgnoreDefence = 80 })!.Shortage);

    [Fact]
    public void 들어갈_수_없거나_식이_맞지_않는_보스와_다_잡는_캐릭터는_없다()
    {
        Assert.Null(NextBoss.Find(Only(Single()), State with { Level = 259 }));
        Assert.Null(NextBoss.Find(Only(Single() with { Caution = BossCaution.NoCut }), State));
        Assert.Null(NextBoss.Find(Only(Single()), State with { Power = 90_000_000_000 }));
        Assert.Null(NextBoss.Find(Table, null));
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
