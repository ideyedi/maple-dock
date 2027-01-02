using System.Globalization;
using System.Text.Json;
using MapleDock.Core.Models;
using MapleDock.Core.OpenApi;

namespace MapleDock.Tests;

public class NoticeListTests
{
    /// <summary>한국 시각 12월 24일 00:30. 세계 표준시로는 아직 23일이다.</summary>
    private static readonly DateTimeOffset Now = DateTimeOffset.Parse("2026-12-23T15:30:00Z", CultureInfo.InvariantCulture);

    [Theory]
    [InlineData("2026-12-23T23:59+09:00", "끝남", false, "12월 17일 ~ 12월 23일 23:59")]
    [InlineData("2026-12-24T00:10+09:00", "끝남", false, "12월 17일 ~ 12월 24일 00:10")]
    [InlineData("2026-12-24T00:00+09:00", "오늘 끝남", true, "12월 17일 ~ 12월 24일")]
    [InlineData("2026-12-24T23:59+09:00", "오늘 끝남", true, "12월 17일 ~ 12월 24일 23:59")]
    [InlineData("2026-12-25T00:00+09:00", "D-1", true, "12월 17일 ~ 12월 25일")]
    [InlineData("2026-12-25T14:59Z", "D-1", true, "12월 17일 ~ 12월 25일 23:59")]
    [InlineData("2026-12-31T23:59+09:00", "D-7", true, "12월 17일 ~ 12월 31일 23:59")]
    [InlineData("2027-01-01T00:00+09:00", "D-8", false, "12월 17일 ~ 2027년 1월 1일")]
    [InlineData("2027-01-13T23:59", "D-20", false, "12월 17일 ~ 2027년 1월 13일 23:59")]
    public void 이벤트의_남은_날과_기간은_기기의_시간대와_관계없이_한국_날짜로_센다(string end, string badge, bool isSoon, string period)
    {
        var row = Assert.Single(Events(Event("시험 이벤트", start: "2026-12-17T10:00+09:00", end: end)).Rows(Now));
        Assert.Equal((badge, isSoon, period), (row.Badge, row.IsSoon, row.DateText));
        Assert.Equal(row, Assert.Single(Events(Event("시험 이벤트", start: "2026-12-17T10:00+09:00", end: end)).Rows(Now.ToOffset(TimeSpan.FromHours(-8)))));
    }

    [Fact]
    public void 해가_바뀐_뒤에는_지난해의_날에_연도를_붙인다()
    {
        var row = Assert.Single(Events(Event("시험 이벤트", start: "2026-12-17T10:00+09:00", end: "2027-01-13T23:59+09:00")).Rows(Now.AddDays(14)));
        Assert.Equal(("2026년 12월 17일 ~ 1월 13일 23:59", "D-6"), (row.DateText, row.Badge));
    }

    [Theory]
    [InlineData("2026-12-24T10:00+09:00", "2026-12-25T23:59+09:00", "시작 전", "12월 24일 ~ 12월 25일 23:59")]
    [InlineData(null, "2026-12-30T00:00+09:00", "D-6", "~ 12월 30일")]
    [InlineData("언젠가", "2026-12-30T00:00+09:00", "D-6", "~ 12월 30일")]
    [InlineData("2026-12-17T10:00+09:00", null, null, "종료일은 공지에서 확인")]
    [InlineData("2026-12-17T10:00+09:00", "상시", null, "종료일은 공지에서 확인")]
    [InlineData("2026-12-17T10:00+09:00", "", null, "종료일은 공지에서 확인")]
    public void 시작_전이거나_날짜를_모르는_이벤트(string? start, string? end, string? badge, string period)
    {
        var row = Assert.Single(Events(Event("시험 이벤트", start: start, end: end)).Rows(Now));
        Assert.Equal((badge, period), (row.Badge, row.DateText));
    }

    [Fact]
    public void 이벤트는_종료일이_가까운_것_모르는_것_끝난_것_차례다()
    {
        var rows = Events(
            Event("끝난 지 오래", end: "2026-12-01T23:59+09:00"),
            Event("어제 끝남", end: "2026-12-23T23:59+09:00"),
            Event("모름, 먼저 등록", registered: "2026-12-10T10:00+09:00"),
            Event("모름, 나중 등록", registered: "2026-12-11T10:00+09:00"),
            Event("다음 달", end: "2027-01-13T23:59+09:00"),
            Event("오늘, 먼저 등록", end: "2026-12-24T23:59+09:00", registered: "2026-12-10T10:00+09:00"),
            Event("오늘, 나중 등록", end: "2026-12-24T23:59+09:00", registered: "2026-12-11T10:00+09:00"),
            Event("시각 없이 오늘", end: "2026-12-24T00:00+09:00")).Rows(Now.AddHours(20));
        Assert.Equal(["시각 없이 오늘", "오늘, 나중 등록", "오늘, 먼저 등록", "다음 달", "모름, 나중 등록", "모름, 먼저 등록", "어제 끝남", "끝난 지 오래"], rows.Select(row => row.Title));
    }

    [Fact]
    public void 업데이트와_공지는_새로_등록한_열_개만_등록일과_함께_보인다()
    {
        var items = Enumerable.Range(1, 12).Select(day => new { title = $"시험 {day}일", url = "https://maplestory.nexon.com/News/1", notice_id = day, date = $"2026-12-{day:D2}T10:00+09:00" });
        foreach (var (section, name) in new[] { (NoticeSection.Updates, "update_notice"), (NoticeSection.Notices, "notice") })
        {
            var rows = Decode(section, JsonSerializer.Serialize(new Dictionary<string, object> { [name] = items })).Rows(Now);
            Assert.Equal(Enumerable.Range(3, 10).Reverse().Select(day => ($"시험 {day}일", $"12월 {day}일", (string?)null)), rows.Select(row => (row.Title, row.DateText, row.Badge)));
        }
        Assert.Equal("", Assert.Single(Decode(NoticeSection.Notices, """{"notice":[{"title":"등록일이 없음"}]}""").Rows(Now)).DateText);
    }

    [Fact]
    public void 지난번에_본_가장_늦은_글보다_뒤에_등록된_것만_새_글이다()
    {
        var seen = Events(Event("하나", registered: "2026-12-17T10:00+09:00"), Event("둘", registered: "2026-12-16T10:00+09:00")).Latest;
        Assert.Equal(DateTimeOffset.Parse("2026-12-17T01:00:00Z", CultureInfo.InvariantCulture), seen);
        // 넥슨의 목록이 늦게 바뀌어, 지난번에 연 것보다 앞서 등록된 글이 이제 왔어도 지난번 목록보다 뒤면 새 글이다.
        var later = Events(
            Event("셋", registered: "2026-12-17T10:01+09:00", end: "2026-12-20T00:00+09:00"),
            Event("넷", registered: "2026-12-18T10:00+09:00", end: "2026-12-25T00:00+09:00"),
            Event("하나", registered: "2026-12-17T10:00+09:00"), Event("등록일을 모름", end: "2026-12-26T00:00+09:00"));
        Assert.Equal([("넷", true), ("등록일을 모름", false), ("하나", false), ("셋", true)], later.Rows(Now, seen).Select(row => (row.Title, row.IsNew)));
        Assert.Equal("새 글 2", NoticeList.NewText(later.Rows(Now, seen)));
        // 처음 연 사람에게는 모두 처음이라 표시하지 않는다.
        Assert.All(later.Rows(Now), row => Assert.False(row.IsNew));
        Assert.Null(NoticeList.NewText(later.Rows(Now)));
        Assert.Null(Events().Latest);
        Assert.Null(Events(Event("등록일을 모름")).Latest);
    }

    /// <summary>카드의 수와 보이는 줄의 "새 글"이 어긋나지 않는다.</summary>
    [Fact]
    public void 새_글은_보이는_줄만_센다()
    {
        var items = Enumerable.Range(1, 12).Select(day => new { title = $"시험 {day}일", date = $"2026-12-{day:D2}T10:00+09:00" });
        var rows = Decode(NoticeSection.Notices, JsonSerializer.Serialize(new { notice = items })).Rows(Now, Now.AddYears(-1));
        Assert.Equal("새 글 10", NoticeList.NewText(rows));
    }

    [Fact]
    public void 목록이_없으면_빈_것이_아니라_형식_오류다()
    {
        Assert.Empty(Events().Rows(Now));
        foreach (var body in new[] { "{}", """{"event_notice":null}""", """{"event_notice":{}}""", """{"notice":[]}""", """{"event_notice":[{"title":3}]}""", """{"event_notice":[{"title":null}]}""" })
        {
            Assert.Throws<JsonException>(() => Decode(NoticeSection.Events, body));
        }
    }

    [Fact]
    public void 제목이_없는_글은_그_줄만_뺀다() =>
        Assert.Equal("시험 이벤트", Assert.Single(Events(Event(null), Event(" "), Event("시험 이벤트")).Rows(Now)).Title);

    [Theory]
    [InlineData("https://maplestory.nexon.com/News/Event/1", true), InlineData("http://maplestory.nexon.com/News/Event/1", true), InlineData("https://nexon.com/", true)]
    [InlineData("https://example.com/", false), InlineData("https://notnexon.com/", false), InlineData("https://nexon.com.example.com/", false), InlineData("https://nexon.com@example.com/", false)]
    [InlineData("javascript:alert(1)", false), InlineData("file:///nexon.com/a", false), InlineData("/News/Event/1", false), InlineData("", false), InlineData(null, false)]
    public void 넥슨의_웹_주소만_연다(string? address, bool isOpened)
    {
        var row = Assert.Single(Events(Event("시험 이벤트", address: address)).Rows(Now));
        Assert.Equal(isOpened ? new Uri(address!) : null, row.Page);
    }

    private static object Event(string? title, string? start = null, string? end = null, string? registered = null, string? address = null) =>
        new { title, url = address, notice_id = 1, date = registered, date_event_start = start, date_event_end = end };

    private static NoticeList Events(params object[] items) => Decode(NoticeSection.Events, JsonSerializer.Serialize(new { event_notice = items }));

    private static NoticeList Decode(NoticeSection section, string body) => Endpoint.Notices(section).Decode(Stub.Utf8(body));
}
