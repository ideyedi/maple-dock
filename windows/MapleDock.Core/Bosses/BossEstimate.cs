using System.Globalization;
using MapleDock.Core.Models;

namespace MapleDock.Core.Bosses;

/// <summary>도핑을 어디까지 했는가. 이름이 저장되므로 바꾸지 않는다.</summary>
public enum DopingKind
{
    None,
    Cheap,
}

/// <summary>보스에게 들어가는 데미지를 정하는 값. 조회한 시점의 스탯창에서 읽는다.</summary>
/// <param name="IgnoreDefence">방어율 무시(%).</param>
/// <param name="Power">전투력. 버프에 흔들리지 않아 그 뒤에 얼마나 강해졌는지를 이것으로 잰다.</param>
public sealed record CombatState(int Level, double IgnoreDefence, int Arcane, int Authentic, long Power)
{
    /// <summary>하나라도 읽지 못하면 null. 모르는 스탯을 0 으로 보고 계산하지 않는다.</summary>
    public static CombatState? From(CharacterBasic? basic, CharacterStat? stat) =>
        basic is not null && stat is { CombatPower: > 0 and var power }
        && Number(stat["방어율 무시"]) is { } ignore && Number(stat["아케인포스"]) is { } arcane && Number(stat["어센틱포스"]) is { } authentic
            ? new CombatState(basic.Level, ignore, (int)arcane, (int)authentic, power)
            : null;

    private static double? Number(string? text) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) ? number : null;
}

/// <summary>혼자 잡아 본 보스와 걸린 시간, 그리고 적을 때의 스탯.</summary>
/// <param name="StatFetchedAt">그 스탯을 조회한 시각.</param>
public sealed record BossReference(DopingKind Doping, string Name, string Difficulty, double Minutes, CombatState State, DateTimeOffset StatFetchedAt);

public enum BossVerdict
{
    /// <summary>넉넉히 잡아도 제한 시간 안이다.</summary>
    Likely,
    /// <summary>어림의 폭 안에 제한 시간이 걸친다.</summary>
    Tight,
    Unlikely,
}

/// <summary>혼자 잡는 데 걸릴 시간의 어림.</summary>
public sealed record BossEstimate(double Minutes, BossVerdict Verdict)
{
    /// <summary>
    /// 어림의 폭. 한 사람이 혼자 잡은 기록 셋을 HP 로만 견주었을 때 1.5배까지 벌어졌다. 기준이 그 어느 끝일지 모르므로 위아래로 모두 둔다.
    /// 패턴과 이동 시간은 보스마다 달라 이보다 더 어긋날 수 있다.
    /// </summary>
    public const double Spread = 1.5;

    /// <summary>이보다 짧은 기록은 극딜 한 번에 끝난 것이라, 오래 싸우는 보스는 실제보다 짧게 나온다.</summary>
    public const double ShortClear = 3;

    public double Low => Minutes / Spread;
    public double High => Minutes * Spread;

    /// <summary>같은 캐릭터의 기록과 견주므로 직업, 스킬, 도핑은 서로 지워진다. 데미지가 들어가지 않으면 null.</summary>
    public static BossEstimate? Make(Boss boss, CombatState now, BossReference reference, BossTable table)
    {
        if (table.Find(reference.Name, reference.Difficulty) is not { } beaten) return null;
        var (load, beatenLoad) = (Load(boss, now), Load(beaten, reference.State));
        if (!double.IsFinite(load) || !double.IsFinite(beatenLoad)) return null;
        var minutes = reference.Minutes * (load / beatenLoad) * ((double)reference.State.Power / now.Power);
        var verdict = minutes * Spread <= table.Minutes ? BossVerdict.Likely : minutes / Spread <= table.Minutes ? BossVerdict.Tight : BossVerdict.Unlikely;
        // 실제보다 짧게 나올 까닭이 있으면 넉넉하다고 하지 않는다. 이미 잡은 보스와, 여섯 배가 걸려도 제한 시간 안인 보스는 그대로 둔다.
        if (verdict == BossVerdict.Likely && boss != beaten && minutes * 6 > table.Minutes && (boss.Note is not null || reference.Minutes < ShortClear)) verdict = BossVerdict.Tight;
        return new BossEstimate(minutes, verdict);
    }

    /// <summary>모든 페이즈에 데미지가 들어가는지.</summary>
    public static bool Lands(Boss boss, CombatState state) => double.IsFinite(Load(boss, state));

    /// <summary>방어율·포스·레벨로 깎이는 만큼 늘려 잡은 HP. 데미지가 들어가지 않는 페이즈가 있으면 무한대다.</summary>
    private static double Load(Boss boss, CombatState state) => boss.Phases.Sum(phase => phase.Hp / Landed(boss.Force, phase, state));

    /// <summary>데미지가 들어가는 비율. 1 이면 그대로 들어간다.</summary>
    public static double Landed(BossForce force, BossPhase phase, CombatState state) =>
        LevelFactor(state.Level, phase.Level)
        * Math.Max(0, 1 - phase.Defence / 100d * (1 - state.IgnoreDefence / 100))
        * force switch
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
