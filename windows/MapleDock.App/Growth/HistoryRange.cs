using MapleDock.Core.Models;

namespace MapleDock.App.Growth;

/// <summary>추이를 볼 기간.</summary>
public enum HistoryRange
{
    Month = 30,
    Quarter = 90,
    Year = 365,
    All = 0,
}

internal static class HistoryRangeExtensions
{
    public static IReadOnlyList<HistoryRange> AllRanges { get; } =
        [HistoryRange.Month, HistoryRange.Quarter, HistoryRange.Year, HistoryRange.All];

    public static string Title(this HistoryRange range) => range switch
    {
        HistoryRange.Month => "30일",
        HistoryRange.Quarter => "90일",
        HistoryRange.Year => "1년",
        HistoryRange.All => "전체",
        _ => "",
    };

    /// <summary>기간의 첫날. 조회할 수 있는 첫날보다 앞서지 않는다.</summary>
    public static GameDate FirstDay(this HistoryRange range, GameDate last, GameDate earliest)
    {
        if (range == HistoryRange.All) return earliest;
        var candidate = last.AddDays(1 - (int)range);
        return candidate > earliest ? candidate : earliest;
    }
}
