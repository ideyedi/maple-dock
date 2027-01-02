using System.Globalization;
using MapleDock.Core.Bosses;

namespace MapleDock.Core.Models;

/// <summary>견줄 캐릭터 하나. 받지 못한 것은 null 이고 그 줄에 "-"를 적는다.</summary>
public sealed record ComparedCharacter(CharacterBasic Basic, CharacterStat? Stat, ItemEquipment? Gear, HexaMatrix? Hexa);

public enum ComparedLead { None, Left, Right }

/// <param name="Lead">더 높은 쪽. 같거나 견줄 수 없으면 None.</param>
public sealed record ComparedRow(string Label, string Left, string Right, ComparedLead Lead);

public sealed record ComparedSection(string Title, IReadOnlyList<ComparedRow> Rows);

/// <summary>캐릭터 둘을 나란히 놓고 견준다. 데스크톱과 웹이 함께 쓴다.</summary>
public sealed record CharacterComparison(string? Headline, IReadOnlyList<ComparedSection> Sections)
{
    /// <summary>부위마다 견준 것. 어느 쪽이든 장비를 받지 못했으면 null.</summary>
    public GearComparison? Gear { get; private init; }

    public const string Title = "캐릭터 비교";
    public const string Subtitle = "두 캐릭터의 스탯, 장비, HEXA";
    public const string Empty = "비교할 캐릭터를 둘 골라 주세요";
    public const string Same = "서로 다른 캐릭터를 골라 주세요";
    public const string NeedsTwo = "캐릭터가 둘 있어야 합니다. 상대의 닉네임을 넣어 주세요.";

    /// <summary>목록에 없는 상대를 넣는 칸.</summary>
    public const string FindName = "닉네임으로 상대 넣기";
    /// <summary>식별자와 기본 정보다. 이미 목록에 있으면 부르지 않는다.</summary>
    public const string FindText = "찾기 · 호출 2건";

    /// <summary>받을 것의 수를 적은 버튼의 글.</summary>
    public static string FetchText(int calls) => calls == 0 ? "비교하기" : $"비교하기 · 호출 {calls}건";

    /// <summary>다 받아 두었지만 오래된 것이 있을 때 같은 버튼의 글.</summary>
    public static string RefreshText(int calls) => $"새로고침 · 호출 {calls}건";

    /// <summary>두 캐릭터의 조회 시각이 다른 날일 때 결론 아래에 적는다.</summary>
    public const string OtherDays = "조회한 날이 다릅니다";

    private const string Missing = "-";

    private static readonly (string Name, string Unit)[] Stats =
    [
        ("데미지", "%"), ("보스 몬스터 데미지", "%"), ("최종 데미지", "%"), ("크리티컬 데미지", "%"), ("크리티컬 확률", "%"), ("방어율 무시", "%"),
        ("스타포스", ""), ("아케인포스", ""), ("어센틱포스", ""),
    ];

    public static CharacterComparison Of(ComparedCharacter left, ComparedCharacter right)
    {
        var (leftGear, rightGear) = (StatisticsOf(left), StatisticsOf(right));
        List<ComparedSection> sections =
        [
            new("스탯",
            [
                Row("전투력", left.Stat?.CombatPower, right.Stat?.CombatPower, power => power.ToKoreanGrouped()),
                Row("레벨", (int?)left.Basic.Level, right.Basic.Level, level => $"{level}"),
                MainStatRow(),
                AttackRow(),
                .. Stats.Select(stat => Row(stat.Name, NumberOf(left, stat.Name), NumberOf(right, stat.Name), value => Text(value) + stat.Unit)),
            ]),
            new("장비",
            [
                Row("스타포스 합계", leftGear?.TotalStarforce, rightGear?.TotalStarforce, Count),
                Row("22성 이상", leftGear?.Starforce[0].Count, rightGear?.Starforce[0].Count, count => $"{count}개"),
                Row("잠재능력 레전드리", leftGear?.Grades[0].Potential, rightGear?.Grades[0].Potential, count => $"{count}개"),
                Row("에디셔널 레전드리", leftGear?.Grades[0].AdditionalPotential, rightGear?.Grades[0].AdditionalPotential, count => $"{count}개"),
                new("세트", SetsOf(left), SetsOf(right), ComparedLead.None),
            ]),
            new("HEXA",
            [
                Row("쓴 솔 에르다", HexaSpending.Of(left.Hexa)?.Erda.Spent, HexaSpending.Of(right.Hexa)?.Erda.Spent, Count),
                Row("쓴 조각", HexaSpending.Of(left.Hexa)?.Fragments.Spent, HexaSpending.Of(right.Hexa)?.Fragments.Spent, Count),
                .. new[] { "스킬 코어", "마스터리 코어", "강화 코어", "공용 코어" }.Select(CoreRow),
            ]),
        ];
        return new(HeadlineOf(left, right), sections) { Gear = GearComparison.Of(left, right) };

        // 직업마다 쓰는 스탯이 달라 이름을 값과 함께 적는다.
        ComparedRow MainStatRow()
        {
            var (a, b) = (MainStatOf(left), MainStatOf(right));
            return new("주스탯", a?.Text ?? Missing, b?.Text ?? Missing, a?.Name == b?.Name ? LeadOf(a?.Value, b?.Value) : ComparedLead.None);
        }

        // 공격력과 마력은 무기의 기본 수치부터 달라, 같은 것을 쓰는 직업끼리만 견준다. 다르면 이름을 값과 함께 적는다.
        ComparedRow AttackRow()
        {
            var ((name, a), (otherName, b)) = (AttackOf(left), AttackOf(right));
            return name is not null && name == otherName
                ? Row(name, a, b, Count)
                : new("공격력·마력", TextOf(name, a), TextOf(otherName, b), ComparedLead.None);

            static string TextOf(string? name, long? value) => value is { } known ? $"{name} {Count(known)}".TrimStart() : Missing;
        }

        ComparedRow CoreRow(string type)
        {
            var (a, b) = (LevelsOf(left, type), LevelsOf(right, type));
            return new(type, LevelText(a), LevelText(b), LeadOf(a?.Sum(), b?.Sum()));
        }
    }

    private static string? HeadlineOf(ComparedCharacter left, ComparedCharacter right)
    {
        if ((left.Stat?.CombatPower, right.Stat?.CombatPower) is not ( > 0 and var a, > 0 and var b)) return null;
        var (higher, ratio) = a >= b ? (left, (double)a / b) : (right, (double)b / a);
        // 1.05배도 되지 않으면 어느 쪽이 높다고 하지 않는다.
        return ratio < 1.05 ? "전투력이 비슷합니다" : $"{higher.Basic.Name}의 전투력이 {ratio.ToString(ratio < 10 ? "0.#" : "#,0", CultureInfo.InvariantCulture)}배 높습니다";
    }

    private static EquipmentStatistics? StatisticsOf(ComparedCharacter character) => character.Gear is { } gear ? EquipmentStatistics.From(gear.Equipped) : null;

    private static (string Name, double Value, string Text)? MainStatOf(ComparedCharacter character)
    {
        var job = character.Basic.Job;
        var names = job switch
        {
            "제논" => ["STR", "DEX", "LUK"],
            "데몬어벤져" => ["HP"],
            _ => AdditionalGrade.MainStat(job) is { } main ? [AdditionalGrade.StatName(main)] : (string[])[],
        };
        var values = names.Select(name => NumberOf(character, name)).ToList();
        if (values.Count == 0 || values.Any(value => value is null)) return null;
        var (label, sum) = (string.Join('·', names), values.Sum() ?? 0);
        return (label, sum, $"{label} {Count((long)sum)}");
    }

    /// <summary>직업이 쓰는 공격력이나 마력. 모르는 직업이면 이름 없이 큰 값이다.</summary>
    private static (string? Name, long? Value) AttackOf(ComparedCharacter character)
    {
        var name = character.Basic.Job switch
        {
            "제논" or "데몬어벤져" => "공격력",
            var job => AdditionalGrade.MainStat(job) is { } main ? AdditionalGrade.AttackOf(main).Name : null,
        };
        var value = name is null ? new[] { "공격력", "마력" }.Max(each => NumberOf(character, each)) : NumberOf(character, name);
        return (name, (long?)value);
    }

    private static string SetsOf(ComparedCharacter character) => character.Gear is not { } gear ? Missing
        : GearSets.Of(gear.Equipped) is { Count: > 0 } sets ? string.Join(", ", sets.Select(set => set.Text)) : "없음";

    private static List<int>? LevelsOf(ComparedCharacter character, string type) =>
        character.Hexa?.Cores.Where(core => core.Type == type).Select(core => core.Level).OrderDescending().ToList();

    private static string LevelText(List<int>? levels) => levels is null ? Missing : levels.Count == 0 ? "없음" : string.Join(" · ", levels);

    private static double? NumberOf(ComparedCharacter character, string name) => CombatState.Number(character.Stat?[name]);

    private static ComparedRow Row<T>(string label, T? left, T? right, Func<T, string> text) where T : struct, IComparable<T> =>
        new(label, left is { } a ? text(a) : Missing, right is { } b ? text(b) : Missing, LeadOf(left, right));

    private static ComparedLead LeadOf<T>(T? left, T? right) where T : struct, IComparable<T> =>
        left is not { } a || right is not { } b ? ComparedLead.None : a.CompareTo(b) switch { > 0 => ComparedLead.Left, < 0 => ComparedLead.Right, _ => ComparedLead.None };

    private static string Count(long value) => value.ToString("N0", CultureInfo.InvariantCulture);

    private static string Text(double value) => value.ToString("#,0.##", CultureInfo.InvariantCulture);
}
