using MapleDock.Core.Bosses;
using MapleDock.Core.Models;

namespace MapleDock.Tests;

public class BossCutTests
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

    [Theory]
    [InlineData(-1, false), InlineData(0, false), InlineData(63, false), InlineData(64, true)]
    public void 표를_확인한_지_오래되면_한_줄로_알린다(int days, bool isOld)
    {
        var table = Table with { Date = new DateOnly(2026, 1, 2) };
        var today = GameDate.Parse("2026-01-02")!.Value.AddDays(days);
        var expected = isOld ? "2026년 1월 2일 기준 보스 정보입니다. 그 뒤 패치로 달라졌을 수 있습니다" : null;
        Assert.Equal(expected, table.OldText(today));
        Assert.Equal(expected, new BossCutModel(table, Strong, "비숍", default, today).OldTableText);
    }

    [Fact]
    public void 스탯과_표의_날짜를_같은_모양으로_적는다()
    {
        var table = Table with { Date = new DateOnly(2026, 1, 2) };
        var cut = new BossCutModel(table, Strong, "비숍", new DateTimeOffset(2026, 12, 28, 6, 0, 0, TimeSpan.FromHours(9)), GameDate.Parse("2026-01-02")!.Value);
        Assert.Equal("스탯 12월 28일 06:00 조회 · 보스 표 1월 2일 · 계산 근거", cut.Basis);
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
    public void 레벨_차이(int level, int boss, double expected) => Assert.Equal(expected, BossCut.LevelFactor(level, boss), 3);

    [Theory]
    [InlineData(131, 0.1), InlineData(132, 0.3), InlineData(396, 0.6), InlineData(660, 0.7), InlineData(924, 0.8), InlineData(1319, 0.8)]
    [InlineData(1320, 1), InlineData(1451, 1), InlineData(1452, 1.1), InlineData(1716, 1.3), InlineData(1979, 1.3), InlineData(1980, 1.5)]
    public void 아케인포스(int owned, double expected) => Assert.Equal(expected, BossCut.ArcaneFactor(owned, 1320));

    [Theory]
    [InlineData(100, 200, 0.05), InlineData(190, 200, 0.9), InlineData(200, 200, 1), InlineData(230, 200, 1.15), InlineData(250, 200, 1.25), InlineData(700, 200, 1.25)]
    public void 어센틱포스(int owned, int required, double expected) => Assert.Equal(expected, BossCut.AuthenticFactor(owned, required), 6);

    [Fact]
    public void 레벨과_방어율과_포스를_곱한다()
    {
        // 1.2 × (1 - 3 × 0.05) × 1.1
        Assert.Equal(1.122, Landed("검은 마법사", "hard", 1, new(280, 95, 1460, 0, 1)), 3);
        // 세렌은 페이즈마다 요구하는 포스가 다르다.
        Assert.Equal([0.883, 0.812], new[] { 0, 1 }.Select(phase => Math.Round(Landed("선택받은 세렌", "hard", phase, new(272, 93, 0, 230, 1)), 3)));
        Assert.Equal(0, Landed("스우", "hard", 0, new(280, 66, 0, 0, 1)));
    }

    /// <summary>식을 맞춘 스크립트가 같은 스탯으로 낸 값(만). 옮겨 적다 틀리면 여기서 걸린다.</summary>
    [Theory]
    [InlineData("진 힐라", "hard", DopingKind.None, 4046.9, 5019.0)]
    [InlineData("진 힐라", "hard", DopingKind.Cheap, 3603.6, 4490.5)]
    [InlineData("진 힐라", "hard", DopingKind.Full, 3014.0, 3791.4)]
    [InlineData("검은 마법사", "hard", DopingKind.None, 7434.3, 9221.1)]
    [InlineData("검은 마법사", "hard", DopingKind.Cheap, 6706.2, 8348.2)]
    [InlineData("검은 마법사", "hard", DopingKind.Full, 5767.8, 7218.8)]
    [InlineData("데미안", "hard", DopingKind.None, 2050.4, 2542.6)]
    [InlineData("데미안", "hard", DopingKind.Cheap, 1793.5, 2237.2)]
    [InlineData("데미안", "hard", DopingKind.Full, 1433.2, 1812.3)]
    [InlineData("최초의 대적자", "easy", DopingKind.None, 10332.9, 12817.1)]
    [InlineData("최초의 대적자", "easy", DopingKind.Cheap, 9373.1, 11669.1)]
    [InlineData("최초의 대적자", "easy", DopingKind.Full, 8123.3, 10156.2)]
    [InlineData("선택받은 세렌", "hard", DopingKind.None, 11489.3, 14251.8)]
    [InlineData("선택받은 세렌", "hard", DopingKind.Cheap, 10440.9, 12998.8)]
    [InlineData("선택받은 세렌", "hard", DopingKind.Full, 9067.7, 11337.6)]
    public void 필요한_전투력은_맞춘_식과_같다(string name, string difficulty, DopingKind doping, double low, double high)
    {
        var cut = BossCut.Make(Table.Find(name, difficulty)!, Strong, doping, 20)!;
        Assert.InRange(cut.Low / 10_000d, low * 0.999, low * 1.001);
        Assert.InRange(cut.High / 10_000d, high * 0.999, high * 1.001);
    }

    [Theory]
    [InlineData(500, 1.19), InlineData(1000, 1.19), InlineData(3000, 1.15), InlineData(15000, 1.11), InlineData(90000, 1.11)]
    public void 흙도핑의_효과(double power, double expected) => Assert.Equal(expected, BossCut.Gain(DopingKind.Cheap, power), 6);

    [Fact]
    public void 도핑을_더할수록_필요한_전투력이_준다()
    {
        Assert.Equal(1, BossCut.Gain(DopingKind.None, 3000));
        Assert.Equal((1.15 + 1.13) / 2, BossCut.Gain(DopingKind.Cheap, Math.Sqrt(3000d * 6000)), 6);
        foreach (var boss in Table.Bosses)
        {
            var cuts = Enum.GetValues<DopingKind>().Select(doping => BossCut.Make(boss, Strong with { Authentic = 900, Level = 295 }, doping, 20)!).ToList();
            Assert.True(cuts[0].Low > cuts[1].Low && cuts[1].Low > cuts[2].Low, boss.Name);
            Assert.All(cuts, cut => Assert.True(cut.High > cut.Low));
        }
    }

    [Fact]
    public void 전투력에_따라_넉넉함과_갈림과_빠듯함과_부족으로_나뉜다()
    {
        Assert.Equal((BossVerdict.Short, BossVerdict.Tight, BossVerdict.Tight), (At("진 힐라", 0.6), At("진 힐라", 0.65), At("진 힐라", 0.99)));
        Assert.Equal((BossVerdict.Varies, BossVerdict.Varies, BossVerdict.Ample), (At("진 힐라", 1.01), At("진 힐라", 2.4), At("진 힐라", 2.5)));
        // 전투력이 남아도 실패한 기록이 있는 보스는 훨씬 더 남아야 한다.
        Assert.Equal((BossVerdict.Varies, BossVerdict.Ample), (At("데미안", 2.6), At("데미안", 5)));

        static BossVerdict At(string name, double ratio)
        {
            var boss = Table.Find(name, "hard")!;
            return BossCut.Make(boss, Strong with { Power = (long)(BossCut.Make(boss, Strong, DopingKind.None, 20)!.Low * ratio) }, DopingKind.None, 20)!.Verdict;
        }
    }

    /// <summary>실제로 실패한 전투력(만, 지금 눈금). 식으로만 셈하면 모두 7분 안이라 넉넉하다고 나온다.</summary>
    [Theory]
    [InlineData("루시드", "easy", 1168), InlineData("윌", "easy", 1905), InlineData("듄켈", "normal", 2286)]
    public void 실패한_기록이_있는_낮은_보스를_그_전투력에서_넉넉하다고_하지_않는다(string name, string difficulty, long power)
    {
        var boss = Table.Find(name, difficulty)!;
        var state = new CombatState(275, 94, 1320, 0, power * 10_000);
        Assert.Equal(BossVerdict.Varies, BossCut.Make(boss, state, DopingKind.Cheap, 20)!.Verdict);
        Assert.Equal(BossVerdict.Ample, BossCut.Make(boss with { Caution = BossCaution.None }, state, DopingKind.Cheap, 20)!.Verdict);
    }

    [Theory]
    [InlineData("루시드", "easy", BossCaution.NoCut), InlineData("루시드", "normal", BossCaution.NoCut), InlineData("윌", "easy", BossCaution.Margin)]
    [InlineData("윌", "normal", BossCaution.Margin), InlineData("더스크", "normal", BossCaution.Margin), InlineData("듄켈", "normal", BossCaution.Margin)]
    public void 식에_기록이_없는_낮은_보스는_따로_다룬다(string name, string difficulty, BossCaution expected) =>
        Assert.Equal(expected, Table.Find(name, difficulty)!.Caution);

    [Fact]
    public void 데미지가_절반도_들어가지_않으면_까닭을_대고_셈하지_않는다()
    {
        Assert.Equal(BossLack.IgnoreDefence, Lack("진 힐라", "hard", Strong with { IgnoreDefence = 70 }));
        Assert.Equal(BossLack.Force, Lack("진 힐라", "hard", Strong with { Arcane = 200 }));
        Assert.Equal(BossLack.Level, Lack("스우", "extreme", Strong with { Level = 245 }));
        Assert.Null(BossCut.Lacking(Table.Find("진 힐라", "hard")!, Strong));

        static BossLack? Lack(string name, string difficulty, CombatState state)
        {
            var boss = Table.Find(name, difficulty)!;
            Assert.Null(BossCut.Make(boss, state, DopingKind.None, 20));
            return BossCut.Lacking(boss, state);
        }
    }

    [Fact]
    public void 적은_방어율_무시면_부족이_풀리고_그보다_한_눈금_낮으면_풀리지_않는다()
    {
        var found = 0;
        foreach (var boss in Table.Bosses)
        foreach (var (arcane, authentic) in new[] { (1450, 800), (1000, 300), (700, 200), (200, 0) })
        foreach (var owned in new[] { 0, 60, 85 })
        {
            var state = new CombatState(285, owned, arcane, authentic, 100_000_000);
            if (BossCut.Lacking(boss, state) != BossLack.IgnoreDefence) continue;
            if (BossCut.IgnoreNeeded(boss, state) is not { } needed)
            {
                Assert.NotNull(BossCut.Lacking(boss, state with { IgnoreDefence = 100 }));
                continue;
            }
            found++;
            Assert.True(needed > owned);
            Assert.Null(BossCut.Lacking(boss, state with { IgnoreDefence = needed }));
            Assert.NotNull(BossCut.Lacking(boss, state with { IgnoreDefence = needed - 0.1 }));
        }
        Assert.True(found > 50);
    }

    [Fact]
    public void 페이즈가_여럿이면_가장_높은_방어율_무시를_적는다()
    {
        Boss boss = new("-", "-", 1, 1, [new(200, 300, 100, 400), new(200, 380, 100, 400), new(200, 300, 100, 480)], BossForce.Authentic);
        Assert.Equal(83.4, BossCut.IgnoreNeeded(boss with { Phases = [boss.Phases[0] with { Force = 480 }] }, new(285, 0, 0, 480, 1)));
        Assert.Equal(86.9, BossCut.IgnoreNeeded(boss with { Phases = [boss.Phases[0] with { Force = 480 }, boss.Phases[1] with { Force = 480 }] }, new(285, 0, 0, 480, 1)));
        // 둘째는 방어율이 낮아도 포스 배율이 0.6 이라 더 높아야 한다. 1 - 3 × (1 - x) = 0.5 / 0.6
        Assert.Equal(94.5, BossCut.IgnoreNeeded(boss with { Phases = [boss.Phases[1] with { Force = 440 }, boss.Phases[0] with { Force = 480 }] }, new(285, 0, 0, 440, 1)));
    }

    /// <summary>필요 전투력의 식을 뒤집은 것이라, 필요 전투력의 DPS 를 제한 시간 내내 넣으면 보스의 HP 다.</summary>
    [Fact]
    public void 초당_데미지는_필요_전투력의_식과_맞는다()
    {
        var boss = new Boss("-", "-", 1, 1, [new BossPhase(300, 0, 2_000)]);
        var cut = BossCut.Make(boss, Strong, DopingKind.None, 20)!;
        Assert.Equal(2_000, BossCut.DamagePerSecond(cut.Low).High * 1200 / 1e12, 0.01);
        Assert.Equal(2_000, BossCut.DamagePerSecond(cut.High).Low * 1200 / 1e12, 0.01);
    }

    [Theory]
    [InlineData(60_000_000, 821, 1056), InlineData(100_000_000, 1489, 1914)]
    public void 초당_데미지의_값(long power, double low, double high)
    {
        var dps = BossCut.DamagePerSecond(power);
        Assert.Equal((low, high), (Math.Round(dps.Low / 1e8), Math.Round(dps.High / 1e8)));
    }

    [Theory]
    [InlineData(100_000_000, "실전 예상 DPS 약 1,500억~1,900억"), InlineData(60_000_000, "실전 예상 DPS 약 820억~1,100억"), InlineData(700_000_000, "실전 예상 DPS 약 1.4조~1.8조")]
    [InlineData(1_000, "실전 예상 DPS 약 22만~29만"), InlineData(80, "실전 예상 DPS 약 1만~2만"), InlineData(10, null), InlineData(0, null), InlineData(null, null)]
    public void 실전_예상_DPS_는_두_자리로_보인다(int? power, string? expected) => Assert.Equal(expected, BossCutModel.DpsText(power));

    [Fact]
    public void 전투력이_아무리_커도_실전_예상_DPS_를_적는다() => Assert.EndsWith("조", BossCutModel.DpsText(long.MaxValue));

    [Fact]
    public void 식을_맞추는_데_쓴_클리어는_모두_77건이다() => Assert.Equal(77, Table.Bosses.Sum(boss => boss.Clears));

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

    private static double Landed(string name, string difficulty, int phase, CombatState state)
    {
        var boss = Table.Find(name, difficulty)!;
        return BossCut.Rate(boss.Force, boss.Phases[phase], state).Total;
    }

    private static readonly DamageStats Damage = new(8000, 440, 100);

    private static BossCutCell CellOf(string name, string difficulty, CombatState state, params string[] potions) =>
        new BossCutModel(Table, state with { Damage = Damage }, "비숍", default, default, Potion.Of(potions))
            .Cell(new(name, null, difficulty, "bossWeekly", null, true, null, null, null, false))!;

    /// <summary>시간은 페이즈마다 더해지므로 HP 로 무게를 둔 조화평균이다. 익스트림 세렌은 산술평균(0.75)이나 범위의 가운데(0.87)가 아니다.</summary>
    [Theory]
    [InlineData("선택받은 세렌", "extreme", 275, 94, 200, 0.730), InlineData("선택받은 세렌", "hard", 275, 94, 200, 0.896)]
    [InlineData("감시자 칼로스", "normal", 280, 94, 300, 0.937), InlineData("카링", "easy", 280, 90, 300, 0.930)]
    public void 페이즈를_합친_배율은_HP_로_무게를_둔_조화평균이다(string name, string difficulty, int level, double ignore, int authentic, double expected) =>
        Assert.Equal(expected, BossCut.Landed(Table.Find(name, difficulty)!, new(level, ignore, 1320, authentic, 1)), 3);

    /// <summary>시간으로 무게를 둔 평균은 위의 조화평균과 같다. HP 로 무게를 둔 평균으로 읽히면 포스가 모자란 하드 세렌에서 0.05 가 아니라 0.13 이어야 한다.</summary>
    [Fact]
    public void 배율의_설명은_실제_셈을_말한다()
    {
        Assert.Contains("오래 걸리는 페이즈일수록 크게 반영한 평균", BossCutText.Rate);
        Assert.DoesNotContain("HP가 많은", BossCutText.Rate);
    }

    [Fact]
    public void 필요_전투력은_합친_배율_하나로_셈한_것과_같다()
    {
        var state = new CombatState(275, 94, 1320, 200, 100_000_000);
        var boss = Table.Find("선택받은 세렌", "extreme")!;
        var one = boss with { Phases = [new(300, 0, boss.Hp / BossCut.Landed(boss, state))], Force = BossForce.None };
        Assert.Equal(BossCut.Make(one, state, DopingKind.None, 20)!.Low / 1e4, BossCut.Make(boss, state, DopingKind.None, 20)!.Low / 1e4, 0);
    }

    [Theory]
    [InlineData("진 힐라", "hard", 90, "1.09배", "blue-star", "1.19배", "레벨\u00a01.2 ×\u00a0방어율\u00a00.76 ×\u00a0포스\u00a01.3")]
    [InlineData("카링", "easy", 90, "0.93배", "blue-star", "1.04배", "레벨\u00a01.2 ×\u00a0방어율\u00a00.7 ×\u00a0포스\u00a01.25")]
    [InlineData("카링", "easy", 90, "0.93배", "blue-star,vip", "1.11배", "레벨\u00a01.2 ×\u00a0방어율\u00a00.74 ×\u00a0포스\u00a01.25")]
    [InlineData("카링", "easy", 94, "1.16배", "vip", "1.21배", "레벨\u00a01.2 ×\u00a0방어율\u00a00.81 ×\u00a0포스\u00a01.25")]
    public void 방무_물약을_켜면_그것까지_넣은_배율을_따로_적는다(string name, string difficulty, double ignore, string bare, string potions, string doped, string parts)
    {
        var rates = CellOf(name, difficulty, new(280, ignore, 1320, 300, 100_000_000), potions.Split(',')).Rates;
        Assert.Equal([("배율", bare), ("물약 뒤", doped)], rates.Select(rate => (rate.Label, rate.Text)));
        Assert.Equal(parts, rates[1].Parts);
    }

    [Fact]
    public void 방무가_없는_물약만_켜면_배율은_한_줄이다()
    {
        var state = new CombatState(280, 90, 1320, 300, 100_000_000);
        Assert.Single(CellOf("카링", "easy", state, [.. Potion.Cheap]).Rates);
        Assert.Single(CellOf("카링", "easy", state).Rates);
    }

    [Fact]
    public void 물약으로_절반을_넘으면_내_도핑만_셈하고_노도핑의_까닭을_적는다()
    {
        // 1 - 3.8 × 0.15 = 0.43 은 막히고, 파란별과 VIP 를 켜면 방무 89.8 에 0.6124 다.
        var state = new CombatState(280, 85, 1320, 230, 400_000_000);
        var blocked = CellOf("카링", "easy", state);
        Assert.Equal((0, "방무 부족"), (blocked.Rows.Count, blocked.Lines.Single().Text));
        Assert.Equal("방무 부족", CellOf("카링", "easy", state, "seiram").Lines.Single().Text);

        var cell = CellOf("카링", "easy", state, "blue-star", "vip");
        Assert.Equal(["0.52배", "0.73배"], cell.Rates.Select(rate => rate.Text));
        Assert.Equal(["노도핑 방무 부족"], cell.Lines.Select(line => line.Text));
        Assert.Equal("내 도핑", cell.Rows.Single().Doping);
        Assert.True(cell.IsWorthTrying);
        Assert.Equal("갈림: 전투력은 되지만 실패할 수도 있습니다\n내 전투력 4억\n필요한 전투력 2.7억~3.3억 (내 도핑)\n"
            + "노도핑: 방어율 무시 86.9%부터 (지금\u00a085%). 지금은 데미지가 절반도 안 들어갑니다. 스킬에 붙은 방어율 무시는 빠져 있어 실제와 다를 수 있습니다", cell.Tip);
    }

    [Theory]
    [InlineData(86.84, true), InlineData(86.85, false)]
    public void 물약이_없으면_방무_부족의_경계는_그대로다(double ignore, bool isBlocked) =>
        Assert.Equal(isBlocked, CellOf("카링", "easy", new(280, ignore, 1320, 230, 100_000_000)).Rows.Count == 0);

    [Fact]
    public void 필요_전투력을_적지_않는_보스가_물약으로_풀리면_모자랄_때만_결과를_말한다()
    {
        // 1 - 3 × 0.3 = 0.1, 포스 1.5 → 0.15. 물약 뒤 1 - 3 × 0.204 = 0.388, 포스 1.5 → 0.582
        var weak = new CombatState(280, 70, 1320, 0, 1_000_000);
        Assert.Equal(["노도핑 방무 부족", "내 도핑 부족"], CellOf("루시드", "hard", weak, "blue-star", "vip").Lines.Select(line => line.Text));
        Assert.Equal(["어림 못 함"], CellOf("루시드", "hard", weak with { Power = 900_000_000 }, "blue-star", "vip").Lines.Select(line => line.Text));
    }

    [Theory]
    // 이전 HP 117.6조에서 공지 806 의 전체 감소율 28.5% 를 뺀 값.
    [InlineData("루시드", "hard", 84.08)]
    // 인벤 유저가 재서 어림한 범위의 가운데.
    [InlineData("벨로나", "hard", 13967)]
    public void 다시_확인해_고친_HP(string name, string difficulty, double expected) => Assert.Equal(expected, Table.Find(name, difficulty)!.Hp);
}
