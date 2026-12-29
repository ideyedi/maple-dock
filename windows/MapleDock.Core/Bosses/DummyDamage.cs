using System.Globalization;
using System.Text.RegularExpressions;
using MapleDock.Core.Models;

namespace MapleDock.Core.Bosses;

/// <summary>허수아비를 칠 때의 스탯. 읽지 못한 것은 null 이다.</summary>
/// <param name="Power">전투력.</param>
/// <param name="IgnoreDefence">방어율 무시(%).</param>
public sealed record DummyState(long? Power, double? IgnoreDefence, DamageStats? Damage)
{
    /// <param name="gear">받아 둔 장비. 공격력% 를 읽는 데만 쓴다.</param>
    public static DummyState From(CharacterStat stat, ItemEquipment? gear = null) =>
        new(stat.CombatPower is > 0 and var power ? power : null, CombatState.Number(stat["방어율 무시"]), CombatState.DamageOf(stat, gear));

    /// <summary>공격력% 가 없으면 그것만 채운다.</summary>
    public DummyState Fill(GearAttackPercent? percent) =>
        Damage is { AttackPercent: null } damage ? this with { Damage = damage with { AttackPercent = percent } } : this;

    /// <summary>저장해 둔 것이 우리가 만든 값일 수 없다.</summary>
    internal bool IsBroken => this is { Power: <= 0 } or { Damage.Attack: <= 0 } or { Damage.AttackPercent.Value: not (>= 0 and <= GearAttackPercent.Most) };
}

/// <summary>노도핑으로 허수아비를 친 전투 분석 결과. 사람이 적은 것이다.</summary>
/// <param name="Total">총 피해량.</param>
/// <param name="State">스탯을 받지 못했으면 null.</param>
public sealed partial record DummyDamage(long Total, int Seconds, DummyState? State)
{
    /// <summary>이보다 작으면 억이나 조를 빠뜨린 것으로 본다.</summary>
    public const double LeastPerSecond = 10_000;

    public double PerSecond => (double)Total / Seconds;

    /// <summary>전투력이 power 가 되면 나올 초당 데미지. 칠 때의 전투력을 모르면 잰 값 그대로다.</summary>
    public double At(long? power) => State?.Power is { } then && power is > 0 and var now ? PerSecond * BossCut.Growth(then, now) : PerSecond;

    /// <summary>"1조 2345억 6789만", "1조 2,345억", "1,234,567,890"을 읽는다. 못 읽거나 0 이면 null.</summary>
    public static long? ReadTotal(string? text)
    {
        if (TotalPattern().Match(Compact(text).Replace(",", "")) is not { Success: true } match) return null;
        var total = 0m;
        foreach (var (group, unit) in new[] { ("a", 1e16m), ("b", 1e12m), ("c", 1e8m), ("d", 1e4m), ("e", 1m) })
        {
            if (!match.Groups[group].Success) continue;
            var number = decimal.Parse(match.Groups[group].Value, CultureInfo.InvariantCulture);
            // "1조 23456억"은 어느 한쪽을 잘못 적은 것이다.
            if (total > 0 && number >= 10_000) return null;
            total += number * unit;
        }
        return total is >= 1 and <= long.MaxValue ? (long)total : null;
    }

    /// <summary>"2분", "1분 30초", "1:30", "90초", "90"을 초로 읽는다. 못 읽거나 0 이면 null.</summary>
    public static int? ReadSeconds(string? text)
    {
        if (TimePattern().Match(Compact(text)) is not { Success: true } match) return null;
        var (minutes, seconds) = (Of("m"), Of("s"));
        return match.Groups["m"].Success && seconds >= 60 || minutes * 60 + seconds is 0 ? null : minutes * 60 + seconds;

        int Of(string group) => match.Groups[group] is { Success: true, Value: var value } ? int.Parse(value, CultureInfo.InvariantCulture) : 0;
    }

    private static string Compact(string? text) => string.Concat((text ?? "").Where(letter => !char.IsWhiteSpace(letter)));

    // 자릿수를 막아 decimal 이 넘치지 않는다.
    [GeneratedRegex(@"^(?=.)(?:(?<a>[0-9]{1,8}(?:\.[0-9]{1,8})?)경)?(?:(?<b>[0-9]{1,8}(?:\.[0-9]{1,8})?)조)?(?:(?<c>[0-9]{1,12}(?:\.[0-9]{1,8})?)억)?(?:(?<d>[0-9]{1,15}(?:\.[0-9]{1,4})?)만)?(?<e>[0-9]{1,19})?\z")]
    private static partial Regex TotalPattern();

    [GeneratedRegex(@"^(?:(?<m>[0-9]{1,4})분(?:(?<s>[0-9]{1,2})초)?|(?<m>[0-9]{1,4}):(?<s>[0-9]{2})|(?<s>[0-9]{1,6})초?)\z")]
    private static partial Regex TimePattern();
}
