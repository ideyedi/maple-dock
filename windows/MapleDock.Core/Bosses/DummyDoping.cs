namespace MapleDock.Core.Bosses;

/// <summary>노도핑으로 잰 허수딜에 물약을 더하면 얼마나 느는가. 켜져 있는 동안의 값이라 지속 시간으로 깎지 않는다.</summary>
/// <param name="state">스탯을 받지 못했으면 null.</param>
public sealed class DummyDoping(IReadOnlyList<Potion> potions, DummyState? state)
{
    /// <summary>안개 숲 수련장의 몬스터에 정해 둔 방어율(%). 공식 기준이 아니라 가장 많이 쓰는 설정이다. 근거는 docs/design.md 에 있다.</summary>
    private const int Defence = 380;

    /// <summary>안개 숲 수련장에서 고를 설정. 다르게 재면 도핑한 값이 맞지 않는다. 한 가지가 두 줄로 나뉘지 않게 안쪽은 줄을 바꾸지 않는 빈칸이다.</summary>
    public static string Settings { get; } = string.Join(" · ", new[] { "보스 몬스터", "레벨 1", $"방어율 {Defence}%", "속성 반감", "HP 무제한", "포스 설정 없음" }.Select(setting => setting.Replace(' ', '\u00a0')));

    public const string PotionRules = $"{BossCutText.PotionChoice} {BossCutText.PotionOrigin}";

    /// <summary>계산 근거. 정해 둔 값과 수치의 출처다.</summary>
    public static string PotionSource { get; } =
        $"{BossCutText.PotionBasis}\n방무는 수련장 방어율 {Defence}%로 계산했습니다. 공식 기준이 아니라 유저들이 많이 쓰는 설정입니다.";

    /// <summary>스탯이 없을 때. 받을 수도 없으면 이것만 보인다.</summary>
    public const string NoState = "스탯이 없어 도핑을 계산하지 못했습니다.";

    /// <summary>가장 짧은 물약보다 짧아 모두 켜져 있다.</summary>
    private const int Minutes = 1;

    /// <summary>방어율 무시가 낮으면 데미지가 거의 들어가지 않아, 방무가 몇 배로 늘리는지는 조금만 달라도 크게 흔들린다.</summary>
    private bool CountsIgnoreDefence => state?.IgnoreDefence is { } owned && BossCut.DefenceFactor(Defence, owned) >= BossCut.LeastLanded;

    private IReadOnlyList<Potion> Counted => [.. potions.Where(IsCounted)];

    private bool IsCounted(Potion potion) => potion.IgnoreDefence == 0 || CountsIgnoreDefence;

    /// <summary>"도핑 적용 1,750억 (노도핑보다 +16.7%)". 셈하지 못하면 그 까닭이고, 켠 물약이 없으면 null.</summary>
    /// <param name="perSecond">노도핑의 초당 데미지.</param>
    public string? Text(double perSecond) =>
        potions.Count == 0 ? null
        : state is null ? $"{NoState} 저장하면 스탯을 받아 계산합니다."
        : state.Damage is not { } stats ? "스탯을 읽지 못해 도핑을 계산하지 못했습니다."
        : TotalText is not { } total ? $"켠 물약: {Excluded}"
        : $"도핑 적용 {DummyDamageModel.Label(perSecond * Gain(Counted, stats))} (노도핑보다 {total})";

    /// <summary>"+16.7%". 켠 물약을 모두 먹으면 늘어나는 정도라 잰 값이 없어도 나온다. 셈한 물약이 없으면 null.</summary>
    public string? TotalText => state?.Damage is { } stats && Counted is { Count: > 0 } counted ? PotionGain.Percent(Gain(counted, stats)) : null;

    /// <summary>켠 것과 상관없이 이 물약 하나만 먹었을 때. 스탯을 모르면 null.</summary>
    public PotionGain? GainOf(Potion potion) =>
        state?.Damage is not { } stats ? null : IsCounted(potion) ? new(PotionGain.Percent(Gain([potion], stats)), true) : new("계산 제외", false);

    /// <summary>물약마다의 숫자가 무엇인지, 없으면 왜 없는지. 고르는 칸의 맨 위에 둔다.</summary>
    public string GainNote =>
        state is null ? "스탯을 받으면 물약마다 얼마나 늘어나는지 나옵니다."
        : state.Damage is null ? "스탯을 읽지 못해 물약마다 얼마나 늘어나는지 계산하지 못했습니다."
        : "숫자는 그 물약 하나만 먹었을 때 늘어나는 데미지입니다. 켜져 있는 동안의 값"
            + (CountsIgnoreDefence ? $"이고, 방무는 방어율 {Defence}%로 계산했습니다." : "입니다. 방무가 붙은 물약은 스탯창의 방어율 무시가 낮아 계산에서 뺐습니다.");

    /// <summary>"장비에서 읽은 공격력% 95%"나 "공격력% 80%로 가정". 스탯을 모르면 null.</summary>
    public string? AttackPercentText => state?.Damage is { } stats ? GearAttackPercent.Text(stats.AttackPercent) : null;

    /// <summary>셈에서 뺀 물약을 적은 한 줄. 없으면 null.</summary>
    public string? ExcludedText =>
        Counted.Count > 0 && potions.Except(Counted).Select(potion => potion.Name).ToList() is { Count: > 0 } names ? $"{string.Join(", ", names)}: {Excluded}" : null;

    private const string Excluded = "스탯창의 방어율 무시가 낮아 계산에서 뺐음";

    private double Gain(IReadOnlyCollection<Potion> active, DamageStats stats) =>
        Potion.Gain(active, stats, Minutes) * (active.Any(potion => potion.IgnoreDefence > 0) && state?.IgnoreDefence is { } owned
            ? BossCut.DefenceFactor(Defence, Potion.IgnoreWith(active, owned)) / BossCut.DefenceFactor(Defence, owned)
            : 1);
}
