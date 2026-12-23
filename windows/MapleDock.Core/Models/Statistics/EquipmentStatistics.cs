namespace MapleDock.Core.Models;

public sealed record StarforceRange(string Label, int Count);

public sealed record GradeCount(string Name, int Potential, int AdditionalPotential);

public sealed record OptionTotal(string Label, long Value, string Unit, long Delta);

/// <summary>한 벌의 장비를 스타포스 구간, 잠재능력 등급, 주요 옵션 총합으로 센 것.</summary>
public sealed record EquipmentStatistics(
    long TotalStarforce,
    IReadOnlyList<StarforceRange> Starforce,
    IReadOnlyList<GradeCount> Grades,
    IReadOnlyList<OptionTotal> OptionTotals)
{
    private static readonly (string Label, int From, int Through)[] Ranges =
        [("22성 이상", 22, 99), ("18~21성", 18, 21), ("17성", 17, 17), ("10~16성", 10, 16), ("1~9성", 1, 9)];

    private static readonly (ItemOption Key, string Label, string Unit)[] OptionKeys =
    [
        (ItemOption.Str, "STR", ""), (ItemOption.Dex, "DEX", ""), (ItemOption.Int, "INT", ""), (ItemOption.Luk, "LUK", ""),
        (ItemOption.AllStat, "올스탯", "%"), (ItemOption.AttackPower, "공격력", ""), (ItemOption.MagicPower, "마력", ""),
        (ItemOption.BossDamage, "보스 데미지", "%"), (ItemOption.IgnoreArmor, "방어율 무시", "%"), (ItemOption.Damage, "데미지", "%"),
    ];

    public static EquipmentStatistics From(
        IReadOnlyCollection<EquippedItem> items,
        IReadOnlyCollection<EquippedItem>? comparingWith = null) => new(
        items.Sum(item => (long)item.Starforce),
        [.. Ranges.Select(range => new StarforceRange(
            range.Label, items.Count(item => item.Starforce >= range.From && item.Starforce <= range.Through)))],
        [.. new[] { "레전드리", "유니크", "에픽", "레어" }.Select(name => new GradeCount(
            name,
            items.Count(item => item.Potential?.Grade == name),
            items.Count(item => item.AdditionalPotential?.Grade == name)))],
        [.. OptionKeys.Select(entry =>
        {
            var current = items.Sum(item => (long)item.Total[entry.Key]);
            var baseline = comparingWith?.Sum(item => (long)item.Total[entry.Key]) ?? current;
            return new OptionTotal(entry.Label, current, entry.Unit, current - baseline);
        }).Where(total => total.Value != 0 || total.Delta != 0)]);
}
