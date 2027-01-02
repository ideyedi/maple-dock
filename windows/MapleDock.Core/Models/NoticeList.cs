using System.Globalization;
using System.Text.Json;

namespace MapleDock.Core.Models;

/// <summary>소식 화면의 카드 하나. 셋이 같은 모양으로 오고 기간은 이벤트에만 있다.</summary>
public sealed class NoticeSection
{
    private readonly string listName;
    private readonly bool hasPeriod;

    private NoticeSection(string name, string listName, string title, string emptyText, bool hasPeriod = false)
    {
        (Name, Title, EmptyText) = (name, title, emptyText);
        this.listName = listName;
        this.hasPeriod = hasPeriod;
    }

    public static NoticeSection Events { get; } = new("notice-event", "event_notice", "진행 중인 이벤트", "진행 중인 이벤트 공지가 없습니다", hasPeriod: true);
    public static NoticeSection Updates { get; } = new("notice-update", "update_notice", "업데이트", "업데이트 공지가 없습니다");
    public static NoticeSection Notices { get; } = new("notice", "notice", "공지", "공지가 없습니다");

    /// <summary>받는 차례.</summary>
    public static IReadOnlyList<NoticeSection> All { get; } = [Events, Updates, Notices];

    /// <summary>넥슨 주소의 이름. 웹은 이 이름으로 응답을 보낸다.</summary>
    public string Name { get; }
    public string Title { get; }
    public string EmptyText { get; }

    /// <summary>목록이 없으면 빈 것이 아니라 형식이 다른 것이다. 제목이 비어 온 글은 뺀다.</summary>
    internal NoticeList Read(JsonElement json)
    {
        var notices = json.Items(listName, Notice.Read);
        List<Notice> titled = [.. notices.Where(notice => notice.Title.Length > 0)];
        // 하나도 보일 수 없는 것을 공지가 없다고 적지 않는다.
        if (notices.Count > 0 && titled.Count == 0) throw new JsonException($"{listName}: 제목이 없음");
        return new NoticeList(hasPeriod, titled);
    }
}

/// <summary>홈페이지에 최근 올라온 글. 넥슨은 종류마다 20개까지 주고 쪽을 넘길 수 없다.</summary>
public sealed class NoticeList
{
    public const string Subtitle = "메이플스토리 홈페이지의 이벤트와 공지";
    public const string NotReceived = "받지 못했습니다";
    /// <summary>한 종류만의 오류일 때 위에 적는 알림. 까닭의 문구는 캐릭터를 부를 때의 것이라 쓰지 않는다.</summary>
    public const string PartlyFailed = "받지 못한 소식이 있습니다. 잠시 뒤 다시 시도해 주세요.";
    public const string StillRecent = "받은 지 15분이 안 돼 다시 부르지 않았습니다.";
    public const string Caution = "최근 올라온 이벤트 공지 20개까지만 보입니다. 보상 교환 기한은 이벤트 기간과 다를 수 있고, 새 공지나 고친 내용이 아직 없을 수 있으니 홈페이지에서 확인하세요.";
    public static Uri HomePage { get; } = new("https://maplestory.nexon.com/News/Event");

    /// <summary>기간이 없는 글은 최근 것부터 이만큼만 보인다.</summary>
    private const int Shown = 10;

    private readonly bool hasPeriod;
    /// <summary>새로 등록한 것부터. 등록일을 모르는 것은 뒤에 있다.</summary>
    private readonly IReadOnlyList<Notice> notices;

    internal NoticeList(bool hasPeriod, IReadOnlyList<Notice> notices)
    {
        this.hasPeriod = hasPeriod;
        this.notices = [.. notices.OrderByDescending(notice => notice.RegisteredAt)];
    }

    /// <summary>가장 늦은 등록 시각. 새 글은 시계가 아니라 지난번에 본 목록의 이것과 견준다. 넥슨의 목록이 늦게 바뀌어도 그사이의 글을 놓치지 않는다. 빈 목록이면 null.</summary>
    public DateTimeOffset? Latest => notices is [var first, ..] ? first.RegisteredAt : null;

    /// <summary>카드 제목에 붙일 새 글의 수. 보이는 줄만 세고, 없으면 null.</summary>
    public static string? NewText(IReadOnlyList<NoticeRow> rows) => rows.Count(row => row.IsNew) is > 0 and var count ? $"{NoticeRow.NewText} {count}" : null;

    /// <summary>화면에 놓을 줄. 남은 날은 지금에 따라 달라져 그릴 때마다 센다.</summary>
    /// <param name="seen">지난번에 본 목록의 <see cref="Latest"/>. 본 적이 없으면 null 이고 새 글로 표시하지 않는다.</param>
    /// <remarks>이벤트는 종료일이 가까운 것, 종료일을 모르는 것, 끝난 것 차례이고, 같으면 새로 등록한 것부터다.</remarks>
    public IReadOnlyList<NoticeRow> Rows(DateTimeOffset now, DateTimeOffset? seen = null) => hasPeriod
        ? [.. notices.OrderBy(notice => notice.HasEnded(now) ? 2 : notice.EndsAt is null ? 1 : 0)
            .ThenBy(notice => (notice.HasEnded(now) ? -1 : 1) * (notice.EndsAt?.UtcTicks ?? 0))
            .Select(notice => notice.EventRow(now) with { IsNew = notice.RegisteredAt > seen })]
        : [.. notices.Take(Shown).Select(notice => new NoticeRow(notice.Title, notice.Page, notice.RegisteredAt is { } at ? Notice.DateText(at, now) : "", IsNew: notice.RegisteredAt > seen))];
}

/// <summary>소식의 한 줄.</summary>
/// <param name="Page">홈페이지의 글. 넥슨의 주소가 아니면 null 이고 글자로만 보인다.</param>
/// <param name="DateText">이벤트면 기간, 아니면 등록일. 모르면 빈칸.</param>
/// <param name="Badge">이벤트가 끝날 때까지 남은 날. 모르면 null.</param>
/// <param name="IsSoon">7일 안에 끝난다.</param>
/// <param name="IsNew">지난번에 연 뒤에 등록됐다.</param>
public sealed record NoticeRow(string Title, Uri? Page, string DateText, string? Badge = null, bool IsSoon = false, bool IsNew = false)
{
    public const string NewText = "새 글";

    /// <summary>화면 읽기가 읽는 이름.</summary>
    public string AccessibleName => IsNew ? $"{NewText} {Title}" : Title;
}

internal sealed record Notice(string Title, Uri? Page, DateTimeOffset? RegisteredAt, DateTimeOffset? StartsAt, DateTimeOffset? EndsAt)
{
    public static Notice Read(JsonElement json) => new(
        json.OptionalText("title")?.Trim() ?? "",
        json.OptionalUri("url") is { } page && IsNexon(page) ? page : null,
        ReadTime(json, "date"),
        ReadTime(json, "date_event_start"),
        ReadTime(json, "date_event_end"));

    /// <summary>응답의 주소를 그대로 열므로 넥슨의 웹 주소만 받는다.</summary>
    private static bool IsNexon(Uri page) =>
        (page.Scheme == Uri.UriSchemeHttps || page.Scheme == Uri.UriSchemeHttp)
        && (page.Host == "nexon.com" || page.Host.EndsWith(".nexon.com", StringComparison.Ordinal));

    /// <summary>없거나 읽히지 않으면 null.</summary>
    private static DateTimeOffset? ReadTime(JsonElement json, string name) => ItemExpiry.Read(json, name)?.At;

    public bool HasEnded(DateTimeOffset now) => EndsAt is { } end && ItemExpiry.EndOf(end) <= now;

    public NoticeRow EventRow(DateTimeOffset now)
    {
        var period = EndsAt is { } end
            ? $"{(StartsAt is { } start ? DateText(start, now) + " " : "")}~ {DateText(end, now)}{(HasTime(end) ? InKorea(end).ToString(" HH:mm", CultureInfo.InvariantCulture) : "")}"
            : "종료일은 공지에서 확인";
        if (HasEnded(now)) return new NoticeRow(Title, Page, period, "끝남");
        if (StartsAt > now) return new NoticeRow(Title, Page, period, "시작 전");
        if (EndsAt is not { } last) return new NoticeRow(Title, Page, period);
        var days = DaysLeft(last, now);
        return new NoticeRow(Title, Page, period, days == 0 ? "오늘 끝남" : $"D-{days}", days <= 7);
    }

    /// <summary>한국 날짜로 `12월 17일`. 올해가 아니면 연도를 붙인다.</summary>
    public static string DateText(DateTimeOffset at, DateTimeOffset now) =>
        InKorea(at).ToString(InKorea(at).Year == InKorea(now).Year ? "M월 d일" : "yyyy년 M월 d일", CultureInfo.InvariantCulture);

    private static int DaysLeft(DateTimeOffset end, DateTimeOffset now) => GameDate.Containing(end).Date.DayNumber - GameDate.Containing(now).Date.DayNumber;

    private static bool HasTime(DateTimeOffset at) => InKorea(at).TimeOfDay != TimeSpan.Zero;

    private static DateTimeOffset InKorea(DateTimeOffset at) => at.ToOffset(GameDate.Korea);
}
