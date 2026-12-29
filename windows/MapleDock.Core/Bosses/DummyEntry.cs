using MapleDock.Core.Models;

namespace MapleDock.Core.Bosses;

/// <summary>허수딜 기록에 사람이 적은 글자. 앞뒤 빈칸만 떼므로 같은지 견주면 같은 측정인지 알 수 있다.</summary>
/// <param name="Damage">총 피해량.</param>
/// <param name="Time">측정 시간.</param>
public sealed record DummyEntry(string Damage, string Time)
{
    public string Damage { get; } = Damage.Trim();
    public string Time { get; } = Time.Trim();

    private long? Total => DummyDamage.ReadTotal(Damage);
    private int? Seconds => DummyDamage.ReadSeconds(Time);

    /// <summary>두 칸이 모두 비었다.</summary>
    public bool IsBlank => Damage.Length == 0 && Time.Length == 0;

    /// <summary>둘 다 읽혔고 너무 작지 않을 때만 있다.</summary>
    public DummyDamage? Record(DummyState? state) =>
        Total is { } total && Seconds is { } seconds && new DummyDamage(total, seconds, state) is { PerSecond: >= DummyDamage.LeastPerSecond } record ? record : null;

    /// <summary>읽은 값 "1조 2345억 · 5분 40초". 하나만 읽혔으면 그것만 적고, 읽은 것이 없으면 null.</summary>
    public string? ReadText =>
        string.Join(" · ", new[] { Total?.ToKoreanGrouped(), Seconds is { } seconds ? DummyDamageModel.TimeText(seconds) : null }.OfType<string>()) is { Length: > 0 } text ? text : null;

    /// <summary>적은 것을 쓸 수 없는 까닭. 빈칸은 아직 적지 않은 것이라 알리지 않는다.</summary>
    public IReadOnlyList<string> Problems =>
    [
        .. new[]
        {
            Total is null && Damage.Length > 0 ? DummyDamageModel.TotalHelp : null,
            Seconds is null && Time.Length > 0 ? DummyDamageModel.TimeHelp : null,
            Total is not null && Seconds is not null && Record(null) is null ? DummyDamageModel.TooSmall : null,
        }.OfType<string>(),
    ];
}
