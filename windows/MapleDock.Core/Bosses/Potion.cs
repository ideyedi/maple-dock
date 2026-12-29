using System.Globalization;

namespace MapleDock.Core.Bosses;

/// <summary>보스컷에서 하나씩 켜고 끄는 물약. 수치의 출처와 넣지 않은 것은 docs/design.md 의 "보스컷"에 있다.</summary>
/// <param name="Id">설정에 저장하는 이름. 바꾸지 않는다.</param>
/// <param name="Effect">칸에 이름과 함께 적을 효과.</param>
/// <param name="Minutes">지속 시간. 제한 시간보다 짧으면 그만큼만 셈한다.</param>
/// <param name="TakesSlot">연금술로 둘까지 쓰는 별 물약과 비약, 그리고 한 자리를 쓰는 무기 제련.</param>
/// <param name="Kinds">함께 쓸 수 없는 것끼리 같은 이름을 나눈다.</param>
public sealed record Potion(string Id, string Name, string Effect, int Minutes, bool TakesSlot = false, params string[] Kinds)
{
    /// <summary>공격력과 마력.</summary>
    internal double Attack { get; init; }
    internal double AttackPercent { get; init; }
    /// <summary>데미지와 보스 공격 시 데미지. 보스에게는 더해서 곱하므로 나누지 않는다(%).</summary>
    internal double Damage { get; init; }
    internal double CriticalDamage { get; init; }
    internal double IgnoreDefence { get; init; }
    internal bool OnlyIgnoresDefence => IgnoreDefence > 0 && Attack == 0 && AttackPercent == 0 && Damage == 0 && CriticalDamage == 0;

    /// <summary>별 물약, 비약, 무기 제련을 합쳐 쓸 수 있는 수. 연금술을 배운 것으로 본다. 무기 제련은 물약 둘을 마시는 혜택과 함께 쓸 수 없어 물약 하나와만 남으니, 한 자리를 쓰는 것과 같다.</summary>
    public const int Slots = 2;

    public static IReadOnlyList<Potion> All { get; } =
    [
        // 자기 스킬과 겹치지 않고 큰 값만 적용된다. 노도핑에도 쓰는 쓸만한 샤프 아이즈(크뎀 8)와 쓸만한 어드밴스드 블레스(공마 20)만큼 뺀다.
        new("seiram", "세이람의 영약", "공마 10%+50, 보공 10%, 크뎀 16%", 15) { Attack = 50 - 20, AttackPercent = 10, Damage = 10, CriticalDamage = 16 - 8 },
        new("extreme", "익스트림 레드·블루", "공마 30", 30) { Attack = 30 },
        new("honor", "명예의 영약", "공마 60", 30) { Attack = 60 },
        new("union", "유니온의 힘 3단계", "공마 30", 30) { Attack = 30 },
        new("mashur", "마슈르의 선물(우뿌)", "공마 30", 30) { Attack = 30 },
        new("bread", "달콤한 붕어빵(붕뿌)", "공마 30", 30) { Attack = 30 },
        new("mvp", "MVP 슈퍼파워", "공마 30", 30) { Attack = 30 },
        // 올스탯과 스킬 레벨은 데미지가 얼마나 느는지 셈할 수 없어 뺀다.
        new("vip", "VIP 버프", "공마 15, 보공 15%, 방무 15%", 60) { Attack = 15, Damage = 15, IgnoreDefence = 15 },
        new("collector", "콜렉터의 영약", "공마 100(스킬 레벨 제외)", 8) { Attack = 100 },
        new("red-star", "반짝이는 빨간별", "보공 20%", 120, true, "별", "보공") { Damage = 20 },
        new("blue-star", "반짝이는 파란별", "방무 20%", 120, true, "별", "방무") { IgnoreDefence = 20 },
        new("gold-star", "반짝이는 황금별", "공마 20", 120, true, "별", "공마") { Attack = 20 },
        new("legend", "전설의 영웅 비약", "공마 30", 120, true, "공마") { Attack = 30 },
        new("boss-killer", "고급 보스 킬러", "보공 20%", 40, true, "보공", "고급비약") { Damage = 20 },
        new("penetration", "고급 관통", "방무 20%", 40, true, "방무", "고급비약") { IgnoreDefence = 20 },
        new("great-hero", "고급 대영웅", "데미지 10%", 40, true, "고급비약") { Damage = 10 },
        new("whetstone", "고급 무기 제련", "크뎀 5%", 40, true) { CriticalDamage = 5 },
    ];

    /// <summary>흙도핑. 처음 켜져 있는 것이고, 식의 도핑 값(<see cref="BossCut.Gain(DopingKind, double)"/>)이 이 셋의 효과다.</summary>
    public static IReadOnlyList<string> Cheap { get; } = ["seiram", "extreme", "red-star"];

    /// <summary>
    /// 켠 차례대로 함께 쓸 수 있는 것만 남긴다. 겹치면 나중에 켠 것이 남고, 자리가 모자라면 먼저 켠 것부터 끈다.
    /// 저장한 뒤에 물약이 없어지거나 겹치는 규칙이 바뀌었을 수 있어, 읽을 때도 거친다.
    /// </summary>
    public static IReadOnlyList<Potion> Of(IEnumerable<string> ids)
    {
        var kept = new List<Potion>();
        foreach (var potion in ids.Distinct().Select(id => All.FirstOrDefault(potion => potion.Id == id)).OfType<Potion>())
        {
            kept.RemoveAll(other => other.Kinds.Intersect(potion.Kinds).Any());
            if (potion.TakesSlot && kept.Count(other => other.TakesSlot) == Slots) kept.Remove(kept.First(other => other.TakesSlot));
            kept.Add(potion);
        }
        return kept;
    }

    /// <summary>켜거나 끈다.</summary>
    /// <param name="ids">켠 차례대로.</param>
    public static IReadOnlyList<string> Toggle(IReadOnlyList<string> ids, string id) =>
        [.. Of(ids.Contains(id) ? ids.Where(other => other != id) : [.. ids, id]).Select(potion => potion.Id)];

    /// <summary>방어율 무시를 뺀 나머지가 늘리는 데미지. 제한 시간의 평균이다.</summary>
    internal static double Gain(IReadOnlyCollection<Potion> potions, DamageStats stats, int limit)
    {
        var (total, from) = (0d, 0);
        foreach (var until in potions.Select(potion => Math.Min(potion.Minutes, limit)).Append(limit).Distinct().Order())
        {
            total += (until - from) * Multiplier([.. potions.Where(potion => potion.Minutes >= until)], stats);
            from = until;
        }
        return total / limit;
    }

    /// <summary>스탯창의 공격력에는 공격력% 가 이미 들어 있어, 물약의 공마에도 같은 만큼 곱하고 물약의 공격력% 는 거기에 더한다.</summary>
    private static double Multiplier(IReadOnlyCollection<Potion> active, DamageStats stats) =>
        (1 + active.Sum(potion => potion.Attack) * (1 + stats.OwnedAttackPercent / 100) / stats.Attack)
        * (1 + active.Sum(potion => potion.AttackPercent) / (100 + stats.OwnedAttackPercent))
        * (1 + active.Sum(potion => potion.Damage) / (100 + stats.Damage))
        * (1 + active.Sum(potion => potion.CriticalDamage) / (135 + stats.CriticalDamage));

    /// <summary>방어율 무시는 더하지 않고 남은 방어율에 곱한다.</summary>
    internal static double IgnoreWith(IEnumerable<Potion> potions, double owned) =>
        100 - potions.Aggregate(100 - owned, (left, potion) => left * (1 - potion.IgnoreDefence / 100));
}

/// <summary>물약 하나가 데미지를 얼마나 늘리는지 셈할 때 쓰는 스탯. 스탯이 높을수록 같은 물약의 효과가 작다.</summary>
/// <param name="Attack">공격력과 마력 가운데 큰 것. 직업이 쓰는 쪽이 늘 훨씬 크다.</param>
/// <param name="Damage">데미지와 보스 몬스터 데미지의 합(%).</param>
/// <param name="AttackPercent">Attack 에 이미 들어 있는 공격력%나 마력%. 장비를 받지 않았으면 null 이고 가정한 값으로 셈한다.</param>
public sealed record DamageStats(double Attack, double Damage, double CriticalDamage, GearAttackPercent? AttackPercent = null)
{
    internal double OwnedAttackPercent => AttackPercent?.Value ?? GearAttackPercent.Assumed;
}

/// <summary>물약 하나만 먹었을 때 늘어나는 데미지를 칸에 적을 말.</summary>
/// <param name="Text">"+4.0%"나, 셈하지 않은 까닭.</param>
/// <param name="IsCounted">Text 가 늘어나는 정도다.</param>
public sealed record PotionGain(string Text, bool IsCounted)
{
    internal static string Percent(double gain) => $"+{((gain - 1) * 100).ToString("0.0", CultureInfo.InvariantCulture)}%";
}
