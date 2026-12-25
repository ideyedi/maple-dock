using System.Globalization;

namespace MapleDock.Core.Models;

/// <summary>Open API 가 쓰는 한국 시각 기준 날짜.</summary>
public readonly record struct GameDate : IComparable<GameDate>
{
    // 시간대 이름은 기기마다 다를 수 있어 고정된 차이를 쓴다.
    internal static readonly TimeSpan Korea = TimeSpan.FromHours(9);
    private readonly DateOnly date;

    private GameDate(DateOnly date) => this.date = date;

    /// <summary>이 날짜부터 과거 기록을 조회할 수 있다.</summary>
    public static GameDate FirstRecorded { get; } = new(new DateOnly(2023, 12, 21));

    /// <summary>지금 조회할 수 있는 가장 최근 기록 날짜. 전날 기록은 다음 날 02:00 부터 나온다.</summary>
    public static GameDate LatestRecorded(DateTimeOffset now) => Containing(now.AddHours(-2)).AddDays(-1);

    public static GameDate Containing(DateTimeOffset instant) => new(DateOnly.FromDateTime(instant.ToOffset(Korea).DateTime));

    /// <summary>`2026-12-22` 형식. 달력에 없는 날짜는 null.</summary>
    public static GameDate? Parse(string text) =>
        DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
            ? new GameDate(date)
            : null;

    public DateOnly Date => date;

    /// <summary>한국 시각으로 이 날이 시작하는 때.</summary>
    public DateTimeOffset Start => new(date.ToDateTime(TimeOnly.MinValue), Korea);

    public GameDate AddDays(int days) => new(date.AddDays(days));

    /// <summary>이 날이 든 주간 보스의 한 주가 시작한 날. 목요일 0시에 새로 시작한다.</summary>
    public GameDate BossWeekStart() => AddDays(-(((int)date.DayOfWeek - (int)DayOfWeek.Thursday + 7) % 7));

    public int CompareTo(GameDate other) => date.CompareTo(other.date);

    public static bool operator <(GameDate left, GameDate right) => left.CompareTo(right) < 0;
    public static bool operator >(GameDate left, GameDate right) => left.CompareTo(right) > 0;
    public static bool operator <=(GameDate left, GameDate right) => left.CompareTo(right) <= 0;
    public static bool operator >=(GameDate left, GameDate right) => left.CompareTo(right) >= 0;

    public override string ToString() => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}
