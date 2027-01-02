using System.Globalization;
using MapleDock.Core.Models;

namespace MapleDock.Core.Bosses;

/// <summary>도핑을 어디까지 했는가.</summary>
public enum DopingKind
{
    None,
    /// <summary>세이람의 영약, 익스트림 레드·블루, 반짝이는 빨간별.</summary>
    Cheap,
    /// <summary>다른 사이트의 컷이 바탕으로 삼는 것. 견주어 보라고 함께 보인다.</summary>
    Full,
}

/// <summary>보스에게 들어가는 데미지를 정하는 값. 조회한 시점의 스탯창에서 읽는다.</summary>
/// <param name="IgnoreDefence">방어율 무시(%).</param>
/// <param name="Power">전투력. 조회한 순간의 버프에 흔들리지 않는다.</param>
public sealed record CombatState(int Level, double IgnoreDefence, int Arcane, int Authentic, long Power)
{
    /// <summary>물약을 하나씩 셈할 때만 쓴다. 읽지 못했으면 null 이고 물약을 고를 수 없다.</summary>
    public DamageStats? Damage { get; init; }

    /// <summary>고른 물약의 방어율 무시까지 넣은 것.</summary>
    internal CombatState With(IEnumerable<Potion> potions) => this with { IgnoreDefence = Potion.IgnoreWith(potions, IgnoreDefence) };

    /// <summary>하나라도 읽지 못하면 null. 모르는 스탯을 0 으로 보고 계산하지 않는다.</summary>
    /// <param name="gear">받아 둔 장비. 공격력% 를 읽는 데만 쓴다.</param>
    public static CombatState? From(CharacterBasic? basic, CharacterStat? stat, ItemEquipment? gear = null) =>
        basic is not null && stat is { CombatPower: > 0 and var power }
        && Number(stat["방어율 무시"]) is { } ignore && Number(stat["아케인포스"]) is { } arcane && Number(stat["어센틱포스"]) is { } authentic
            ? new CombatState(basic.Level, ignore, (int)arcane, (int)authentic, power) { Damage = DamageOf(stat, gear) }
            : null;

    internal static DamageStats? DamageOf(CharacterStat stat, ItemEquipment? gear) =>
        Number(stat["공격력"]) is { } attack && Number(stat["마력"]) is { } magic && Math.Max(attack, magic) is > 0 and var used
        && Number(stat["데미지"]) is { } damage && Number(stat["보스 몬스터 데미지"]) is { } boss && Number(stat["크리티컬 데미지"]) is { } critical
            ? new DamageStats(used, damage + boss, critical, GearAttackPercent.Read(gear, isMagic: magic > attack))
            : null;

    internal static double? Number(string? text) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) ? number : null;
}

/// <summary>데미지가 절반도 들어가지 않는 까닭.</summary>
public enum BossLack
{
    /// <summary>레벨이 40 이상 낮으면 하나도 들어가지 않는다.</summary>
    Level,
    IgnoreDefence,
    Force,
}

public enum BossVerdict
{
    Ample,
    /// <summary>필요 전투력은 되지만 실패도 하는 만큼이다.</summary>
    Varies,
    /// <summary>필요 전투력에 모자라지만 이만큼 모자라고도 잡은 기록이 있다.</summary>
    Tight,
    Short,
}

/// <summary>보스에게 들어가는 데미지의 배율. 셋을 곱한다. 1 이면 그대로 들어간다.</summary>
public sealed record BossRate(double Level, double Defence, double Force)
{
    public double Total => Level * Defence * Force;
}

/// <summary>제한 시간에 혼자 잡는 데 필요한 전투력의 범위와, 지금 전투력과 견준 결과.</summary>
/// <param name="Low">클리어를 올린 사람들만 놓고 맞춘 값.</param>
/// <param name="High">실패한 기록까지 넣어 맞춘 값.</param>
/// <remarks>
/// 2026-06-18 패치 뒤의 솔로 클리어 77건과 실패 16건에 맞췄다. 시간을 맞히는 식이 아니라 필요 전투력을 어림하는 식이다.
/// 근거와 다른 사이트와의 비교는 docs/design.md 의 "보스컷"에 있다.
/// </remarks>
public sealed record BossCut(long Low, long High, BossVerdict Verdict)
{
    /// <summary>방어율이나 포스로 이보다 많이 깎이면 스탯창에 없는 방어율 무시가 결과를 몇 배로 흔들어, 컷을 셈하지 않는다.</summary>
    public const double LeastLanded = 0.5;

    // 시간(분) = e^Scale × (들어가는 데미지로 늘려 잡은 HP, 조) ÷ 6000 ÷ 도핑 ÷ (전투력 ÷ 6000만)^Growth
    private static readonly (double Scale, double Growth) Clears = (6.8537, 1.1648);
    private static readonly (double Scale, double Growth) WithFailures = (7.1045, 1.1646);

    // 맞춘 실패 16건과 나중에 모은 실패 15건은 모두 이보다 길게 나왔다. 식에 기록이 없는 낮은 보스는 맞지 않아 Caution 으로 따로 둔다.
    private const double AmpleMinutes = 7;
    // 한 사람씩 빼고 맞춰도 그 사람의 클리어(77건)가, 또 나중에 모은 클리어 26건이 이보다 길게 나온 적이 없다.
    private const double ShortMinutes = 35;

    /// <summary>도핑으로 늘어나는 데미지. 20분 평균이고, 전투력(만)이 높을수록 덜 늘어난다.</summary>
    private static readonly (double Power, double Cheap, double Full)[] Gains =
        [(1000, 1.19, 1.57), (3000, 1.15, 1.41), (6000, 1.13, 1.34), (15000, 1.11, 1.29), (30000, 1.11, 1.28)];

    /// <summary>방어율이나 포스가 크게 모자라면 null.</summary>
    public static BossCut? Make(Boss boss, CombatState state, DopingKind doping, int limit) =>
        Make(boss, state, power => Gain(doping, power), limit);

    /// <summary>고른 물약으로 셈한다. 방어율이나 포스가 크게 모자란지도 물약의 방어율 무시까지 넣고 본다.</summary>
    /// <param name="state"><see cref="CombatState.Damage"/> 가 있어야 한다.</param>
    public static BossCut? Make(Boss boss, CombatState state, IReadOnlyCollection<Potion> potions, int limit)
    {
        var share = Share(potions, state.Damage!, limit);
        return Make(boss, state.With(potions), power => Gain(share, power), limit);
    }

    private static BossCut? Make(Boss boss, CombatState state, Func<double, double> gain, int limit)
    {
        if (Lacking(boss, state) is not null) return null;
        var load = boss.Pace * boss.Hp / Landed(boss, state);
        var minutes = Minutes(load, state.Power / 10_000d, gain, Clears);
        var ample = boss.Caution == BossCaution.None ? AmpleMinutes : limit / 6d;
        return new BossCut(
            Required(load, limit, gain, Clears),
            Required(load, limit, gain, WithFailures),
            minutes <= ample ? BossVerdict.Ample : minutes <= limit ? BossVerdict.Varies : minutes <= ShortMinutes ? BossVerdict.Tight : BossVerdict.Short);
    }

    /// <summary>데미지를 절반도 넣지 못하게 하는 것. 없으면 null.</summary>
    public static BossLack? Lacking(Boss boss, CombatState state)
    {
        foreach (var phase in boss.Phases)
        {
            var rate = Rate(boss.Force, phase, state);
            if (rate.Level <= 0) return BossLack.Level;
            if (rate.Defence * rate.Force < LeastLanded) return rate.Force < rate.Defence ? BossLack.Force : BossLack.IgnoreDefence;
        }
        return null;
    }

    /// <summary>방어율 무시(%)가 얼마부터면 데미지가 절반 넘게 들어가는가. 소수 한 자리로 올려, 그 값이면 정말 모자라지 않다. 100% 로도 안 되면 null.</summary>
    internal static double? IgnoreNeeded(Boss boss, CombatState state)
    {
        if (Lacking(boss, state with { IgnoreDefence = 100 }) is not null) return null;
        // LeastLanded = (1 - 방어율 × (1 - 방무)) × 포스 배율 을 방무로 푼다.
        var needed = boss.Phases.Max(phase => phase.Defence <= 0 ? 0 : 100 - (1 - LeastLanded / ForceFactor(boss.Force, phase, state)) * 10_000 / phase.Defence);
        for (var tenths = (int)Math.Floor(Math.Max(0, needed) * 10); tenths < 1000; tenths++)
        {
            if (Lacking(boss, state with { IgnoreDefence = tenths / 10d }) is null) return tenths / 10d;
        }
        return 100;
    }

    /// <summary>물약 없이 배율 1 로 들어갈 때의 초당 데미지. 1조를 깎는 데 걸리는 시간을 뒤집은 것이라 전투 내내의 평균이다.</summary>
    public static (double Low, double High) DamagePerSecond(long power)
    {
        return (Of(WithFailures), Of(Clears));

        double Of((double Scale, double Growth) fit) => 1e12 / 60 / Minutes(1, power / 10_000d, _ => 1, fit);
    }

    /// <summary>전투력이 from 에서 to 로 달라지면 데미지가 몇 배가 되는가.</summary>
    internal static double Growth(long from, long to) => Math.Pow((double)to / from, Clears.Growth);

    private static double Minutes(double load, double power, Func<double, double> gain, (double Scale, double Growth) fit) =>
        Math.Exp(fit.Scale) * load / 6000 / gain(power) / Math.Pow(power / 6000, fit.Growth);

    /// <summary>도핑의 효과가 전투력에 따라 조금씩 달라 되풀이해 맞춘다. 돌려준 값이면 제한 시간 안이 되게 올린다.</summary>
    private static long Required(double load, int limit, Func<double, double> gain, (double Scale, double Growth) fit)
    {
        var power = 6000d;
        for (var round = 0; round < 30; round++) power = 6000 * Math.Pow(Math.Exp(fit.Scale) * load / 6000 / gain(power) / limit, 1 / fit.Growth);
        return (long)Math.Ceiling(power * 10_000);
    }

    /// <summary>
    /// 고른 물약의 효과가 흙도핑의 몇 배인가(로그). 흙도핑 값에 맞춰, 흙도핑만 켜면 흙도핑과 똑같이 나온다.
    /// 전투력이 오를수록 효과가 주는 것도 흙도핑을 따른다.
    /// </summary>
    internal static double Share(IReadOnlyCollection<Potion> potions, DamageStats stats, int limit) =>
        Math.Log(Potion.Gain(potions, stats, limit)) / Math.Log(Potion.Gain(Potion.Of(Potion.Cheap), stats, limit));

    /// <summary>방어율 무시를 뺀 물약의 효과.</summary>
    /// <param name="power">전투력(만).</param>
    internal static double Gain(double share, double power) => Math.Pow(Gain(DopingKind.Cheap, power), share);

    /// <param name="power">전투력(만).</param>
    internal static double Gain(DopingKind doping, double power)
    {
        if (doping == DopingKind.None) return 1;
        var next = Array.FindIndex(Gains, gain => power < gain.Power);
        if (next == 0) return Of(Gains[0]);
        if (next < 0) return Of(Gains[^1]);
        var (from, to) = (Gains[next - 1], Gains[next]);
        return double.Lerp(Of(from), Of(to), Math.Log(power / from.Power) / Math.Log(to.Power / from.Power));

        double Of((double Power, double Cheap, double Full) gain) => doping == DopingKind.Cheap ? gain.Cheap : gain.Full;
    }

    /// <summary>모든 페이즈를 합친 배율. 페이즈마다 걸리는 시간을 더하므로 HP 로 무게를 둔 조화평균이고, 필요 전투력을 셈할 때 쓰는 값이다.</summary>
    public static double Landed(Boss boss, CombatState state) => boss.Hp / boss.Phases.Sum(phase => phase.Hp / Rate(boss.Force, phase, state).Total);

    public static BossRate Rate(BossForce force, BossPhase phase, CombatState state) =>
        new(LevelFactor(state.Level, phase.Level), DefenceFactor(phase.Defence, state.IgnoreDefence), ForceFactor(force, phase, state));

    /// <summary>방어율(%)과 방어율 무시(%).</summary>
    internal static double DefenceFactor(double defence, double ignored) => Math.Max(0, 1 - defence / 100 * (1 - ignored / 100));

    private static double ForceFactor(BossForce force, BossPhase phase, CombatState state) => force switch
    {
        BossForce.Arcane => ArcaneFactor(state.Arcane, phase.Force),
        BossForce.Authentic => AuthenticFactor(state.Authentic, phase.Force),
        _ => 1,
    };

    /// <summary>넥슨 게임 가이드 377 의 표를 식으로 옮겼다. 레벨 300 부터는 보정이 없다(2026-12-17 업데이트).</summary>
    internal static double LevelFactor(int level, int bossLevel)
    {
        if (bossLevel >= 300) return 1;
        var gap = level - bossLevel;
        return (1 + Math.Clamp(10 + 2 * gap, 0, 20) / 100d) * Math.Max(0, 1 - 0.025 * Math.Max(0, -gap));
    }

    /// <summary>넥슨 게임 가이드 396. 요구치의 몇 % 인지로 계단을 이룬다.</summary>
    internal static double ArcaneFactor(int owned, int required) => (required == 0 ? 150 : owned * 100L / required) switch
    {
        < 10 => 0.1,
        < 30 => 0.3,
        < 50 => 0.6,
        < 70 => 0.7,
        < 100 => 0.8,
        < 110 => 1,
        < 130 => 1.1,
        < 150 => 1.3,
        _ => 1.5,
    };

    /// <summary>넥슨 게임 가이드 396. 모자라면 1 마다 1%, 넘치면 2 마다 1% 바뀐다.</summary>
    internal static double AuthenticFactor(int owned, int required)
    {
        var gap = owned - required;
        return Math.Clamp(gap < 0 ? 100 + gap : 100 + gap / 2d, 5, 125) / 100;
    }
}
