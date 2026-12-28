using System.Globalization;

namespace MapleDock.Core.Bosses;

/// <summary>노도핑으로 잰 허수딜에 물약을 더하면 얼마나 느는가. 켜져 있는 동안의 값이라 지속 시간으로 깎지 않는다.</summary>
/// <param name="state">스탯을 받지 못했으면 null.</param>
/// <param name="defence">허수아비의 방어율(%). 모르면 방어율 무시 물약을 뺀다.</param>
public sealed class DummyDoping(IReadOnlyList<Potion> potions, DummyState? state, double? defence)
{
    public const string PotionRules = BossCutText.PotionChoice + " 지속 시간은 따지지 않고 모두 켜져 있는 동안의 값입니다.";

    /// <summary>무릉 허수아비의 방어율(%). 확인하지 못해 비워 두었다.</summary>
    public static double? DummyDefence { get; } = null;

    /// <summary>가장 짧은 물약(15분)보다 짧아 모두 켜져 있다.</summary>
    private const int Minutes = 1;

    private readonly IReadOnlyList<Potion> counted = [.. potions.Where(potion => potion.IgnoreDefence == 0 || defence is not null)];

    /// <summary>"도핑 적용 1,750억 (노도핑보다 +16.7%)". 셈하지 못하면 그 까닭이고, 켠 물약이 없으면 null.</summary>
    /// <param name="perSecond">노도핑의 초당 데미지.</param>
    public string? Text(double perSecond) =>
        potions.Count == 0 ? null
        : counted.Count == 0 ? $"켠 물약: {Excluded}"
        : Of(counted) is { } gain ? $"도핑 적용 {DummyDamageModel.Label(perSecond * gain)} (노도핑보다 {Percent(gain)})"
        : state is null ? "스탯이 없어 도핑을 계산하지 못했습니다. 저장하면 스탯을 받아 계산합니다."
        : "스탯을 읽지 못해 도핑을 계산하지 못했습니다.";

    /// <summary>켠 물약마다, 그것이 나머지를 켠 채로 더 늘리는 정도나 셈하지 않은 까닭. 스탯을 모르면 비운다.</summary>
    public IReadOnlyList<(Potion Potion, string Gain, bool IsCounted)> Each =>
    [
        .. potions
            .Select(potion => (Potion: potion, Text: !counted.Contains(potion) ? Excluded : Of(counted) / Of([.. counted.Where(other => other != potion)]) is { } gain ? Percent(gain) : null))
            .Where(item => item.Text is not null)
            .Select(item => (item.Potion, item.Text!, counted.Contains(item.Potion))),
    ];

    /// <summary>셈에서 뺀 물약을 적은 한 줄. 없으면 null.</summary>
    public string? ExcludedText =>
        counted.Count > 0 && potions.Except(counted).Select(potion => potion.Name).ToList() is { Count: > 0 } names ? $"{string.Join(", ", names)}: {Excluded}" : null;

    private const string Excluded = "허수아비 방어율을 몰라 계산에서 뺐음";

    /// <summary>이보다 적게 들어가던 데미지가 몇 배가 되는지는 방어율 무시가 조금만 달라도 크게 흔들린다.</summary>
    private const double LeastLanded = 0.1;

    private double? Of(IReadOnlyCollection<Potion> active)
    {
        if (state?.Damage is not { } stats) return null;
        var gain = Potion.Gain(active, stats, Minutes);
        if (active.All(potion => potion.IgnoreDefence == 0)) return gain;
        if (state.IgnoreDefence is not { } owned || BossCut.DefenceFactor(defence!.Value, owned) is not (>= LeastLanded and var before)) return null;
        return gain * BossCut.DefenceFactor(defence.Value, Potion.IgnoreWith(active, owned)) / before;
    }

    private static string Percent(double gain) => $"+{((gain - 1) * 100).ToString("0.0", CultureInfo.InvariantCulture)}%";
}
