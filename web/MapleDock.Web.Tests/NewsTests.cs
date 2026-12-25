using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using MapleDock.Core.Models;
using Microsoft.AspNetCore.Mvc.Testing;

namespace MapleDock.Web.Tests;

public class NewsTests(WebApplicationFactory<Program> factory) : FragmentTests(factory)
{
    private const string Empty = """{"notice-event":{"event_notice":[]},"notice-update":{"update_notice":[]},"notice":{"notice":[]}}""";

    [Fact]
    public async Task 셋을_데스크톱과_같은_글로_그린다()
    {
        var end = DateTimeOffset.UtcNow.AddDays(3);
        var (response, html) = await Post("news", Body(
            new { title = "시험 이벤트", url = "https://maplestory.nexon.com/News/Event/1", date = "2026-01-02T10:00+09:00", date_event_start = "2026-01-03T10:00+09:00", date_event_end = end.ToString("O") },
            new { title = "종료일이 없는 이벤트", url = "https://maplestory.nexon.com/News/Event/2" }));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(["진행 중인 이벤트", "업데이트", "공지"], Values(html, "<h3[^>]*>([^<]*)<"));
        Assert.Equal(["시험 이벤트", "종료일이 없는 이벤트", "시험 업데이트"], Values(html, "news-title\">([^<]*)<"));
        Assert.Equal("D-3", Assert.Single(Values(html, "<strong class=\"number warning\">([^<]*)<")));
        Assert.Contains("종료일은 공지에서 확인", html);
        Assert.Contains("공지가 없습니다", html);
        Assert.Contains(NoticeList.Caution, html);
        Assert.DoesNotContain("data-unreadable", html);
    }

    [Fact]
    public async Task 비었으면_없다고_하고_받지_못했거나_풀리지_않으면_받지_못했다고_한다()
    {
        var (_, empty) = await Post("news", Empty);
        Assert.Equal(["진행 중인 이벤트 공지가 없습니다", "업데이트 공지가 없습니다", "공지가 없습니다"], CardTexts(empty));

        var (response, html) = await Post("news", """{"notice-event":{"events":[]},"notice":{"notice":[]}}""");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(["받지 못했습니다", "받지 못했습니다", "공지가 없습니다"], CardTexts(html));
        // 받은 것 가운데 풀리지 않은 것만 알린다.
        Assert.Equal("notice-event", Assert.Single(Values(html, "data-unreadable=\"([^\"]*)\"")));
    }

    [Fact]
    public async Task 제목의_HTML_은_글자로_적고_넥슨의_주소만_새_창으로_연다()
    {
        var response = await client.PostAsync("/fragments/news", JsonContent.Create(JsonDocument.Parse(Body(
            new { title = "<img src=x onerror=alert(1)>", url = "https://maplestory.nexon.com/News/Event/1?a=\"><b>" },
            new { title = "자바스크립트", url = "javascript:alert(1)" },
            new { title = "다른 사이트", url = "https://example.com/" }))), Cancellation);
        var html = await response.Content.ReadAsStringAsync(Cancellation);
        Assert.DoesNotContain("<img", html);
        Assert.DoesNotContain("<b>", html);
        Assert.DoesNotContain("javascript:", html);
        Assert.DoesNotContain("example.com", html);
        var links = Values(html, "(<a [^>]*>)");
        Assert.Equal(3, links.Count);
        Assert.All(links, link =>
        {
            Assert.Contains("href=\"https://maplestory.nexon.com/", link);
            Assert.Contains("target=\"_blank\" rel=\"noopener noreferrer\"", link);
        });
    }

    [Theory]
    [InlineData("[]", HttpStatusCode.BadRequest), InlineData("null", HttpStatusCode.BadRequest), InlineData("{", HttpStatusCode.BadRequest)]
    public async Task 묶음이_아니면_거절한다(string body, HttpStatusCode status) => Assert.Equal(status, (await Post("news", body)).Response.StatusCode);

    [Fact]
    public async Task 줄이_너무_많으면_그리지_않는다()
    {
        var events = Enumerable.Range(0, Fragments.MaxRows + 1).Select(index => (object)new { title = $"시험 {index}" }).ToArray();
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, (await Post("news", Body(events))).Response.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Post("news", Body(events[1..]))).Response.StatusCode);
    }

    private static List<string> CardTexts(string html) => Values(html, "</h3>\\s*<p class=\"secondary\">([^<]*)<");

    private static string Body(params object[] events) => JsonSerializer.Serialize(new Dictionary<string, object>
    {
        ["notice-event"] = new { event_notice = events },
        ["notice-update"] = new { update_notice = new[] { new { title = "시험 업데이트", url = "https://maplestory.nexon.com/News/Update/1", date = "2026-01-02T10:00+09:00" } } },
        ["notice"] = new { notice = Array.Empty<object>() },
    });
}
