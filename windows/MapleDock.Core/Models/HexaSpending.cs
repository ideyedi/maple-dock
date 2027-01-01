using System.Globalization;

namespace MapleDock.Core.Models;

/// <summary>솔 에르다와 솔 에르다 조각의 수.</summary>
public sealed record ErdaAmount(long Erda, long Fragments)
{
    public static ErdaAmount operator +(ErdaAmount a, ErdaAmount b) => new(a.Erda + b.Erda, a.Fragments + b.Fragments);
    public static ErdaAmount operator *(ErdaAmount amount, int count) => new(amount.Erda * count, amount.Fragments * count);
}

/// <summary>한 가지 재료를 쓴 만큼. "솔 에르다", "1,234 / 1,794", 0부터 1까지.</summary>
public sealed record ErdaMeter(string Label, long Spent, long Total)
{
    public double Progress => Total == 0 ? 0 : (double)Spent / Total;
    public string AmountText => $"{HexaSpending.Number(Spent)} / {HexaSpending.Number(Total)}";
    /// <summary>다 쓰기 전에는 100% 라고 적지 않게 내린다.</summary>
    public string PercentText => $"{(int)Math.Floor(Progress * 100)}%";
}

/// <summary>코어를 한 레벨 올리는 데 드는 것.</summary>
public sealed record HexaNextLevel(ErdaAmount Cost)
{
    public string Text => $"다음 레벨: 솔 에르다 {HexaSpending.Number(Cost.Erda)}, 조각 {HexaSpending.Number(Cost.Fragments)}";
}

/// <summary>코어를 지금 레벨에서 그 레벨까지 올리는 데 드는 것.</summary>
public sealed record HexaGoal(int Level, ErdaAmount Cost)
{
    public const string Title = "목표 레벨";
    public const string None = "목표 없음";
    public const string Guide = "목표를 고르면 거기까지 드는 양을 더합니다. 아래에 없는 코어와 이벤트 레벨은 세지 않습니다.";

    /// <summary>한꺼번에 고르는 목표. 드는 양이 크게 뛰는 레벨이다.</summary>
    public static IReadOnlyList<int> Milestones { get; } = [10, 20, 30];

    public string Text => $"Lv. {Level}까지: 솔 에르다 {HexaSpending.Number(Cost.Erda)}, 조각 {HexaSpending.Number(Cost.Fragments)}";

    /// <summary>고른 목표를 모두 더한 말. 고른 것이 없으면 null.</summary>
    public static string? SummaryOf(IReadOnlyCollection<HexaGoal> goals) => goals.Count == 0 ? null
        : $"코어 {goals.Count}개의 목표까지 솔 에르다 {HexaSpending.Number(goals.Sum(goal => goal.Cost.Erda))}, 조각 {HexaSpending.Number(goals.Sum(goal => goal.Cost.Fragments))}";

    /// <summary>가진 조각으로 되는지. 고른 목표가 없거나 가진 조각을 적지 않았으면 null.</summary>
    public static string? ShortageOf(IReadOnlyCollection<HexaGoal> goals, long? owned) => goals.Count == 0 || owned is not { } fragments ? null
        : goals.Sum(goal => goal.Cost.Fragments) - fragments is > 0 and var lacking ? $"조각 {HexaSpending.Number(lacking)}개가 모자랍니다" : "가진 조각으로 모두 올릴 수 있습니다";
}

/// <summary>코어 종류 하나에 쓴 것.</summary>
public sealed record HexaSpendingRow(string Title, string ErdaText, string FragmentsText);

/// <summary>
/// HEXA 코어를 지금 레벨까지 올리는 데 드는 솔 에르다와 조각. 응답에는 레벨만 있고 쓴 수가 없어 레벨마다 드는 수를 더한다.
/// 전체는 코어를 모두 30레벨까지 올릴 때다.
/// </summary>
public sealed class HexaSpending
{
    public const string Title = "지금까지 쓴 솔 에르다";
    /// <summary>무엇을 세고 무엇을 뺐는지.</summary>
    public const string Basis = "코어를 지금 레벨까지 올리는 데 드는 양입니다. 6차 전직 때 열리는 오리진 1레벨(솔 에르다 5, 조각 100)도 넣었습니다. "
        + "HEXA 스탯과 이벤트로 받은 레벨은 뺐습니다.";

    private const int MaxLevel = 30;

    private enum Kind { Skill, ThirdSkill, Mastery, Enhancement, Shared, JobShared }

    /// <summary>코어 종류마다 한 캐릭터에게 있는 수와, 1레벨부터 30레벨까지 한 레벨에 드는 수(2026-12-27 확인).</summary>
    private static readonly Dictionary<Kind, (string Type, int Count, int[] Erda, int[] Fragments)> Costs = new()
    {
        [Kind.Skill] = ("스킬 코어", 2,
            [5, 1, 1, 1, 2, 2, 2, 3, 3, 10, 3, 3, 4, 4, 4, 4, 4, 4, 5, 15, 5, 5, 5, 5, 5, 6, 6, 6, 7, 20],
            [100, 30, 35, 40, 45, 50, 55, 60, 65, 200, 80, 90, 100, 110, 120, 130, 140, 150, 160, 350, 170, 180, 190, 200, 210, 220, 230, 240, 250, 500]),
        [Kind.ThirdSkill] = ("스킬 코어", 1,
            [7, 1, 1, 1, 1, 2, 2, 2, 2, 8, 2, 2, 3, 3, 3, 3, 3, 3, 3, 12, 4, 4, 4, 4, 4, 4, 5, 5, 5, 14],
            [140, 21, 26, 30, 34, 38, 43, 47, 51, 142, 62, 69, 77, 83, 91, 98, 105, 112, 120, 252, 128, 136, 145, 152, 161, 168, 177, 184, 193, 357]),
        [Kind.Mastery] = ("마스터리 코어", 4,
            [3, 1, 1, 1, 1, 1, 1, 2, 2, 5, 2, 2, 2, 2, 2, 2, 2, 2, 3, 8, 3, 3, 3, 3, 3, 3, 3, 3, 4, 10],
            [50, 15, 18, 20, 23, 25, 28, 30, 33, 100, 40, 45, 50, 55, 60, 65, 70, 75, 80, 175, 85, 90, 95, 100, 105, 110, 115, 120, 125, 250]),
        [Kind.Enhancement] = ("강화 코어", 4,
            [4, 1, 1, 1, 2, 2, 2, 3, 3, 8, 3, 3, 3, 3, 3, 3, 3, 3, 4, 12, 4, 4, 4, 4, 4, 5, 5, 5, 6, 15],
            [75, 23, 27, 30, 34, 38, 42, 45, 49, 150, 60, 68, 75, 83, 90, 98, 105, 113, 120, 263, 128, 135, 143, 150, 158, 165, 173, 180, 188, 375]),
        [Kind.Shared] = ("공용 코어", 2,
            [7, 2, 2, 2, 3, 3, 3, 5, 5, 14, 5, 5, 6, 6, 6, 6, 6, 6, 7, 17, 7, 7, 7, 7, 7, 9, 9, 9, 10, 20],
            [125, 38, 44, 50, 57, 63, 69, 75, 82, 300, 110, 124, 138, 152, 165, 179, 193, 207, 220, 525, 234, 248, 262, 275, 289, 303, 317, 330, 344, 750]),
        [Kind.JobShared] = ("공용 코어", 1,
            [4, 1, 1, 1, 2, 2, 2, 3, 3, 9, 3, 3, 3, 3, 4, 4, 4, 4, 4, 14, 4, 5, 5, 5, 5, 5, 5, 5, 6, 18],
            [90, 25, 30, 35, 40, 45, 50, 55, 60, 180, 73, 81, 90, 98, 107, 115, 124, 132, 141, 315, 151, 160, 170, 179, 189, 198, 208, 217, 227, 450]),
    };

    /// <summary>
    /// 2026-07-23 에 더해진 세 번째 스킬 코어. 응답의 종류가 앞의 둘과 같은 "스킬 코어"라 이름으로 가린다.
    /// 넥슨의 업데이트 공지에 적힌 이름이고, 띄어쓰기를 뺀 것이 코어 이름에 들어 있는지 본다.
    /// </summary>
    private static readonly string[] ThirdSkills =
    [
        .. new[]
        {
            "레이지 익스플로젼", "디바인 컨버전스", "다크니스 오브 그레이스", "인페르날 웨이브", "서브제로 퍼미네이션", "엔젤스 플레지", "아이 오브 아퀼라",
            "리썰 퍼니셔", "마테리얼 버스트", "쉐도우 리츄얼", "무아지경", "암영난참", "넵투누스 어드밴트", "에어리얼 봄바드먼트", "메가 캐논 봄바드",
            "레디언스 오브 발러", "셀레스티얼 클리브", "이그니스 레퀴엠", "실프스 브레스", "싱귤래러티 스로우", "해황폭쇄", "마하 언리시드", "드래곤 소어",
            "앱솔루트 스페이스", "베리안 서지", "플레슈 르투르", "연우격풍", "오버히트 펀치", "모티스 엣지", "와일드 피어스", "레일 건 캐노네이드",
            "버스터 스테이션", "래쓰 오브 세이튼", "래비드 카니지", "드라코닉 익스팅션", "스트라이크 임팩트", "체인아츠:토렌트", "팝핑 하트", "타임 어소리티",
            "그래비티 오브젝트", "에테르 뤼페", "글로리 윙 : 스플렌더", "듄 버스트", "원초의 격류", "창룡파천검 : 만참", "한아름 아우른 숨결", "사흉해방 도철",
            "보이드 오리진",
        }.Select(WithoutSpaces),
    ];

    /// <summary>모든 직업이 함께 쓰는 공용 코어. 나머지 공용 코어는 직업군마다 다른 것이고 덜 든다.</summary>
    private static readonly string[] SharedByAll = ["솔야누스", "솔헤카테"];

    public ErdaMeter Erda { get; }
    public ErdaMeter Fragments { get; }
    public IReadOnlyList<HexaSpendingRow> Rows { get; }
    /// <summary>드는 수를 모르는 종류의 코어가 있을 때의 안내. 없으면 null.</summary>
    public string? UncountedText { get; }
    public bool HasUncounted => UncountedText is not null;

    /// <summary>코어가 하나도 없으면 null.</summary>
    public static HexaSpending? Of(HexaMatrix? matrix) => matrix is { Cores.Count: > 0 } ? new(matrix.Cores) : null;

    private HexaSpending(IReadOnlyList<HexaCore> cores)
    {
        var known = cores.Select(core => (Core: core, Kind: KindOf(core))).ToList();
        var parts = Costs.Select(cost =>
        {
            var levels = known.Where(core => core.Kind == cost.Key).Select(core => core.Core.Level).ToList();
            // 코어가 더 생겨 알던 수보다 많이 와도 쓴 것이 전체를 넘지 않는다.
            return (cost.Value.Type, Spent: Sum(levels.Select(level => CostOf(cost.Key, level))), Total: CostOf(cost.Key, MaxLevel) * Math.Max(levels.Count, cost.Value.Count));
        }).ToList();
        var (spent, total) = (Sum(parts.Select(part => part.Spent)), Sum(parts.Select(part => part.Total)));
        Erda = new("솔 에르다", spent.Erda, total.Erda);
        Fragments = new("솔 에르다 조각", spent.Fragments, total.Fragments);
        Rows =
        [
            .. parts.GroupBy(part => part.Type).Select(type =>
            {
                var used = Sum(type.Select(part => part.Spent));
                return new HexaSpendingRow(type.Key, Number(used.Erda), Number(used.Fragments));
            }),
        ];
        var uncounted = known.Count(core => core.Kind is null);
        UncountedText = uncounted > 0 ? $"드는 양을 모르는 코어 {uncounted}개는 빼고 셌습니다." : null;
    }

    /// <summary>이벤트 레벨은 보지 않는다. 다 올렸거나 드는 수를 모르는 코어면 null.</summary>
    public static HexaNextLevel? NextOf(HexaCore core) => KindOf(core) is { } kind && Math.Max(core.Level, 0) is < MaxLevel and var level
        ? new(new(Costs[kind].Erda[level], Costs[kind].Fragments[level]))
        : null;

    /// <summary>다음 레벨부터 만렙까지, 고를 수 있는 목표와 거기까지 드는 것. 다 올렸거나 드는 수를 모르는 코어면 비어 있다.</summary>
    public static IReadOnlyList<HexaGoal> GoalsOf(HexaCore core)
    {
        if (KindOf(core) is not { } kind) return [];
        var (level, goals, cost) = (Math.Max(core.Level, 0), new List<HexaGoal>(), new ErdaAmount(0, 0));
        for (var next = level; next < MaxLevel; next++)
        {
            cost += new ErdaAmount(Costs[kind].Erda[next], Costs[kind].Fragments[next]);
            goals.Add(new(next + 1, cost));
        }
        return goals;
    }

    private static Kind? KindOf(HexaCore core)
    {
        var name = WithoutSpaces(core.Name);
        return core.Type switch
        {
            "스킬 코어" => ThirdSkills.Any(name.Contains) ? Kind.ThirdSkill : Kind.Skill,
            "마스터리 코어" => Kind.Mastery,
            "강화 코어" => Kind.Enhancement,
            "공용 코어" => SharedByAll.Any(name.Contains) ? Kind.Shared : Kind.JobShared,
            _ => null,
        };
    }

    /// <summary>0레벨에서 그 레벨까지 드는 수.</summary>
    private static ErdaAmount CostOf(Kind kind, int level)
    {
        var steps = Math.Clamp(level, 0, MaxLevel);
        return new(Costs[kind].Erda.Take(steps).Sum(), Costs[kind].Fragments.Take(steps).Sum());
    }

    internal static string Number(long value) => value.ToString("N0", CultureInfo.InvariantCulture);

    private static ErdaAmount Sum(IEnumerable<ErdaAmount> amounts) => amounts.Aggregate(new ErdaAmount(0, 0), (sum, amount) => sum + amount);

    private static string WithoutSpaces(string name) => name.Replace(" ", "");
}
