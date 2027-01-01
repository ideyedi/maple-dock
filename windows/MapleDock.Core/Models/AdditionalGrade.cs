namespace MapleDock.Core.Models;

/// <summary>추가옵션이 얼마나 좋은지 게이머들이 부르는 말로 바꾼 것. 게임이나 명세에는 없는 셈이라 기준을 함께 적는다.</summary>
/// <param name="Title">방어구와 장신구는 "추가옵션 130급", 무기는 "추가옵션 1추".</param>
/// <param name="Basis">무엇을 몇으로 셌는지.</param>
public sealed record AdditionalGrade(string Title, string Basis)
{
    private const int PerAttack = 4, PerAllStat = 10;

    private static readonly Dictionary<ItemOption, string[]> JobsByMainStat = new()
    {
        [ItemOption.Str] =
        [
            "히어로", "팔라딘", "다크나이트", "소울마스터", "미하일", "블래스터", "데몬슬레이어", "아란", "카이저", "아델", "제로", "렌",
            "바이퍼", "캐논슈터", "캐논마스터", "스트라이커", "은월", "아크",
        ],
        [ItemOption.Dex] =
            ["보우마스터", "신궁", "패스파인더", "윈드브레이커", "와일드헌터", "메르세데스", "카인", "캡틴", "메카닉", "엔젤릭버스터"],
        [ItemOption.Int] =
        [
            "아크메이지(불,독)", "아크메이지(썬,콜)", "비숍", "플레임위자드", "배틀메이지", "에반", "루미너스", "일리움", "라라", "키네시스", "레테",
        ],
        [ItemOption.Luk] =
            ["나이트로드", "섀도어", "듀얼블레이드", "듀얼블레이더", "나이트워커", "팬텀", "카데나", "칼리", "호영"],
    };

    private static readonly Dictionary<string, ItemOption> MainStatByJob =
        JobsByMainStat.SelectMany(entry => entry.Value.Select(job => (job, entry.Key))).ToDictionary(entry => entry.job, entry => entry.Key);

    /// <summary>급을 셀 수 있는 주스탯.</summary>
    public static IReadOnlyList<ItemOption> MainStats { get; } = [ItemOption.Str, ItemOption.Dex, ItemOption.Int, ItemOption.Luk];

    /// <summary>화면에 적는 주스탯의 이름. "LUK".</summary>
    public static string StatName(ItemOption main) => main.ToString().ToUpperInvariant();

    /// <summary>직업의 주스탯. 모르는 직업과, 급을 세는 기준을 찾지 못한 제논(셋)과 데몬어벤져(HP)는 null.</summary>
    public static ItemOption? MainStat(string? job) =>
        // 응답은 띄어쓰기가 있을 때가 있다.
        job is not null && MainStatByJob.TryGetValue(job.Replace(" ", ""), out var stat) ? stat : null;

    /// <summary>추가옵션이 없거나 셀 기준이 없으면 null.</summary>
    internal static AdditionalGrade? Of(EquippedItem item, string? job) => Measure(item, job)?.Grade;

    /// <summary>급과, 같은 자리의 장비끼리 견줄 수. 클수록 좋고, 0이면 직업에 쓸모 있는 것이 없다. 무기는 레벨이 같을 때만 견줄 수 있다.</summary>
    internal static (AdditionalGrade Grade, long Score)? Measure(EquippedItem item, string? job)
    {
        if (!item.Additional.HasAny || MainStat(job) is not { } main) return null;
        // 제로의 무기는 다른 직업과 다른 식을 따르고, 두 무기가 무기와 보조무기 자리로 온다.
        if (job == "제로" && item.Slot is "무기" or "보조무기") return null;
        var attack = AttackOf(main).Option;
        if (item.Slot == "무기")
        {
            // 1추가 가장 높다.
            return OfWeapon(main, item.Level, item.Base[attack], item.Additional[attack]) is { } weapon
                ? (weapon, 6 - (WeaponRank(item.Level, item.Base[attack], item.Additional[attack]) ?? 6))
                : null;
        }
        var (stat, added, allStat) = (item.Additional[main], item.Additional[attack], item.Additional[ItemOption.AllStat]);
        return (OfGear(main, stat, added, allStat), ScoreOf(stat, added, allStat));
    }

    /// <summary>직업이 쓰는 공격력. 주스탯이 INT 면 마력이다.</summary>
    public static (ItemOption Option, string Name) AttackOf(ItemOption main) =>
        main == ItemOption.Int ? (ItemOption.MagicPower, "마력") : (ItemOption.AttackPower, "공격력");

    /// <summary>방어구와 장신구.</summary>
    /// <param name="stat">추가옵션의 주스탯.</param>
    /// <param name="attack">추가옵션의 공격력이나 마력.</param>
    public static AdditionalGrade OfGear(ItemOption main, int stat, int attack, int allStat)
    {
        return new($"추가옵션 {ScoreOf(stat, attack, allStat)}급", $"{StatName(main)} 1 = 1급, {AttackOf(main).Name} 1 = {PerAttack}급, 올스탯 1% = {PerAllStat}급");
    }

    private static long ScoreOf(int stat, int attack, int allStat) => stat + ((long)attack * PerAttack) + ((long)allStat * PerAllStat);

    /// <summary>무기. 표에 없는 값이면 null.</summary>
    public static AdditionalGrade? OfWeapon(ItemOption main, int level, int basic, int added) =>
        WeaponRank(level, basic, added) is { } rank
            ? new($"추가옵션 {rank}추", $"{AttackOf(main).Name} +{added} 기준, 1추가 가장 높음")
            : null;

    /// <summary>
    /// 무기의 추가옵션이 몇 추인지. 1추는 7단계, 5추는 3단계다.
    /// 더해지는 값은 기본 공격력의 (레벨 계수 × 단계 × 1.1^(단계-3))% 를 올린 것이고, 공개된 표와 맞춰 본 160제와 200제만 센다.
    /// </summary>
    internal static int? WeaponRank(int level, int attack, int added)
    {
        if (level is not (160 or 200) || attack <= 0 || added <= 0) return null;
        for (var step = 7; step >= 3; step--)
        {
            // 딱 떨어지는 값이 소수의 오차로 하나 올라가지 않게 정수로 센다.
            var (over, under) = ((long)attack * (level / 40 + 1) * step, 100L);
            for (var power = 3; power < step; power++) (over, under) = (over * 11, under * 10);
            if ((over + under - 1) / under == added) return 8 - step;
        }
        return null;
    }
}
