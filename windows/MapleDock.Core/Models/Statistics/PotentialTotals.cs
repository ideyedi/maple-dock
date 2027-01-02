using System.Globalization;
using System.Text.RegularExpressions;

namespace MapleDock.Core.Models;

/// <summary>잠재능력, 에디셔널 잠재능력, 소울의 한 줄이 올리는 것. "보스 몬스터 데미지 +40%"는 (BossDamage, 40).</summary>
internal sealed partial record PotentialLine(string Kind, int Value)
{
    public const string AllStat = "올스탯", Attack = "공격력", Magic = "마력", MaxHp = "최대 HP", BossDamage = "보스 데미지", Damage = "데미지",
        IgnoreArmor = "방어율 무시", CriticalDamage = "크리티컬 데미지", Cooldown = "재사용 대기시간", DropRate = "드롭률", MesoRate = "메소 획득량";

    /// <summary>봉인된 잠재능력은 효과가 없다고 보고 뺀다. 봉인된 장비의 실제 응답은 보지 못했다.</summary>
    public static IEnumerable<string> TextsOf(EquippedItem item) =>
    [
        .. item.IsPotentialSealed ? [] : item.Potential?.Lines ?? [],
        .. item.IsAdditionalPotentialSealed ? [] : item.AdditionalPotential?.Lines ?? [],
        .. item.SoulPotential?.Lines ?? [],
        .. item.SoulOption is { } soul ? [soul] : (string[])[],
    ];

    /// <summary>줄 전체가 맞아야 읽는다. "공격력 +10"이나 "캐릭터 기준 9레벨 당 STR +1"은 스탯창의 숫자에만 든다.</summary>
    public static PotentialLine? Read(string text)
    {
        if (PercentPattern().Match(text) is { Success: true } percent)
        {
            var name = percent.Groups["name"].Value;
            return new(name switch
            {
                "보스 몬스터 데미지" or "보스 몬스터 공격 시 데미지" => BossDamage,
                "몬스터 방어율 무시" => IgnoreArmor,
                "아이템 드롭률" => DropRate,
                _ => name,
            }, int.Parse(percent.Groups["value"].Value, CultureInfo.InvariantCulture));
        }
        return CooldownPattern().Match(text) is { Success: true } seconds
            ? new(Cooldown, -int.Parse(seconds.Groups["value"].Value, CultureInfo.InvariantCulture))
            : null;
    }

    /// <summary>합계에 들어야 할 것 같은데 읽지 못한 줄. 이동속도나 피격 시 무적처럼 세지 않는 것은 아니다.</summary>
    public static bool IsMissed(string text) => MissedPattern().IsMatch(text) && Read(text) is null;

    [GeneratedRegex(@"^(?<name>STR|DEX|INT|LUK|올스탯|공격력|마력|최대 HP|보스 몬스터 데미지|보스 몬스터 공격 시 데미지|데미지|몬스터 방어율 무시|크리티컬 데미지|아이템 드롭률|메소 획득량) \+(?<value>[0-9]{1,3})%\z")]
    private static partial Regex PercentPattern();

    /// <summary>뒤에 짧은 스킬에는 덜 든다는 괄호가 붙는다.</summary>
    [GeneratedRegex(@"^(모든 )?스킬(의)? 재사용 대기시간 -(?<value>[0-9]{1,2})초( ?\(.*\))?\z")]
    private static partial Regex CooldownPattern();

    [GeneratedRegex(@"^(STR|DEX|INT|LUK|올스탯|공격력|마력|최대 HP|보스|데미지|(몬스터 )?방어율|크리티컬 데미지|(모든 )?스킬(의)? 재사용|(아이템 )?드롭률|메소).*[%초]")]
    private static partial Regex MissedPattern();
}

/// <summary>프리셋 하나의 잠재능력, 에디셔널, 소울에 붙은 주요 옵션의 합. 장비 응답의 총옵션에는 들어 있지 않다.</summary>
/// <param name="Missed">읽지 못해 합계에서 빠진 줄의 수.</param>
public sealed record PotentialTotals(IReadOnlyList<OptionTotal> Rows, int Missed)
{
    public const string Title = "잠재능력 합계", Note = "에디셔널, 소울 포함";

    public string? MissedText => Missed > 0 ? $"읽지 못한 줄 {Missed}개는 빠졌습니다." : null;

    public bool HasAny => Rows.Count > 0 || Missed > 0;

    public static PotentialTotals From(ItemEquipment gear, int preset)
    {
        List<string> texts = [.. gear.Preset(preset).SelectMany(PotentialLine.TextsOf)];
        var lines = Lines(texts);
        var active = gear.ActivePreset is { } number ? Lines(gear.Preset(number).SelectMany(PotentialLine.TextsOf)) : lines;
        return new(
            [
                .. Kinds(gear.Job).Select(kind =>
                {
                    var value = Total(lines, kind);
                    var isCooldown = kind == PotentialLine.Cooldown;
                    return new OptionTotal(kind, value, isCooldown ? "초" : "%", value - Total(active, kind)) { IsBetterLower = isCooldown };
                }).Where(total => total.Value != 0 || total.Delta != 0),
            ],
            texts.Count(PotentialLine.IsMissed));

        static List<PotentialLine> Lines(IEnumerable<string> texts) => [.. texts.Select(PotentialLine.Read).OfType<PotentialLine>()];
    }

    /// <summary>직업이 쓰는 스탯만 센다. 모르는 직업은 짐작하지 않고 붙은 것을 모두 적는다.</summary>
    private static IEnumerable<string> Kinds(string? job) =>
    [
        .. StatKinds(job),
        PotentialLine.BossDamage, PotentialLine.Damage, PotentialLine.IgnoreArmor, PotentialLine.CriticalDamage,
        PotentialLine.Cooldown, PotentialLine.DropRate, PotentialLine.MesoRate,
    ];

    private static string[] StatKinds(string? job) => AdditionalGrade.MainStat(job) is { } main
        ? [AdditionalGrade.StatName(main), PotentialLine.AllStat, AdditionalGrade.AttackOf(main).Name]
        : job?.Replace(" ", "") switch
        {
            "제논" => ["STR", "DEX", "LUK", PotentialLine.AllStat, PotentialLine.Attack],
            "데몬어벤져" => [PotentialLine.MaxHp, PotentialLine.AllStat, PotentialLine.Attack],
            _ => ["STR", "DEX", "INT", "LUK", PotentialLine.MaxHp, PotentialLine.AllStat, PotentialLine.Attack, PotentialLine.Magic],
        };

    private static decimal Total(IEnumerable<PotentialLine> lines, string kind)
    {
        var values = lines.Where(line => line.Kind == kind).Select(line => (decimal)line.Value);
        return kind == PotentialLine.IgnoreArmor ? EquipmentStatistics.IgnoredArmor(values) : values.Sum();
    }
}
