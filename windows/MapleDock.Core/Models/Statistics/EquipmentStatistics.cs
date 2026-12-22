namespace MapleDock.Core.Models;

public sealed record StarforceRange(string Label, int Count);

public sealed record GradeCount(string Name, int Potential, int AdditionalPotential);

/// <summary>한 벌의 장비를 스타포스 구간과 잠재능력 등급으로 센 것.</summary>
/// <param name="Starforce">높은 구간부터. 스타포스를 올릴 수 없는 장비를 가려낼 수 없어 0성은 세지 않는다.</param>
/// <param name="Grades">높은 등급부터. 잠재능력이 없는 장비는 들어가지 않는다.</param>
public sealed record EquipmentStatistics(long TotalStarforce, IReadOnlyList<StarforceRange> Starforce, IReadOnlyList<GradeCount> Grades)
{
    private static readonly (string Label, int From, int Through)[] Ranges =
        [("22성 이상", 22, 99), ("18~21성", 18, 21), ("17성", 17, 17), ("10~16성", 10, 16), ("1~9성", 1, 9)];

    public static EquipmentStatistics From(IReadOnlyCollection<EquippedItem> items) => new(
        items.Sum(item => (long)item.Starforce),
        [.. Ranges.Select(range => new StarforceRange(
            range.Label, items.Count(item => item.Starforce >= range.From && item.Starforce <= range.Through)))],
        [.. new[] { "레전드리", "유니크", "에픽", "레어" }.Select(name => new GradeCount(
            name,
            items.Count(item => item.Potential?.Grade == name),
            items.Count(item => item.AdditionalPotential?.Grade == name)))]);
}
