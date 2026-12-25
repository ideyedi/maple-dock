using System.Globalization;
using MapleDock.Core.Models;

namespace MapleDock.App.Shared;

internal static class GameDateText
{
    private static readonly string[] Weekdays = ["일", "월", "화", "수", "목", "금", "토"];

    /// <summary>26.12.21</summary>
    public static string ShortText(this GameDate date) =>
        $"{date.Date.Year % 100}.{date.Date.Month}.{date.Date.Day}";

    /// <summary>2026년 12월 21일 (월)</summary>
    public static string LongText(this GameDate date) =>
        $"{date.Date.Year}년 {date.Date.Month}월 {date.Date.Day}일 ({Weekdays[(int)date.Date.DayOfWeek]})";

    /// <summary>2026년 12월 21일 14:30</summary>
    public static string LocalTimeText(this DateTimeOffset instant)
    {
        var local = instant.ToLocalTime();
        return $"{local.Year}년 {local.Month}월 {local.Day}일 {local.Hour:D2}:{local.Minute:D2}";
    }

    /// <summary>비율 표시. 예: 12.3%</summary>
    public static string PercentText(int count, int total) =>
        $"{(double)count / Math.Max(total, 1) * 100.0:0.0}%";

    /// <summary>경험치 비율. 레벨이 오르기 전에는 반올림해도 100.0 으로 적지 않는다.</summary>
    public static string ExperienceRate(double rate) => DecimalOne(rate < 100 ? Math.Min(rate, 99.9) : rate);

    public static string DecimalOne(double value) => value.ToString("0.0", CultureInfo.InvariantCulture);
}
