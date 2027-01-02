namespace MapleDock.Core.Models;

/// <summary>옵션 표의 한 줄. 붙지 않은 칸은 빈칸이다.</summary>
public sealed record ItemOptionRow(string Label, string Total, string Base, string Additional, string Scroll, string StarforceBonus);

public sealed record PotentialSection(string Title, string Grade, IReadOnlyList<string> Lines);

/// <summary>장비 하나를 게임 툴팁처럼 화면에 적을 말로 바꾼 것. 색은 화면이 등급을 보고 정한다.</summary>
public sealed class ItemDetail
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

    public required string Name { get; init; }
    public required Uri? Icon { get; init; }
    /// <summary>잠재능력 등급. 없으면 null.</summary>
    public required string? Grade { get; init; }
    public required int Starforce { get; init; }
    /// <summary>별을 다섯 개씩 묶은 것.</summary>
    public required IReadOnlyList<string> StarGroups { get; init; }
    public required string Summary { get; init; }
    public required string? ExpiryText { get; init; }
    public required IReadOnlyList<ItemOptionRow> Options { get; init; }
    /// <summary>추가옵션이 몇급인지. 추가옵션이 없거나 셀 기준이 없으면 null.</summary>
    public required AdditionalGrade? AdditionalGrade { get; init; }
    /// <summary>익셉셔널 강화. 하지 않았으면 null.</summary>
    public required string? ExceptionalText { get; init; }
    public required IReadOnlyList<PotentialSection> Potentials { get; init; }
    public required string? SoulName { get; init; }
    public required string? SoulOption { get; init; }

    public bool HasStarforce => Starforce > 0;
    public bool HasOptions => Options.Count > 0;
    public bool HasAdditionalGrade => AdditionalGrade is not null;
    public bool HasExceptional => ExceptionalText is not null;
    public bool HasExpiry => ExpiryText is not null;
    public bool HasPotentials => Potentials.Count > 0;
    public bool HasSoul => SoulName is not null;
    public bool HasSoulOption => SoulOption is not null;

    /// <param name="job">추가옵션의 급을 셀 직업(<see cref="ItemEquipment.Job"/>).</param>
    public static ItemDetail From(EquippedItem item, string? job)
    {
        var summaryParts = new List<string> { item.Part };
        // 뱃지나 훈장처럼 레벨이 없는 장비는 0 으로 오거나 오지 않는다.
        if (item.Level > 0) summaryParts.Add($"{item.Level}제");
        if (item.ScrollUpgrades > 0 || item.ScrollUpgradesLeft > 0)
        {
            summaryParts.Add($"주문서 {item.ScrollUpgrades}회, 남은 횟수 {item.ScrollUpgradesLeft}");
        }
        if (item.RecoverableUpgrades > 0) summaryParts.Add($"복구 가능 {item.RecoverableUpgrades}회");
        if (item.SpecialRingLevel > 0) summaryParts.Add($"특수 반지 레벨 {item.SpecialRingLevel}");
        if (item.ScissorsLeft is { } scissors) summaryParts.Add($"가위 {scissors}회 남음");

        var stars = Math.Min(Math.Max(item.Starforce, 0), 30);
        var starGroups = new List<string>();
        for (var start = 0; start < stars; start += 5)
        {
            starGroups.Add(new string('★', Math.Min(5, stars - start)));
        }

        var optionRows = OptionLabels
            .Where(row => item.Total[row.Key] != 0)
            .Select(row => new ItemOptionRow(
                row.Label,
                $"+{item.Total[row.Key]}{row.Unit}",
                FormatPart(item.Base[row.Key], row.Unit),
                FormatPart(item.Additional[row.Key], row.Unit),
                FormatPart(item.Scroll[row.Key], row.Unit),
                FormatPart(item.StarforceBonus[row.Key], row.Unit)))
            .ToList();

        return new ItemDetail
        {
            Name = item.Name,
            Icon = item.Icon,
            Grade = item.Potential?.Grade,
            StarGroups = starGroups,
            Starforce = item.Starforce,
            Summary = string.Join(" · ", summaryParts),
            ExpiryText = item.Expiry is { } expiry
                ? expiry.At is null ? expiry.DateText : $"{expiry.DateText}까지"
                : null,
            Options = optionRows,
            AdditionalGrade = AdditionalGrade.Of(item, job),
            ExceptionalText = FormatExceptional(item),
            Potentials =
            [
                .. new[]
                {
                    Section("잠재능력", item.Potential, item.IsPotentialSealed ? "봉인" : null),
                    Section("에디셔널 잠재능력", item.AdditionalPotential, item.IsAdditionalPotentialSealed ? "봉인" : null),
                    Section("소울 잠재능력", item.SoulPotential, item.SoulAmplification > 0 ? $"증폭 {item.SoulAmplification}단계" : null),
                }.OfType<PotentialSection>(),
            ],
            SoulName = item.SoulName,
            SoulOption = item.SoulOption,
        };
    }

    /// <summary>"STR +30, 올스탯 +3%". 붙은 것이 없으면 빈 글자.</summary>
    internal static string OptionsText(ItemOptions options) => string.Join(", ", OptionLabels
        .Where(row => options[row.Key] != 0)
        .Select(row => $"{row.Label} +{options[row.Key]}{row.Unit}"));

    /// <summary>등급이 오지 않아도 붙일 말이 있으면 그것만 적는다. 둘 다 없으면 null.</summary>
    private static PotentialSection? Section(string name, Potential? potential, string? note) => potential is null && note is null
        ? null
        : new PotentialSection(
            string.Join(" · ", new[] { potential is null ? name : $"{name} {potential.Grade}", note }.OfType<string>()),
            potential?.Grade ?? "",
            potential?.Lines ?? []);

    /// <summary>옵션 표에는 익셉셔널의 칸이 없어, 총합이 틀린 것으로 보이지 않게 까닭을 함께 적는다.</summary>
    private static string? FormatExceptional(EquippedItem item)
    {
        var title = item.ExceptionalUpgrades > 0 ? $"익셉셔널 강화 {item.ExceptionalUpgrades}회" : "익셉셔널 강화";
        var options = OptionsText(item.Exceptional);
        return options.Length > 0 ? $"{title}: {options}. 표에 익셉셔널 칸이 없어 총합이 나머지 칸의 합과 다를 수 있습니다."
            : item.ExceptionalUpgrades > 0 ? title
            : null;
    }

    private static string FormatPart(int value, string unit) => value == 0 ? "" : $"{value}{unit}";
}
