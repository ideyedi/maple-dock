using MapleDock.Core.Models;

namespace MapleDock.Core.Storage;

/// <summary>변화를 찾을 하루치 값.</summary>
/// <param name="Gear">장비를 모르는 날이면 null. 앞날과 같은 것을 알면 같은 목록을 넘긴다. 그러면 견주지 않는다.</param>
/// <param name="Symbols">심볼, HEXA 코어, HEXA 스탯의 레벨(<see cref="LevelText"/>). 받지 않은 날이면 null.</param>
internal sealed record DayState(DailyRecord Record, List<GearItem>? Gear, string? Symbols, string? Hexa, string? HexaStat);

/// <summary>하루의 기록과, 바로 앞 기록에서 달라진 것.</summary>
/// <param name="Previous">견준 앞 기록. 첫 기록이면 null. 빈 날이 있으면 전날이 아닐 수 있다.</param>
/// <param name="Symbols">레벨이 달라진 심볼. 두 날 모두 받아 둔 때만 안다.</param>
/// <param name="Hexa">레벨이 달라진 HEXA 코어와 HEXA 스탯. 두 날 모두 받아 둔 때만 안다.</param>
public sealed record DayLog(
    DailyRecord Record, DailyRecord? Previous, IReadOnlyList<GearChange> Gear,
    IReadOnlyList<LevelChange> Symbols, IReadOnlyList<LevelChange> Hexa)
{
    /// <summary>날짜순으로 받아 최근 날짜부터 돌려준다. 장비는 모르는 날을 건너뛰고 마지막으로 안 것과 견준다.</summary>
    internal static List<DayLog> From(IEnumerable<DayState> days)
    {
        var logs = new List<DayLog>();
        DayState? previous = null;
        List<GearItem>? worn = null;
        foreach (var day in days)
        {
            logs.Add(new DayLog(
                day.Record, previous?.Record,
                worn is null || day.Gear is null || ReferenceEquals(worn, day.Gear) ? [] : GearChange.Between(worn, day.Gear),
                [.. LevelText.Between(previous?.Symbols, day.Symbols)],
                [.. LevelText.Between(previous?.Hexa, day.Hexa), .. LevelText.Between(previous?.HexaStat, day.HexaStat)]));
            previous = day;
            worn = day.Gear ?? worn;
        }
        logs.Reverse();
        return logs;
    }
}
