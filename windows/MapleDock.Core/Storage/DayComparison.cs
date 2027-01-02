using MapleDock.Core.Models;

namespace MapleDock.Core.Storage;

/// <summary>두 날의 기록만 견준 것. 사이에 샀다가 되판 것은 나오지 않는다.</summary>
/// <param name="Gear">바뀐 장비. 적용하지 않은 프리셋의 것도 있다. 장비를 모르는 날이면 비고 <paramref name="Lacks"/> 에 적힌다.</param>
/// <param name="Gain">달라진 전투력. 견주지 못했거나 그대로면 null.</param>
/// <param name="Stats">달라진 스탯. 모두 그대로면 비어 있고, 견주지 못했으면 null.</param>
/// <param name="Lacks">기록이 없어 견주지 못한 것.</param>
public sealed record DayComparison(
    DailyRecord Before, DailyRecord After, IReadOnlyList<GearChange> Gear, IReadOnlyList<LevelChange> Symbols, IReadOnlyList<LevelChange> Hexa,
    PowerGain? Gain, IReadOnlyList<StatChange>? Stats, IReadOnlyList<DayLack> Lacks)
{
    /// <summary>처음에 견줄 앞의 날은 이만큼 전이다.</summary>
    private const int DefaultDays = 30;

    /// <summary>전투력과 스탯은 적용 중인 프리셋의 값이라, 프리셋이 다르거나 모르면 견주지 않는다.</summary>
    public bool IsSamePreset => Before.Preset is { } preset && After.Preset == preset;

    /// <summary>견준 것이 하나라도 있다.</summary>
    public bool ComparesAny => KnowsGear || KnowsPower || Stats is not null || Symbols.Count > 0 || Hexa.Count > 0;

    public bool KnowsPower => IsSamePreset && Before.CombatPower is not null && After.CombatPower is not null;

    private bool KnowsGear => !Lacks.Any(lack => lack.Part == DayPart.Gear);

    /// <summary>처음에 고를 두 날. 끝은 가장 최근 날이고, 시작은 그 30일 전이다. 그날이 없으면 그보다 가까운 가장 오래된 날이고, 그사이에 하나도 없으면 바로 앞의 기록이다.</summary>
    /// <param name="dates">기록이 있는 날. 최근 날부터.</param>
    /// <returns>견줄 두 날이 없으면 null.</returns>
    public static (GameDate Start, GameDate End)? DefaultDates(IReadOnlyList<GameDate> dates)
    {
        if (dates.Count < 2) return null;
        var near = dates.Skip(1).TakeWhile(date => date >= dates[0].AddDays(-DefaultDays)).ToList();
        return (near.Count > 0 ? near[^1] : dates[1], dates[0]);
    }

    /// <summary>늦은 날을 먼저 주어도 이른 날에서 늦은 날로 견준다.</summary>
    /// <param name="saved">이미 받은 심볼·HEXA 의 종류와 날짜.</param>
    internal static DayComparison Between(DayState one, DayState other, IReadOnlySet<(string Resource, GameDate Date)> saved)
    {
        var (before, after) = one.Record.Date <= other.Record.Date ? (one, other) : (other, one);
        var changes = DayChanges.Between(before, after);
        List<DayLack> lacks = [];
        var (old, current) = (PowerDetail.Missing(before.Record, saved), PowerDetail.Missing(after.Record, saved));
        Check(DayPart.Gear, before.Gear is null, after.Gear is null);
        Check(DayPart.Symbol, Lacks(before.Symbols, after.Symbols, old?.Symbols), Lacks(after.Symbols, before.Symbols, current?.Symbols));
        Check(DayPart.Hexa, Lacks(before.Hexa, after.Hexa, old?.Hexa), Lacks(after.Hexa, before.Hexa, current?.Hexa));
        Check(DayPart.HexaStat, Lacks(before.HexaStat, after.HexaStat, old?.HexaStat), Lacks(after.HexaStat, before.HexaStat, current?.HexaStat));
        var comparison = new DayComparison(before.Record, after.Record, changes.Gear, changes.Symbols, changes.Hexa, null, null, lacks);
        if (!comparison.IsSamePreset) return comparison;
        Check(DayPart.Power, before.Record.CombatPower is null, after.Record.CombatPower is null);
        Check(DayPart.Stat, before.Stats is null, after.Stats is null);
        return comparison with { Gain = PowerGain.Between(before, after, changes), Stats = StatText.Between(before.Stats, after.Stats) };

        void Check(DayPart part, bool isBefore, bool isAfter)
        {
            if (isBefore || isAfter) lacks.Add(new(part, isBefore, isAfter));
        }

        // 받았는데 두 날 모두 비어 왔으면 아직 없는 것이라 적지 않는다. 한쪽만 비면 없던 것인지 오지 않은 것인지 몰라 견주지 못한다.
        static bool Lacks(string? text, string? opposite, bool? isMissing) => text is null && (isMissing is true || opposite is not null);
    }
}

public enum DayPart
{
    Gear,
    Symbol,
    /// <summary>HEXA 코어.</summary>
    Hexa,
    HexaStat,
    Power,
    Stat,
}

/// <summary>견주지 못한 것 하나와, 그 기록이 없는 날.</summary>
public sealed record DayLack(DayPart Part, bool IsBefore, bool IsAfter);

public sealed partial class SnapshotStore
{
    /// <summary>저장된 두 날을 견준다. 서버를 부르지 않는다. 그사이 지워져 없는 날이면 null.</summary>
    public Task<DayComparison?> CompareDaysAsync(string ocid, GameDate one, GameDate other) => RunSummarized(Records, ocid, () =>
    {
        // 장비가 커서 두 날만 읽는다.
        List<DayState> days = [.. new[] { one, other }.SelectMany(date => DayStates(ocid, date, date))];
        return days is [var first, var second] ? DayComparison.Between(first, second, SavedDetails(ocid)) : null;
    });
}
