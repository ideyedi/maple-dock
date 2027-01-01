namespace MapleDock.Core.Models;

/// <summary>장비의 한 가지. "★22", "잠재 유니크".</summary>
/// <param name="IsHigher">맞은편 장비의 같은 것보다 높다.</param>
public sealed record ComparedPart(string Text, bool IsHigher);

/// <param name="Parts">스타포스, 특수 반지 레벨, 잠재능력, 에디셔널, 추가옵션의 차례. 둘 다 없는 것은 빠진다.</param>
public sealed record ComparedPiece(string Name, IReadOnlyList<ComparedPart> Parts);

/// <param name="Lead">높은 것만 있고 낮은 것은 없는 쪽. 서로 나은 것이 있거나 견줄 수 없으면 None.</param>
public sealed record ComparedSlot(string Slot, ComparedPiece Left, ComparedPiece Right, ComparedLead Lead);

/// <summary>두 캐릭터가 낀 장비를 부위마다 나란히 놓고 견준다. 데스크톱과 웹이 함께 쓴다.</summary>
/// <param name="Summaries">어느 쪽이 어느 부위에서 낮은지. 낮은 부위가 없는 쪽은 빠진다.</param>
public sealed record GearComparison(IReadOnlyList<string> Summaries, IReadOnlyList<ComparedSlot> Slots)
{
    public const string Title = "부위별 장비";
    public const string Basis = "별, 잠재능력과 에디셔널의 등급, 추가옵션만 비교합니다. 잠재능력의 줄이나 주문서는 보지 않습니다.";

    private const string Empty = "비어 있음";

    /// <summary>스펙에 크게 닿는 것부터 적는다. 자리가 여럿인 것은 어느 자리에 꼈는지 뜻이 없어 묶는다. 장비창 밖의 예비 특수 반지는 뺀다.</summary>
    private static readonly (string Title, string[] Slots)[] Groups =
    [
        ("무기", ["무기"]), ("보조무기", ["보조무기"]), ("엠블렘", ["엠블렘"]), ("모자", ["모자"]), ("상의", ["상의"]), ("하의", ["하의"]), ("신발", ["신발"]),
        ("장갑", ["장갑"]), ("망토", ["망토"]), ("어깨장식", ["어깨장식"]), ("얼굴장식", ["얼굴장식"]), ("눈장식", ["눈장식"]), ("귀고리", ["귀고리"]),
        ("펜던트", ["펜던트", "펜던트2"]), ("벨트", ["벨트"]), ("반지", ["반지1", "반지2", "반지3", "반지4"]), ("포켓 아이템", ["포켓 아이템"]),
        ("기계 심장", ["기계 심장"]), ("뱃지", ["뱃지"]), ("훈장", ["훈장"]),
    ];

    private static readonly string[] Ignored = ["예비 특수 반지"];

    private static readonly string[] Grades = ["레어", "에픽", "유니크", "레전드리"];

    /// <summary>어느 쪽이든 장비를 받지 못했거나 둘 다 낀 것이 없으면 null.</summary>
    internal static GearComparison? Of(ComparedCharacter left, ComparedCharacter right)
    {
        if (left.Gear is not { } mine || right.Gear is not { } other) return null;
        var known = Groups.SelectMany(group => group.Slots).Concat(Ignored).ToHashSet(StringComparer.Ordinal);
        // 모르는 자리가 오면 빠뜨리지 않고 뒤에 붙인다.
        var groups = Groups.Concat(mine.Equipped.Concat(other.Equipped).Select(item => item.Slot).Where(slot => !known.Contains(slot)).Distinct(StringComparer.Ordinal).Select(slot => (slot, new[] { slot })));
        List<ComparedSlot> slots =
        [
            .. groups.SelectMany(group => Pairs(In(mine, group.Item2), In(other, group.Item2)).Select(pair => Compare(
                group.Item1, pair.Left, pair.Right, (left.Basic.Job, right.Basic.Job),
                (ItemEquipment.Cover(mine.Equipped, group.Item1), ItemEquipment.Cover(other.Equipped, group.Item1))))),
        ];
        if (slots.Count == 0) return null;
        return new([.. new[] { SummaryOf(left, ComparedLead.Right), SummaryOf(right, ComparedLead.Left) }.OfType<string>()], slots);

        string? SummaryOf(ComparedCharacter character, ComparedLead lead) => slots.Where(slot => slot.Lead == lead).ToList() is { Count: > 0 } lower
            ? $"{character.Basic.Name} 쪽이 낮은 부위 {lower.Count}곳: {string.Join(", ", lower.GroupBy(slot => slot.Slot).Select(slot => slot.Count() > 1 ? $"{slot.Key} {slot.Count()}개" : slot.Key))}"
            : null;
    }

    private static List<EquippedItem> In(ItemEquipment gear, string[] slots) => [.. gear.Equipped.Where(item => slots.Contains(item.Slot))];

    /// <summary>같은 장비끼리, 다음에는 특수 반지끼리, 나머지는 좋은 것부터 짝을 짓는다.</summary>
    private static IEnumerable<(EquippedItem? Left, EquippedItem? Right)> Pairs(List<EquippedItem> left, List<EquippedItem> right)
    {
        List<(EquippedItem? Left, EquippedItem? Right)> pairs = [];
        var (mine, other) = (Sorted(left), Sorted(right));
        Take((a, b) => a.Name == b.Name);
        Take((a, b) => IsSpecial(a) == IsSpecial(b));
        for (var at = 0; at < Math.Max(mine.Count, other.Count); at++) pairs.Add((mine.ElementAtOrDefault(at), other.ElementAtOrDefault(at)));
        return pairs;

        void Take(Func<EquippedItem, EquippedItem, bool> matches)
        {
            foreach (var item in mine.ToList())
            {
                if (other.FirstOrDefault(candidate => matches(item, candidate)) is not { } match) continue;
                pairs.Add((item, match));
                mine.Remove(item);
                other.Remove(match);
            }
        }

        static List<EquippedItem> Sorted(List<EquippedItem> items) =>
            [.. items.OrderBy(IsSpecial).ThenByDescending(item => item.Starforce).ThenByDescending(item => RankOf(item.Potential))];
    }

    private static ComparedSlot Compare(string slot, EquippedItem? left, EquippedItem? right, (string? Left, string? Right) jobs, (string? Left, string? Right) covers)
    {
        if (left is null || right is null)
        {
            // 한벌옷이 하의 자리까지 차지한 것은 빈 것이 아니다.
            var lead = left is not null && covers.Right is null ? ComparedLead.Left : right is not null && covers.Left is null ? ComparedLead.Right : ComparedLead.None;
            return new(slot, Alone(left, jobs.Left, covers.Left), Alone(right, jobs.Right, covers.Right), lead);
        }
        // 특수 반지는 별과 잠재능력이 붙지 않아 보통 반지와 견주지 않는다.
        var isComparable = IsSpecial(left) == IsSpecial(right);
        // 보조무기는 직업에 따라 별과 추가옵션이 붙지 않는 것이 있다.
        var canLack = isComparable && slot != "보조무기";
        List<(ComparedPart? Left, ComparedPart? Right)> parts =
        [
            Part(StarOf(left), StarOf(right), "★0", canLack),
            Part(RingOf(left), RingOf(right), null, false),
            Part(PotentialOf(left.Potential, "잠재"), PotentialOf(right.Potential, "잠재"), "잠재 없음", isComparable),
            Part(PotentialOf(left.AdditionalPotential, "에디"), PotentialOf(right.AdditionalPotential, "에디"), "에디 없음", isComparable),
            // 추가옵션이 있는데 셀 기준이 없는 것(제논, 표에 없는 무기)은 없는 것이 아니다.
            Part(AdditionalOf(left, jobs.Left), AdditionalOf(right, jobs.Right), "추옵 없음", canLack && !IsUncounted(left, jobs.Left) && !IsUncounted(right, jobs.Right)),
        ];
        var (isLeftHigher, isRightHigher) = (parts.Any(part => part.Left?.IsHigher == true), parts.Any(part => part.Right?.IsHigher == true));
        return new(
            slot,
            new(left.Name, [.. parts.Select(part => part.Left).OfType<ComparedPart>()]),
            new(right.Name, [.. parts.Select(part => part.Right).OfType<ComparedPart>()]),
            isLeftHigher == isRightHigher ? ComparedLead.None : isLeftHigher ? ComparedLead.Left : ComparedLead.Right);

        (ComparedPart?, ComparedPart?) Part((string Text, long Rank)? a, (string Text, long Rank)? b, string? lacking, bool countsLack)
        {
            if (a is null && b is null) return (null, null);
            if (a is not { } x || b is not { } y)
            {
                var (lack, has) = (countsLack && lacking is not null ? new ComparedPart(lacking, false) : null, new ComparedPart((a ?? b)!.Value.Text, countsLack));
                return a is null ? (lack, has) : (has, lack);
            }
            return (new(x.Text, isComparable && x.Rank > y.Rank), new(y.Text, isComparable && y.Rank > x.Rank));
        }
    }

    private static ComparedPiece Alone(EquippedItem? item, string? job, string? cover) => item is null ? new(cover ?? Empty, []) : new(
        item.Name,
        [
            .. new[] { StarOf(item), RingOf(item), PotentialOf(item.Potential, "잠재"), PotentialOf(item.AdditionalPotential, "에디"), AdditionalOf(item, job) }
                .OfType<(string Text, long)>().Select(part => new ComparedPart(part.Text, false)),
        ]);

    private static bool IsSpecial(EquippedItem item) => item.SpecialRingLevel > 0;

    private static (string, long)? StarOf(EquippedItem item) => item.Starforce > 0 ? (item.StarforceText, item.Starforce) : null;

    private static (string, long)? RingOf(EquippedItem item) => IsSpecial(item) ? ($"{item.SpecialRingLevel}레벨", item.SpecialRingLevel) : null;

    /// <summary>모르는 등급이 오면 적기만 하고 가장 낮게 본다.</summary>
    private static (string, long)? PotentialOf(Potential? potential, string label) => potential is { Grade.Length: > 0 } ? ($"{label} {potential.Grade}", RankOf(potential)) : null;

    private static int RankOf(Potential? potential) => Array.IndexOf(Grades, potential?.Grade);

    private static (string, long)? AdditionalOf(EquippedItem item, string? job) =>
        AdditionalGrade.Measure(item, job) is { } measured ? (measured.Grade.Title.Replace("추가옵션", "추옵"), measured.Score) : null;

    private static bool IsUncounted(EquippedItem item, string? job) => item.Additional.HasAny && AdditionalGrade.Measure(item, job) is null;
}
