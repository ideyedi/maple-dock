using System.Globalization;

namespace MapleDock.Core.Bosses;

/// <summary>노도핑으로 잰 허수딜에 물약을 더하면 얼마나 느는가. 켜져 있는 동안의 값이라 지속 시간으로 깎지 않는다.</summary>
/// <param name="state">스탯을 받지 못했으면 null.</param>
public sealed class DummyDoping(IReadOnlyList<Potion> potions, DummyState? state)
{
    /// <summary>안개 숲 수련장의 몬스터에 정해 둔 방어율(%). 공식 기준이 아니라 가장 많이 쓰는 설정이다. 근거는 docs/design.md 에 있다.</summary>
    private const int Defence = 380;

    /// <summary>안개 숲 수련장에서 고를 설정. 다르게 재면 도핑한 값이 맞지 않는다. 한 가지가 두 줄로 나뉘지 않게 안쪽은 줄을 바꾸지 않는 빈칸이다.</summary>
    public static string Settings { get; } = string.Join(" · ", new[] { "보스 몬스터", "레벨 1", $"방어율 {Defence}%", "속성 반감", "HP 무제한", "포스 설정 없음" }.Select(setting => setting.Replace(' ', '\u00a0')));

    public const string PotionRules = BossCutText.PotionChoice + " 지속 시간은 따지지 않고 모두 켜져 있는 동안의 값입니다.";

    /// <summary>가장 짧은 물약보다 짧아 모두 켜져 있다.</summary>
    private const int Minutes = 1;

    /// <summary>방어율 무시가 낮으면 데미지가 거의 들어가지 않아, 물약이 몇 배로 늘리는지는 조금만 달라도 크게 흔들린다.</summary>
    private readonly IReadOnlyList<Potion> counted =
        [.. potions.Where(potion => potion.IgnoreDefence == 0 || state?.IgnoreDefence is { } owned && BossCut.DefenceFactor(Defence, owned) >= BossCut.LeastLanded)];

    /// <summary>"도핑 적용 1,750억 (노도핑보다 +16.7%)". 셈하지 못하면 그 까닭이고, 켠 물약이 없으면 null.</summary>
    /// <param name="perSecond">노도핑의 초당 데미지.</param>
    public string? Text(double perSecond) =>
        potions.Count == 0 ? null
        : state is null ? "스탯이 없어 도핑을 계산하지 못했습니다. 저장하면 스탯을 받아 계산합니다."
        : state.Damage is not { } stats ? "스탯을 읽지 못해 도핑을 계산하지 못했습니다."
        : counted.Count == 0 ? $"켠 물약: {Excluded}"
        : $"도핑 적용 {DummyDamageModel.Label(perSecond * Gain(counted, stats))} (노도핑보다 {Percent(Gain(counted, stats))})";

    /// <summary>켠 물약마다, 그것이 나머지를 켠 채로 더 늘리는 정도나 셈하지 않은 까닭. 스탯을 모르면 비운다.</summary>
    public IReadOnlyList<(Potion Potion, string Gain, bool IsCounted)> Each => state?.Damage is not { } stats ? [] :
    [
        .. potions.Select(potion => counted.Contains(potion)
            ? (potion, Percent(Gain(counted, stats) / Gain([.. counted.Where(other => other != potion)], stats)), true)
            : (potion, Excluded, false)),
    ];

    /// <summary>셈에서 뺀 물약을 적은 한 줄. 없으면 null.</summary>
    public string? ExcludedText =>
        counted.Count > 0 && potions.Except(counted).Select(potion => potion.Name).ToList() is { Count: > 0 } names ? $"{string.Join(", ", names)}: {Excluded}" : null;

    private const string Excluded = "스탯창의 방어율 무시가 낮아 계산에서 뺐음";

    private double Gain(IReadOnlyCollection<Potion> active, DamageStats stats) =>
        Potion.Gain(active, stats, Minutes) * (active.Any(potion => potion.IgnoreDefence > 0) && state?.IgnoreDefence is { } owned
            ? BossCut.DefenceFactor(Defence, Potion.IgnoreWith(active, owned)) / BossCut.DefenceFactor(Defence, owned)
            : 1);

    private static string Percent(double gain) => $"+{((gain - 1) * 100).ToString("0.0", CultureInfo.InvariantCulture)}%";
}
