using MapleDock.App.Shared;
using MapleDock.Core.Models;

namespace MapleDock.App.Growth;

/// <summary>성장 탭의 레벨과 하루 성장량 요약, 다음 레벨 예상. 웹도 이 파일을 쓴다.</summary>
internal static class GrowthText
{
    /// <param name="records">날짜순.</param>
    public static string Level(IReadOnlyList<DailyRecord> records) =>
        records.Where(record => DailyGrowth.Height(record) is not null).ToList() is { Count: > 0 } levels
            ? $"{Of(levels[0])} → {Of(levels[^1])}"
            : "기록 없음";

    /// <param name="records">날짜순.</param>
    /// <param name="growth">같은 기간의 하루 성장량. 없으면 빈 글이다.</param>
    public static string Daily(IReadOnlyList<DailyRecord> records, IReadOnlyList<DailyGrowth> growth) => growth.Count > 0
        ? $"하루 평균 {Signed(growth.Average(item => item.Levels))}, 최고 {Signed(growth.Max(item => item.Levels))} (기간 합계 {Signed(DailyGrowth.Total(records, growth))})"
        : "";

    /// <returns>예상할 수 없으면 null.</returns>
    public static string? Forecast(LevelForecast? forecast) => forecast is null
        ? null
        : $"최근 속도면 {(forecast.Soonest == forecast.Latest ? $"{forecast.Latest}일쯤" : $"{forecast.Soonest}~{forecast.Latest}일")} 뒤 Lv.{forecast.Level}";

    private static string Of(DailyRecord record) => $"Lv.{record.Level} {GameDateText.ExperienceRate(record.ExperienceRate ?? 0)}%";

    /// <summary>레벨 0.12 를 "+12.0%"로.</summary>
    private static string Signed(double levels)
    {
        var text = GameDateText.DecimalOne(Math.Abs(levels * 100));
        return $"{(levels < 0 && text != "0.0" ? "-" : "+")}{text}%";
    }
}
