using MapleDock.Core.Models;

namespace MapleDock.Core.Storage;

/// <summary>변화를 찾을 하루치 값.</summary>
/// <param name="Gear">장비를 모르는 날이면 null. 마지막으로 안 장비를 이어 쓴다. 앞날과 같은 것을 알면 같은 목록을 넘긴다. 그러면 견주지 않는다.</param>
/// <param name="Symbols">심볼, HEXA 코어, HEXA 스탯의 레벨(<see cref="LevelText"/>). 받지 않은 날이면 null.</param>
/// <param name="Stats">스탯의 값(<see cref="StatText"/>). 모르면 null.</param>
internal sealed record DayState(DailyRecord Record, List<GearItem>? Gear, string? Symbols, string? Hexa, string? HexaStat, string? Stats = null);

/// <summary>두 날 사이에 달라진 것.</summary>
/// <param name="Symbols">레벨이 달라진 심볼. 두 날 모두 받아 둔 때만 안다.</param>
/// <param name="Hexa">레벨이 달라진 HEXA 코어와 HEXA 스탯. 두 날 모두 받아 둔 때만 안다.</param>
internal sealed record DayChanges(IReadOnlyList<GearChange> Gear, IReadOnlyList<LevelChange> Symbols, IReadOnlyList<LevelChange> Hexa)
{
    public static DayChanges Between(DayState? before, DayState after) => new(
        before?.Gear is not { } old || after.Gear is not { } current || ReferenceEquals(old, current) ? [] : GearChange.Between(old, current),
        [.. LevelText.Between(before?.Symbols, after.Symbols)],
        [.. LevelText.Between(before?.Hexa, after.Hexa), .. LevelText.Between(before?.HexaStat, after.HexaStat)]);
}

/// <summary>하루의 기록과 앞 기록에서 달라진 것.</summary>
/// <param name="Previous">바로 앞 기록. 첫 기록이면 null. 빈 날이 있으면 전날이 아닐 수 있다.</param>
/// <param name="Gear">바로 앞 기록에서 바뀐 장비. 적용하지 않은 프리셋의 것도 있다.</param>
/// <param name="Symbols">바로 앞 기록에서 레벨이 달라진 심볼. 두 날 모두 받아 둔 때만 안다.</param>
/// <param name="Hexa">바로 앞 기록에서 레벨이 달라진 HEXA 코어와 HEXA 스탯. 두 날 모두 받아 둔 때만 안다.</param>
/// <param name="PowerSince">전투력을 견준, 같은 프리셋의 앞 기록. 없거나 이날의 전투력·프리셋을 모르면 null.</param>
/// <param name="Gain">그 기록보다 달라진 전투력. 그대로면 null.</param>
/// <param name="MissesDetail">전투력을 견준 두 날 가운데 심볼·HEXA 를 받지 않은 날이 있어 까닭을 다 알지 못한다.</param>
public sealed record DayLog(
    DailyRecord Record, DailyRecord? Previous, IReadOnlyList<GearChange> Gear,
    IReadOnlyList<LevelChange> Symbols, IReadOnlyList<LevelChange> Hexa, GameDate? PowerSince, PowerGain? Gain, bool MissesDetail)
{
    /// <summary>다른 프리셋을 쓰다 돌아온 날처럼, 전투력을 바로 앞이 아닌 기록과 견주었다.</summary>
    public bool SkipsForPower => PowerSince is { } since && since != Previous?.Date;

    /// <summary>날짜순으로 받아 최근 날짜부터 돌려준다.</summary>
    /// <param name="saved">이미 받은 심볼·HEXA 의 종류와 날짜. 받았는데 비어 온 것과 받지 않은 것은 <see cref="DayState"/> 로 가를 수 없다.</param>
    internal static List<DayLog> From(IEnumerable<DayState> days, IReadOnlySet<(string Resource, GameDate Date)> saved)
    {
        var logs = new List<DayLog>();
        // 프리셋마다 전투력을 아는 마지막 날. 전투력은 적용 중인 프리셋의 값이라 같은 프리셋끼리만 견준다.
        var applied = new Dictionary<int, DayState>();
        DayState? previous = null;
        foreach (var state in days)
        {
            var day = state with { Gear = state.Gear ?? previous?.Gear };
            var changes = DayChanges.Between(previous, day);
            DayState? since = null;
            if (day.Record is { CombatPower: not null, Preset: { } preset })
            {
                since = applied.GetValueOrDefault(preset);
                applied[preset] = day;
            }
            logs.Add(new DayLog(
                day.Record, previous?.Record, changes.Gear, changes.Symbols, changes.Hexa, since?.Record.Date,
                since is null ? null : PowerGain.Between(since, day, ReferenceEquals(since, previous) ? changes : DayChanges.Between(since, day)),
                since is not null && (PowerDetail.Missing(since.Record, saved) is not null || PowerDetail.Missing(day.Record, saved) is not null)));
            previous = day;
        }
        logs.Reverse();
        return logs;
    }

    /// <summary>
    /// 프리셋 하나만 볼 때의 날들. 그 프리셋을 적용한 날과, 적용하지 않았어도 그 프리셋의 장비가 바뀐 날이 남는다.
    /// 적용하지 않은 날의 전투력은 다른 프리셋의 것이라 비운다.
    /// </summary>
    public static IReadOnlyList<DayLog> ForPreset(IReadOnlyList<DayLog> logs, int? preset)
    {
        if (preset is not { } number) return logs;
        var shown = new List<DayLog>();
        foreach (var log in logs)
        {
            List<GearChange> gear = [.. log.Gear.Where(change => change.Presets.Contains(number))];
            if (log.Record.Preset == number) shown.Add(log with { Gear = gear });
            else if (gear.Count > 0) shown.Add(log with { Record = log.Record with { CombatPower = null }, Gear = gear, Symbols = [], Hexa = [], PowerSince = null, Gain = null, MissesDetail = false });
        }
        return shown;
    }
}
