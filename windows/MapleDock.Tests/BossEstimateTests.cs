using MapleDock.Core.Bosses;
using MapleDock.Core.Models;
using MapleDock.Core.Storage;

namespace MapleDock.Tests;

public class BossEstimateTests
{
    private static readonly BossTable Table = BossTable.Current;
    private static readonly CombatState Strong = new(285, 95, 1450, 500, 100_000_000);

    [Fact]
    public void 표는_이름과_난이도가_겹치지_않고_빠진_값이_없다()
    {
        Assert.Equal(49, Table.Bosses.Count);
        Assert.Equal(Table.Bosses.Count, Table.Bosses.Select(boss => (boss.Name, boss.Difficulty)).Distinct().Count());
        Assert.Equal(20, Table.Minutes);
        Assert.All(Table.Bosses, boss =>
        {
            Assert.NotEmpty(boss.Phases);
            Assert.InRange(boss.EntryLevel, 190, 295);
            Assert.InRange(boss.Party, 2, 6);
            Assert.All(boss.Phases, phase =>
            {
                Assert.InRange(phase.Level, 210, 295);
                Assert.Contains(phase.Defence, new[] { 300, 330, 380 });
                Assert.True(phase.Hp > 0);
                Assert.Equal(boss.Force == BossForce.None, phase.Force == 0);
            });
        });
    }

    [Fact]
    public void 난이도는_대소문자를_가리지_않고_모르는_보스는_없다고_한다()
    {
        Assert.Equal(122.5, Table.Find("진 힐라", "HARD")!.Hp);
        Assert.Null(Table.Find("진 힐라", "extreme"));
        Assert.Null(Table.Find("진 힐라", null));
        Assert.Null(Table.Find("시험 보스", "hard"));
    }

    [Theory]
    [InlineData(280, 275, 1.2), InlineData(279, 275, 1.18), InlineData(275, 275, 1.1), InlineData(274, 275, 1.053), InlineData(273, 275, 1.007)]
    [InlineData(272, 275, 0.962), InlineData(271, 275, 0.918), InlineData(270, 275, 0.875), InlineData(235, 275, 0), InlineData(200, 275, 0)]
    // 레벨 300 부터는 레벨 차이를 보지 않는다.
    [InlineData(250, 300, 1)]
    public void 레벨_차이(int level, int boss, double expected) => Assert.Equal(expected, BossEstimate.LevelFactor(level, boss), 3);

    [Theory]
    [InlineData(131, 0.1), InlineData(132, 0.3), InlineData(396, 0.6), InlineData(660, 0.7), InlineData(924, 0.8), InlineData(1319, 0.8)]
    [InlineData(1320, 1), InlineData(1451, 1), InlineData(1452, 1.1), InlineData(1716, 1.3), InlineData(1979, 1.3), InlineData(1980, 1.5)]
    public void 아케인포스(int owned, double expected) => Assert.Equal(expected, BossEstimate.ArcaneFactor(owned, 1320));

    [Theory]
    [InlineData(100, 200, 0.05), InlineData(190, 200, 0.9), InlineData(200, 200, 1), InlineData(230, 200, 1.15), InlineData(250, 200, 1.25), InlineData(700, 200, 1.25)]
    public void 어센틱포스(int owned, int required, double expected) => Assert.Equal(expected, BossEstimate.AuthenticFactor(owned, required), 6);

    [Fact]
    public void 레벨과_방어율과_포스를_곱한다()
    {
        // 1.2 × (1 - 3 × 0.05) × 1.1
        Assert.Equal(1.122, Landed("검은 마법사", "hard", 1, new(280, 95, 1460, 0, 1)), 3);
        // 세렌은 페이즈마다 요구하는 포스가 다르다.
        Assert.Equal([0.883, 0.812], new[] { 0, 1 }.Select(phase => Math.Round(Landed("선택받은 세렌", "hard", phase, new(272, 93, 0, 230, 1)), 3)));
        Assert.Equal(0, Landed("스우", "hard", 0, new(280, 66, 0, 0, 1)));
    }

    [Fact]
    public void 적은_보스는_적은_시간_그대로다() =>
        Assert.Equal(8, BossEstimate.Make(Table.Find("진 힐라", "hard")!, Strong, Beat("진 힐라", "hard", 8), Table)!.Minutes, 6);

    [Fact]
    public void 전투력이_두_배가_되면_시간이_절반이다() =>
        Assert.Equal(4, BossEstimate.Make(Table.Find("진 힐라", "hard")!, Strong with { Power = 200_000_000 }, Beat("진 힐라", "hard", 8), Table)!.Minutes, 6);

    [Fact]
    public void 적은_보스는_적을_때의_스탯으로_견준다()
    {
        var before = Beat("진 힐라", "hard", 10) with { State = Strong with { IgnoreDefence = 90 } };
        Assert.Equal(10 * 0.70 / 0.85, BossEstimate.Make(Table.Find("진 힐라", "hard")!, Strong, before, Table)!.Minutes, 6);
        // 데미지가 들어가지 않는 스탯으로 적힌 기록은 쓰지 않는다. 0분이 되어 모두 잡을 수 있다고 나온다.
        var useless = Beat("선택받은 세렌", "normal", 10) with { State = Strong with { IgnoreDefence = 70 } };
        Assert.Null(BossEstimate.Make(Table.Find("진 힐라", "hard")!, Strong, useless, Table));
    }

    [Fact]
    public void HP와_들어가는_데미지로_나머지를_어림한다()
    {
        var target = Table.Find("데미안", "hard")!;
        var from = Table.Find("진 힐라", "hard")!;
        var expected = 8 * (target.Hp / 1.2) / (from.Hp / (1.2 * 1.5));
        Assert.Equal(expected, BossEstimate.Make(target, Strong with { Arcane = 1450 }, Beat("진 힐라", "hard", 8), Table)!.Minutes, 6);
    }

    [Theory]
    [InlineData(13.3, BossVerdict.Likely), InlineData(13.4, BossVerdict.Tight), InlineData(30, BossVerdict.Tight), InlineData(30.1, BossVerdict.Unlikely)]
    public void 어림의_폭이_제한_시간에_걸치면_빠듯하다(double minutes, BossVerdict expected) =>
        Assert.Equal(expected, BossEstimate.Make(Table.Find("진 힐라", "hard")!, Strong, Beat("진 힐라", "hard", minutes), Table)!.Verdict);

    [Fact]
    public void 실제보다_짧게_나올_까닭이_있으면_넉넉하다고_하지_않는다()
    {
        Assert.Equal(BossVerdict.Likely, FromSuu("데미안", 5));
        Assert.Equal(BossVerdict.Tight, FromSuu("진 힐라", 2));
        // 여섯 배가 걸려도 제한 시간 안이다.
        Assert.Equal(BossVerdict.Likely, FromSuu("데미안", 1.5));
        // 마지막 페이즈를 45초 안에 깎아야 한다.
        Assert.Equal(BossVerdict.Tight, Verdict("루시드", 8));
        Assert.Equal(BossVerdict.Likely, BossEstimate.Make(Table.Find("루시드", "hard")!, Strong, Beat("루시드", "hard", 2), Table)!.Verdict);

        static BossVerdict FromSuu(string name, double minutes) =>
            BossEstimate.Make(Table.Find(name, "hard")!, Strong, Beat("스우", "hard", minutes), Table)!.Verdict;

        static BossVerdict Verdict(string name, double minutes) =>
            BossEstimate.Make(Table.Find(name, "hard")!, Strong, Beat("진 힐라", "hard", minutes), Table)!.Verdict;
    }

    [Fact]
    public void 데미지가_들어가지_않으면_어림하지_않는다()
    {
        // 300% 에는 들어가지만 380% 에는 들어가지 않는 방어율 무시.
        var weak = Strong with { IgnoreDefence = 70 };
        Assert.Null(BossEstimate.Make(Table.Find("선택받은 세렌", "normal")!, weak, new(DopingKind.None, "진 힐라", "hard", 8, weak, default), Table));
        Assert.Null(BossEstimate.Make(Table.Find("진 힐라", "hard")!, Strong, new(DopingKind.None, "사라진 보스", "hard", 8, Strong, default), Table));
    }

    [Fact]
    public void 스탯을_하나라도_읽지_못하면_계산하지_않는다()
    {
        var basic = new CharacterBasic("-", "-", "-", 285, null, null, null, null);
        CharacterStat.Stat[] stats = [new("방어율 무시", "95.12"), new("아케인포스", "1450"), new("어센틱포스", "500"), new("전투력", "100000000")];
        Assert.Equal(Strong with { IgnoreDefence = 95.12 }, CombatState.From(basic, new(stats)));
        Assert.All(stats, missing => Assert.Null(CombatState.From(basic, new([.. stats.Where(stat => stat != missing)]))));
        Assert.Null(CombatState.From(null, new(stats)));
        Assert.Null(CombatState.From(basic, null));
    }

    [Fact]
    public async Task 기록은_캐릭터와_도핑마다_하나씩_남는다()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(folder.FullName, "snapshots.sqlite");
            var first = new BossReference(DopingKind.None, "진 힐라", "hard", 8.5, Strong, DateTimeOffset.FromUnixTimeSeconds(1_790_000_000));
            var cheap = first with { Doping = DopingKind.Cheap, Minutes = 6 };
            using (var store = new SnapshotStore(path))
            {
                await store.SaveBossReferenceAsync(first with { Minutes = 12 }, "a");
                await store.SaveBossReferenceAsync(first, "a");
                await store.SaveBossReferenceAsync(cheap, "a");
                await store.SaveBossReferenceAsync(first, "b");
            }
            using (var store = new SnapshotStore(path))
            {
                Assert.Equal([first, cheap], (await store.BossReferencesAsync("a")).OrderBy(reference => reference.Doping));
                await store.DeleteBossReferenceAsync(DopingKind.None, "a");
                Assert.Equal([cheap], await store.BossReferencesAsync("a"));
                Assert.Equal([first], await store.BossReferencesAsync("b"));
            }
        }
        finally
        {
            folder.Delete(true);
        }
    }

    private static BossReference Beat(string name, string difficulty, double minutes) => new(DopingKind.None, name, difficulty, minutes, Strong, default);

    private static double Landed(string name, string difficulty, int phase, CombatState state)
    {
        var boss = Table.Find(name, difficulty)!;
        return BossEstimate.Landed(boss.Force, boss.Phases[phase], state);
    }
}
