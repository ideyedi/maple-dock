using System.Globalization;
using System.Text.RegularExpressions;
using MapleDock.Core.Models;

namespace MapleDock.Core.Bosses;

/// <summary>지금 낀 장비의 잠재능력, 에디셔널 잠재능력, 소울에 붙은 공격력%나 마력%의 합. 장비 밖에서 붙는 것이 있는지는 확인하지 못했다.</summary>
/// <param name="IsMagic">공격력이 아니라 마력이다.</param>
public sealed partial record GearAttackPercent(double Value, bool IsMagic)
{
    /// <summary>장비를 받지 않았을 때의 값. 보스 세팅에 흔한 값이다.</summary>
    internal const double Assumed = 80;

    /// <summary>자리마다 가장 좋은 줄이 붙어도 이보다 훨씬 작다. 브라우저가 돌려준 값이 우리가 준 것인지 가릴 때 쓴다.</summary>
    public const double Most = 1000;

    /// <summary>장비를 받지 않았거나 낀 장비가 비어 왔으면 null. 0% 와 다르다.</summary>
    internal static GearAttackPercent? Read(ItemEquipment? gear, bool isMagic) =>
        gear is { Equipped: { Count: > 0 } items } ? new(items.SelectMany(Lines).Sum(line => Percent(line, isMagic)), isMagic) : null;

    /// <summary>계산에 쓴 공격력%와 그것이 어디서 났는지 적은 말.</summary>
    internal static string Text(GearAttackPercent? read) =>
        read is null ? $"공격력% {Label(Assumed)}로 가정" : $"장비에서 읽은 {(read.IsMagic ? "마력" : "공격력")}% {Label(read.Value)}";

    private static string Label(double percent) => $"{percent.ToString("0.##", CultureInfo.InvariantCulture)}%";

    /// <summary>봉인된 잠재능력은 효과가 없다고 보고 뺀다. 봉인된 장비의 실제 응답은 보지 못했다.</summary>
    private static IEnumerable<string> Lines(EquippedItem item) =>
    [
        .. item.IsPotentialSealed ? [] : item.Potential?.Lines ?? [],
        .. item.IsAdditionalPotentialSealed ? [] : item.AdditionalPotential?.Lines ?? [],
        .. item.SoulPotential?.Lines ?? [],
        .. item.SoulOption is { } soul ? [soul] : (string[])[],
    ];

    private static int Percent(string line, bool isMagic) =>
        LinePattern().Match(line) is { Success: true } match && match.Groups["kind"].Value == (isMagic ? "마력" : "공격력")
            ? int.Parse(match.Groups["percent"].Value, CultureInfo.InvariantCulture)
            : 0;

    /// <summary>줄 전체가 맞아야 한다. "공격력 +10"이나 "캐릭터 기준 9레벨 당 공격력 +1"은 스탯창의 숫자에만 든다.</summary>
    [GeneratedRegex(@"^(?<kind>공격력|마력) \+(?<percent>[0-9]{1,3})%\z")]
    private static partial Regex LinePattern();
}
