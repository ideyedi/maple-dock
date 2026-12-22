using MapleDock.Core.Models;

namespace MapleDock.App.Equipment;

/// <summary>게임 장비창과 같은 자리 배치. null 은 빈 자리.</summary>
internal static class EquipmentSlots
{
    public const int Columns = 5;

    private static readonly string?[] Layout =
    [
        "반지4", null, "모자", null, "엠블렘",
        "반지3", "펜던트2", "얼굴장식", null, "뱃지",
        "반지2", "펜던트", "눈장식", "귀고리", "훈장",
        "반지1", "무기", "상의", "어깨장식", "보조무기",
        "포켓 아이템", "벨트", "하의", "장갑", "망토",
        "예비 특수 반지", null, "신발", null, "기계 심장",
    ];

    /// <summary>배치에 없는 슬롯이 오면 빠뜨리지 않고 뒤에 붙인다.</summary>
    public static List<string?> Arranged(IReadOnlyCollection<EquippedItem> items)
    {
        var known = Layout.OfType<string>().ToHashSet(StringComparer.Ordinal);
        return [.. Layout, .. items.Select(item => item.Slot).Where(slot => !known.Contains(slot))];
    }
}
