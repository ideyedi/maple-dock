using System.Globalization;
using MapleDock.Core.Models;

namespace MapleDock.Core.Bosses;

/// <summary>허수딜 기록을 화면에 적을 말로 바꾼다.</summary>
public sealed class DummyDamageModel(DummyDamage record)
{
    public const string TotalHelp = "총 피해량을 알아듣지 못했습니다. 1조 2345억이나 숫자로 적어 주세요.";
    public const string TimeHelp = "측정 시간을 알아듣지 못했습니다. 5분 40초, 5:40, 340초처럼 적어 주세요.";
    public const string TooSmall = "초당 1만도 되지 않습니다. 억이나 조를 빠뜨리지 않았는지 확인해 주세요.";

    /// <summary>실전보다 높은 까닭.</summary>
    public const string Explanation = "노도핑으로 안개 숲 수련장에서 직접 잰 값입니다. 피하거나 쫓아가는 시간이 없어 실전보다 높게 나옵니다.";

    public string PerSecondText { get; } = Label(record.PerSecond);

    /// <summary>개요의 전투력 아래에 적을 한 줄. "내 허수딜 1,500억 · 12월 28일 측정"</summary>
    /// <param name="power">지금 전투력.</param>
    public string LineText(GameDate measuredOn, long? power, GameDate today) =>
        $"내 허수딜 {Label(record.At(power))} · {DayText(measuredOn, today)} 측정";

    /// <summary>"지난번(12월 28일)보다 +12.4%, 전투력은 +5.1%". 시간이 다르면 극딜의 비중이 달라 견주지 않는다.</summary>
    /// <param name="before">바로 앞에 잰 것.</param>
    public string ChangeSince(DummyDamage before, GameDate measuredOn, GameDate today)
    {
        var last = $"지난번({DayText(measuredOn, today)})";
        if (before.Seconds != record.Seconds) return $"{last}과는 측정 시간이 달라 견줄 수 없습니다.";
        var power = before.State?.Power is { } then && record.State?.Power is { } now ? $", 전투력은 {ChangeText(now, then)}" : "";
        return $"{last}보다 {ChangeText(record.PerSecond, before.PerSecond)}{power}";
    }

    /// <summary>"+12.4%", "-3.0%". 반올림해 0 이면 부호가 없다.</summary>
    private static string ChangeText(double now, double then) => ((now / then - 1) * 100).ToString("+#,0.0;-#,0.0;0.0", CultureInfo.InvariantCulture) + "%";

    /// <summary>"12월 28일". 올해가 아니면 해도 적는다. 웹의 dummy-damage.js 와 같다.</summary>
    public static string DayText(GameDate measuredOn, GameDate today) =>
        $"{(measuredOn.Date.Year == today.Date.Year ? "" : $"{measuredOn.Date.Year}년 ")}{measuredOn.Date.Month}월 {measuredOn.Date.Day}일";

    /// <summary>한 줄 옆의 도움말. 도핑을 적용한 값과 거기에 쓴 공격력%, 실전 예상 DPS 를 함께 적는다.</summary>
    public string Help(long? power, DummyDoping doping) => string.Join('\n', new[] { Explanation, ChangeText(power), doping.Text(record.At(power)), doping.TotalText is null ? null : doping.AttackPercentText, doping.ExcludedText, BossCutModel.DpsText(power) is { } expected ? $"{expected} (혼자 잡은 기록에 맞춘 어림값)" : null }.OfType<string>());

    private string? ChangeText(long? power)
    {
        if (power is not > 0) return null;
        if (record.State?.Power is not { } then) return "잴 때의 전투력을 몰라 지금 전투력에 맞춰 고치지 못했습니다.";
        if (Label(record.At(power)) == PerSecondText) return null;
        return $"잰 값은 {PerSecondText}이고, 그 뒤 전투력이 달라져({then.ToKoreanGrouped()} → {power.Value.ToKoreanGrouped()}) 그만큼 고쳤습니다."
            + (IsStale(then, power.Value) ? " 20% 이상 달라졌으니 다시 재서 적어 주세요." : "");
    }

    private static bool IsStale(long then, long now) => Math.Abs((double)now - then) * 5 >= then;

    /// <summary>"1분 30초"</summary>
    public static string TimeText(int seconds) =>
        string.Join(' ', new[] { seconds >= 60 ? $"{seconds / 60}분" : null, seconds % 60 > 0 ? $"{seconds % 60}초" : null }.OfType<string>());

    internal static string Label(double damage) => BossCutModel.PowerLabel(damage, 4, MidpointRounding.AwayFromZero);
}
