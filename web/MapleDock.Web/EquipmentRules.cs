using MapleDock.Core.Models;

namespace MapleDock.Web;

/// <summary>장비 탭의 규칙과 문구. 데스크톱의 EquipmentModel.cs 와 같다. 그 파일은 Avalonia 의 붓에 기대어 그대로 쓰지 못한다.</summary>
internal static class EquipmentRules
{
    private static readonly (ItemOption Key, string Label, string Unit)[] OptionLabels =
    [
        (ItemOption.Str, "STR", ""), (ItemOption.Dex, "DEX", ""), (ItemOption.Int, "INT", ""), (ItemOption.Luk, "LUK", ""),
        (ItemOption.AllStat, "올스탯", "%"), (ItemOption.MaxHp, "최대 HP", ""), (ItemOption.MaxMp, "최대 MP", ""),
        (ItemOption.MaxHpRate, "최대 HP", "%"), (ItemOption.MaxMpRate, "최대 MP", "%"),
        (ItemOption.AttackPower, "공격력", ""), (ItemOption.MagicPower, "마력", ""), (ItemOption.Armor, "방어력", ""),
        (ItemOption.Speed, "이동속도", ""), (ItemOption.Jump, "점프력", ""),
        (ItemOption.BossDamage, "보스 데미지", "%"), (ItemOption.IgnoreArmor, "방어율 무시", "%"), (ItemOption.Damage, "데미지", "%"),
    ];

    /// <summary>프리셋끼리 견줄 때 같은 장비로 보는가. 빈 자리끼리는 같다.</summary>
    public static bool SameGear(EquippedItem? a, EquippedItem? b) =>
        a?.Name == b?.Name && a?.Starforce == b?.Starforce
        && Equals(a?.Potential, b?.Potential) && Equals(a?.AdditionalPotential, b?.AdditionalPotential);

    /// <summary>상세에 보이는 것 전부. 모두 같은 장비는 상세를 한 번만 그린다.</summary>
    public static object Shown(EquippedItem item) => (
        item.Name, item.Icon, item.Starforce, Summary(item), item.Expiry, item.Potential, item.AdditionalPotential,
        item.SoulName, item.SoulOption, string.Join('/', Options(item)));

    public static string Summary(EquippedItem item) => item.ScrollUpgrades > 0 || item.ScrollUpgradesLeft > 0
        ? $"{item.Part} · 주문서 {item.ScrollUpgrades}회, 남은 횟수 {item.ScrollUpgradesLeft}"
        : item.Part;

    /// <summary>다섯 개씩 묶은 별.</summary>
    public static IEnumerable<string> Stars(int starforce) => Enumerable.Repeat('★', Math.Clamp(starforce, 0, 30)).Chunk(5).Select(stars => new string(stars));

    /// <summary>오르는 옵션만. 총합 말고는 0 을 비워 둔다.</summary>
    public static IEnumerable<(string Label, string Total, string Base, string Additional, string Scroll, string Starforce)> Options(EquippedItem item)
    {
        foreach (var (key, label, unit) in OptionLabels)
        {
            if (item.Total[key] == 0) continue;
            yield return (label, $"+{item.Total[key]}{unit}", Part(item.Base), Part(item.Additional), Part(item.Scroll), Part(item.StarforceBonus));

            string Part(ItemOptions options) => options[key] == 0 ? "" : $"{options[key]}{unit}";
        }
    }

    /// <summary>등급 색의 클래스. 등급이 없거나 모르면 null.</summary>
    public static string? GradeClass(string? grade) => grade switch
    {
        "레전드리" => "legendary",
        "유니크" => "unique",
        "에픽" => "epic",
        "레어" => "rare",
        _ => null,
    };
}
