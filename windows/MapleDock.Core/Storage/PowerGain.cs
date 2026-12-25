using MapleDock.Core.Models;

namespace MapleDock.Core.Storage;

/// <summary>전투력이 달라진 날에 함께 바뀐 것.</summary>
public enum PowerCause
{
    /// <summary>적용 중인 프리셋의 장비가 바뀌었다.</summary>
    Gear,
    /// <summary>레벨이 올랐다.</summary>
    Level,
    Symbol,
    /// <summary>HEXA 코어나 HEXA 스탯.</summary>
    Hexa,
    /// <summary>위의 것이 둘 이상 바뀌었다. 어느 것의 몫인지 가를 수 없다.</summary>
    Mixed,
    /// <summary>기록으로는 알 수 없다. 유니온, 어빌리티, 스킬 같은 것이다.</summary>
    Other,
}

/// <summary>같은 프리셋의 앞 기록보다 전투력이 달라진 하루.</summary>
/// <param name="Before">견준 앞 기록의 전투력.</param>
/// <param name="Causes">그 사이에 바뀐 것 모두. 알 수 없으면 비어 있다.</param>
/// <param name="Gear">그 사이에 이 프리셋에서 바뀐 장비. 다른 프리셋의 변화는 전투력에 들어가지 않아 뺀다.</param>
/// <param name="Stats">그 사이에 달라진 스탯. 두 날 가운데 모르는 날이 있으면 null. 조회할 때의 버프가 섞일 수 있어 까닭으로는 세지 않는다.</param>
public sealed record PowerGain(
    GameDate Date, int Preset, long Change, long Before, IReadOnlyList<PowerCause> Causes,
    IReadOnlyList<GearChange> Gear, IReadOnlyList<LevelChange> Symbols, IReadOnlyList<LevelChange> Hexa, IReadOnlyList<StatChange>? Stats)
{
    public double Percent => Before == 0 ? 0 : 100.0 * Change / Before;

    public PowerCause Cause => Causes switch
    {
        [] => PowerCause.Other,
        [var only] => only,
        _ => PowerCause.Mixed,
    };

    /// <summary>
    /// 전투력은 적용 중인 프리셋 기준이라, 프리셋이 다르면 장비를 바꾸지 않아도 크게 다르다.
    /// 프리셋이 다르거나 번호를 모르는 날, 값이 비어 온 날은 견주지 않는다.
    /// </summary>
    internal static bool IsComparable(DailyRecord before, DailyRecord after) =>
        before is { CombatPower: { } old, Preset: { } preset } && after.CombatPower is { } current && after.Preset == preset && old != current;

    /// <summary>견줄 수 없거나 그대로면 null.</summary>
    internal static PowerGain? Between(DayState old, DayState current, DayChanges changes)
    {
        var (before, after) = (old.Record, current.Record);
        if (!IsComparable(before, after)) return null;
        var preset = after.Preset!.Value;
        List<GearChange> applied = [.. changes.Gear.Where(change => change.Presets.Contains(preset))];
        List<PowerCause> causes = [];
        if (applied.Count > 0) causes.Add(PowerCause.Gear);
        if (after.Level > before.Level) causes.Add(PowerCause.Level);
        if (changes.Symbols.Count > 0) causes.Add(PowerCause.Symbol);
        if (changes.Hexa.Count > 0) causes.Add(PowerCause.Hexa);
        var power = before.CombatPower!.Value;
        return new PowerGain(
            after.Date, preset, after.CombatPower!.Value - power, power, causes, applied, changes.Symbols, changes.Hexa, StatText.Between(old.Stats, current.Stats));
    }
}

/// <summary>한 원인으로 묶인 날들의 변화.</summary>
public sealed record PowerShare(PowerCause Cause, long Change, int Days);

/// <summary>기록이 있는 기간의 전투력 변화를 원인별로 모은 것.</summary>
/// <param name="Total">변화를 모두 더한 값. 한 프리셋의 날만 넘기면 그 프리셋의 처음과 끝의 차이와 같다.</param>
/// <param name="Shares">해당하는 날이 있는 원인만, <see cref="PowerCause"/> 차례로.</param>
/// <param name="Largest">가장 크게 오른 날부터.</param>
public sealed record PowerGainSummary(long Total, IReadOnlyList<PowerShare> Shares, IReadOnlyList<PowerGain> Largest)
{
    public static PowerGainSummary From(IEnumerable<DayLog> logs, int largest = 3)
    {
        List<PowerGain> gains = [.. logs.Select(log => log.Gain).OfType<PowerGain>()];
        return new PowerGainSummary(
            gains.Sum(gain => gain.Change),
            [.. gains.GroupBy(gain => gain.Cause).OrderBy(group => group.Key).Select(group => new PowerShare(group.Key, group.Sum(gain => gain.Change), group.Count()))],
            [.. gains.Where(gain => gain.Change > 0).OrderByDescending(gain => gain.Change).ThenByDescending(gain => gain.Date).Take(largest)]);
    }
}
