using System.Globalization;
using MapleDock.Core.Models;

namespace MapleDock.Core.Bosses;

/// <summary>지금 낀 장비의 잠재능력, 에디셔널 잠재능력, 소울에 붙은 공격력%나 마력%의 합. 장비 밖에서 붙는 것이 있는지는 확인하지 못했다.</summary>
/// <param name="IsMagic">공격력이 아니라 마력이다.</param>
public sealed record GearAttackPercent(double Value, bool IsMagic)
{
    /// <summary>장비를 받지 않았을 때의 값. 보스 세팅에 흔한 값이다.</summary>
    internal const double Assumed = 80;

    /// <summary>자리마다 가장 좋은 줄이 붙어도 이보다 훨씬 작다. 브라우저가 돌려준 값이 우리가 준 것인지 가릴 때 쓴다.</summary>
    public const double Most = 1000;

    /// <summary>장비를 받지 않았거나 낀 장비가 비어 왔으면 null. 0% 와 다르다.</summary>
    internal static GearAttackPercent? Read(ItemEquipment? gear, bool isMagic) =>
        gear is { Equipped: { Count: > 0 } items }
            ? new(items.SelectMany(PotentialLine.TextsOf).Select(PotentialLine.Read).Where(line => line?.Kind == (isMagic ? PotentialLine.Magic : PotentialLine.Attack)).Sum(line => line!.Value), isMagic)
            : null;

    /// <summary>계산에 쓴 공격력%와 그것이 어디서 났는지 적은 말.</summary>
    internal static string Text(GearAttackPercent? read) =>
        read is null ? $"공격력% {Label(Assumed)}로 가정" : $"장비에서 읽은 {(read.IsMagic ? "마력" : "공격력")}% {Label(read.Value)}";

    private static string Label(double percent) => $"{percent.ToString("0.##", CultureInfo.InvariantCulture)}%";
}
