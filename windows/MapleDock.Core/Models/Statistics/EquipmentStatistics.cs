using System.Globalization;

namespace MapleDock.Core.Models;

public sealed record StarforceRange(string Label, int Count);

public sealed record GradeCount(string Name, int Potential, int AdditionalPotential);

public sealed record OptionTotal(string Label, decimal Value, string Unit, decimal Delta)
{
    /// <summary>재사용 대기시간처럼 줄어야 좋은 것.</summary>
    public bool IsBetterLower { get; init; }

    public bool IsGain => IsBetterLower ? Delta < 0 : Delta > 0;

    public string ValueText => Signed(Value);

    /// <summary>견준 것과 같으면 빈 글자.</summary>
    public string DeltaText => Delta == 0 ? "" : $"({Signed(Delta)})";

    private string Signed(decimal value) => value.ToString("+0.#;-0.#;+0", CultureInfo.InvariantCulture) + Unit;
}

/// <summary>한 벌의 장비를 스타포스 구간, 잠재능력 등급, 주요 옵션 총합으로 센 것.</summary>
public sealed record EquipmentStatistics(
    long TotalStarforce,
    IReadOnlyList<StarforceRange> Starforce,
    IReadOnlyList<GradeCount> Grades,
    IReadOnlyList<OptionTotal> OptionTotals)
{
    /// <summary>응답의 총옵션에는 잠재능력, 에디셔널, 소울이 들어 있지 않다.</summary>
    public const string OptionsTitle = "주요 옵션 합계", OptionsNote = "잠재능력 제외";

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
            var current = Total(items, entry.Key);
            var baseline = comparingWith is null ? current : Total(comparingWith, entry.Key);
            return new OptionTotal(entry.Label, current, entry.Unit, current - baseline);
        }).Where(total => total.Value != 0 || total.Delta != 0)]);

    private static decimal Total(IReadOnlyCollection<EquippedItem> items, ItemOption key) =>
        key == ItemOption.IgnoreArmor ? IgnoredArmor(items.Select(item => (decimal)item.Total[key])) : items.Sum(item => (decimal)item.Total[key]);

    /// <summary>방어율 무시는 더하지 않고 남은 방어율에 차례로 곱한다. 증감이 보이는 값의 차이와 맞게 여기서 반올림한다.</summary>
    internal static decimal IgnoredArmor(IEnumerable<decimal> values) =>
        Math.Round(100 - values.Aggregate(100m, (left, value) => left * (1 - Math.Clamp(value, 0, 100) / 100m)), 1, MidpointRounding.AwayFromZero);
}
