using MapleDock.Core.Models;

namespace MapleDock.App.Growth;

/// <summary>전투력 추이의 요약 한 줄. 차트의 선과 같은 색의 점을 앞에 둔다.</summary>
/// <param name="Preset">프리셋 번호를 모르는 날이면 null.</param>
internal sealed record PresetPowerText(int? Preset, string Title, string Text)
{
    /// <summary>프리셋마다 한 줄. 서로 다른 프리셋의 처음과 끝은 견주지 않는다.</summary>
    /// <param name="records">날짜순.</param>
    public static IReadOnlyList<PresetPowerText> From(IReadOnlyList<DailyRecord> records)
    {
        List<PresetPowerText> lines =
        [
            .. PresetPower.From(records).Select(power => new PresetPowerText(
                power.Preset, $"프리셋 {power.Preset}",
                // 좁은 폭에서는 최고 값이 묶음째 다음 줄로 간다.
                $"{power.First.ToKoreanGrouped()} → {power.Last.ToKoreanGrouped()} (최고\u00a0{power.Highest.ToKoreanGrouped().Replace(' ', '\u00a0')})")),
        ];
        if (PresetPower.Unknown(records).Count is > 0 and var days) lines.Add(new(null, "프리셋 모름", $"{days}일"));
        return lines;
    }
}
