using System.Globalization;
using MapleDock.Core.Models;

namespace MapleDock.Web;

/// <summary>개요에 보일 스탯. 고른 스탯과 표기는 데스크톱의 개요와 같다.</summary>
internal static class StatText
{
    // 이름은 응답의 스탯 이름과 같아야 한다.
    private static readonly (string Name, string Label, string Unit)[] Shown =
    [
        ("STR", "STR", ""), ("DEX", "DEX", ""), ("INT", "INT", ""), ("LUK", "LUK", ""), ("HP", "HP", ""),
        ("공격력", "공격력", ""), ("마력", "마력", ""), ("최대 스탯공격력", "스탯 공격력", ""),
        ("데미지", "데미지", "%"), ("보스 몬스터 데미지", "보스 몬스터 데미지", "%"), ("최종 데미지", "최종 데미지", "%"),
        ("방어율 무시", "방어율 무시", "%"), ("크리티컬 확률", "크리티컬 확률", "%"), ("크리티컬 데미지", "크리티컬 데미지", "%"),
    ];

    public static IEnumerable<(string Label, string Value)> Lines(CharacterStat stat) =>
        Shown.Select(item => (item.Label, Format(stat[item.Name], item.Unit)));

    private static string Format(string? value, string unit)
    {
        if (value is null) return "-";
        if (long.TryParse(value, out var integer) && integer >= 1_000_000) return integer.ToKoreanGrouped();
        return decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out var number)
            ? number.ToString("#,0.##", CultureInfo.InvariantCulture) + unit
            : value + unit;
    }
}
