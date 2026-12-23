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

/// <summary>앞 기록보다 전투력이 달라진 하루.</summary>
/// <param name="Before">견준 앞 기록의 전투력.</param>
/// <param name="Causes">그날 바뀐 것 모두. 알 수 없으면 비어 있다.</param>
/// <param name="Gear">그날 적용 중이던 프리셋에서 바뀐 장비. 다른 프리셋의 변화는 전투력에 들어가지 않아 뺀다.</param>
public sealed record PowerGain(GameDate Date, long Change, long Before, IReadOnlyList<PowerCause> Causes, IReadOnlyList<GearChange> Gear)
{
    public double Percent => Before == 0 ? 0 : 100.0 * Change / Before;

    public PowerCause Cause => Causes switch
    {
        [] => PowerCause.Other,
        [var only] => only,
        _ => PowerCause.Mixed,
    };

    /// <summary>
    /// 전투력은 적용 중인 프리셋 기준이라, 프리셋을 바꾼 날은 장비를 바꾸지 않아도 크게 달라진다.
    /// 그런 날과 값이 비어 온 날은 세지 않는다.
    /// </summary>
    internal static bool IsComparable(DailyRecord before, DailyRecord after) =>
        before.CombatPower is { } old && after.CombatPower is { } current && before.Preset == after.Preset && old != current;

    /// <summary>견줄 수 없으면 null.</summary>
    public static PowerGain? From(DayLog log)
    {
        if (log.Previous is not { } previous || !IsComparable(previous, log.Record)) return null;
        List<GearChange> applied = [.. log.Gear.Where(change => log.Record.Preset is not { } preset || change.Presets.Contains(preset))];
        List<PowerCause> causes = [];
        if (applied.Count > 0) causes.Add(PowerCause.Gear);
        if (log.Record.Level > previous.Level) causes.Add(PowerCause.Level);
        if (log.Symbols.Count > 0) causes.Add(PowerCause.Symbol);
        if (log.Hexa.Count > 0) causes.Add(PowerCause.Hexa);
        var before = previous.CombatPower!.Value;
        return new PowerGain(log.Record.Date, log.Record.CombatPower!.Value - before, before, causes, applied);
    }

    /// <summary>
    /// 두 날 모두 전투력이 있는데 적용 프리셋이 달라 견주지 않은 날. 합계에서 빠진 까닭을 알릴 때 쓴다.
    /// 프리셋 번호가 비어 온 날은 바뀌었는지 알 수 없으므로 여기 넣지 않는다.
    /// </summary>
    public static bool IsPresetSwitch(DayLog log) =>
        log.Previous is { CombatPower: not null, Preset: { } before }
        && log.Record is { CombatPower: not null, Preset: { } after }
        && before != after;
}

/// <summary>한 원인으로 묶인 날들의 변화.</summary>
public sealed record PowerShare(PowerCause Cause, long Change, int Days);

/// <summary>기록이 있는 기간의 전투력 변화를 원인별로 모은 것.</summary>
/// <param name="Total">견줄 수 있는 날의 변화를 모두 더한 값. 프리셋을 바꾼 날은 빠지므로 처음과 끝의 차이와 다를 수 있다.</param>
/// <param name="Shares">해당하는 날이 있는 원인만, <see cref="PowerCause"/> 차례로.</param>
/// <param name="Largest">가장 크게 오른 날부터.</param>
public sealed record PowerGainSummary(long Total, IReadOnlyList<PowerShare> Shares, IReadOnlyList<PowerGain> Largest)
{
    public static PowerGainSummary From(IEnumerable<DayLog> logs, int largest = 3)
    {
        List<PowerGain> gains = [.. logs.Select(PowerGain.From).OfType<PowerGain>()];
        return new PowerGainSummary(
            gains.Sum(gain => gain.Change),
            [.. gains.GroupBy(gain => gain.Cause).OrderBy(group => group.Key).Select(group => new PowerShare(group.Key, group.Sum(gain => gain.Change), group.Count()))],
            [.. gains.Where(gain => gain.Change > 0).OrderByDescending(gain => gain.Change).ThenByDescending(gain => gain.Date).Take(largest)]);
    }
}
