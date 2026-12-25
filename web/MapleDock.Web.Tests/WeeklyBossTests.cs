using System.Net;
using MapleDock.Core.Models;
using Microsoft.AspNetCore.Mvc.Testing;

namespace MapleDock.Web.Tests;

/// <summary>주간 보스의 줄. 상태를 가르는 규칙과 글은 데스크톱의 WeeklyBossTests 가 본다.</summary>
public class WeeklyBossTests(WebApplicationFactory<Program> factory) : FragmentTests(factory)
{
    private const string Remaining = """{"boss_contents":[{"content_name":"가","difficulty":"hard","cycle":"bossWeekly"},{"content_name":"나","difficulty":"extreme","cycle":"bossMonthly"}],"weekly_boss_clear_count":7,"weekly_boss_clear_limit_count":12}""";
    private const string Empty = """{"daily_contents":[],"weekly_contents":[],"boss_contents":[]}""";

    [Fact]
    public async Task 줄마다_데스크톱과_같은_글을_온_차례대로_적는다()
    {
        // 2026-12-25 는 금요일이고 이번 주는 24일 0시(한국 시각)에 시작했다.
        var (response, html) = await Post("weekly-boss", Body(
            Schedule("2026-12-25T00:05:00Z", Remaining), Schedule("2026-12-23T15:00:00Z", Remaining, "Failed"), Schedule("2026-12-23T14:59:00Z", Remaining), """{"attempt":"Failed"}""", "{}"));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(["7 / 12", "7 / 12", "", "", ""], Values(html, "weekly-count number\">([^<]*)<"));
        // 수가 있는 줄만 화면 읽기에 그 이름을 붙인다.
        Assert.Equal(["주간 보스 결정석", "주간 보스 결정석"], Values(html, "visually-hidden\">([^<]*)<"));
        Assert.Equal(["오늘 09:05 조회", "12월 24일 00:00 조회", "12월 23일 23:59 조회", "", ""], Values(html, "weekly-time secondary number\">([^<]*)<"));
        Assert.Equal(["가 하드", "가 하드"], Values(html, "<span>([^<]*)<"));
        Assert.Equal(["월간 나 익스트림", "월간 나 익스트림"], Values(html, "weekly-monthly\">([^<]*)<"));
        Assert.Equal(["이번 주가 시작되기 전에 받은 것입니다. 다시 받아 주세요.", "아직 받지 않았습니다"], Values(html, "<span class=\"secondary\">([^<]*)<"));
        Assert.Equal(["받지 못했습니다", "받지 못했습니다"], Values(html, "<span class=\"error\">([^<]*)<"));
        Assert.Equal(["", "old", "old", "", ""], Values(html, "class=\"weekly-row ?([^\"]*)\""));
        Assert.Equal(["0", "0", "2", "2", "2"], Values(html, "data-state=\"([^\"]*)\""));
        Assert.DoesNotContain("data-empty", html);
        Assert.DoesNotContain("data-unreadable", html);
        Assert.DoesNotMatch(InlineCode, html);
    }

    [Fact]
    public async Task 빈_응답과_풀리지_않는_응답을_가려_브라우저가_앞의_것으로_되돌리게_한다()
    {
        var (response, html) = await Post("weekly-boss", Body(Schedule("2026-12-25T00:05:00Z", Empty), Schedule("2026-12-25T00:05:00Z", """{"boss_contents":7}"""), Schedule("2026-12-25T00:05:00Z", Remaining, "Empty")));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var rows = html.Split("<li ")[1..];
        Assert.Equal([(true, false), (false, true), (false, false)], rows.Select(row => (row.Contains("data-empty"), row.Contains("data-unreadable"))));
        Assert.Contains("빈 응답이 왔습니다", rows[0]);
        Assert.Contains("받지 못했습니다", rows[1]);
        Assert.Contains("다시 받은 것이 비어 있어 전에 받은 것을 보입니다", rows[2]);
    }

    [Fact]
    public async Task 보스의_이름은_글자로_적는다()
    {
        var html = await (await client.PostAsync("/fragments/weekly-boss", new StringContent(Body(Schedule("2026-12-25T00:05:00Z", Remaining.Replace("가", "<b>가</b>"))), null, "application/json"), Cancellation)).Content.ReadAsStringAsync(Cancellation);
        Assert.Contains("weekly-count", html);
        Assert.DoesNotContain("<b>", html);
    }

    [Theory]
    [InlineData("[]"), InlineData("null"), InlineData("{}"), InlineData("""{"schedules":[]}"""), InlineData("""{"now":"2026-12-25T06:00:00Z"}"""), InlineData("""{"now":"2026-12-25T06:00:00Z","schedules":null}"""), InlineData("""{"now":"2026-12-25T06:00:00Z","schedules":[null]}"""),
     InlineData("""{"now":"0001-01-01T00:00:00Z","schedules":[]}"""), InlineData("""{"now":"9999-12-31T23:59:59Z","schedules":[]}"""), InlineData("""{"now":"2026-12-25T06:00:00Z","schedules":[{"scheduler":{}}]}"""),
     InlineData("""{"now":"2026-12-25T06:00:00Z","schedules":[{"scheduler":{},"fetched-at":"0001-01-01T00:00:00Z"}]}"""), InlineData("""{"now":"2026-12-25T06:00:00Z","schedules":[{"attempt":"모름"}]}""")]
    public async Task 형식이_다르면_거절한다(string body) => Assert.Equal(HttpStatusCode.BadRequest, (await Post("weekly-boss", body)).Response.StatusCode);

    [Fact]
    public async Task 줄이_너무_많으면_그리지_않는다()
    {
        Assert.Equal(HttpStatusCode.OK, (await Post("weekly-boss", Body([.. Enumerable.Repeat("{}", Fragments.MaxRows)]))).Response.StatusCode);
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, (await Post("weekly-boss", Body([.. Enumerable.Repeat("{}", Fragments.MaxRows + 1)]))).Response.StatusCode);
    }

    /// <summary>수가 드는 글은 0 을 바꿔 채운다. 다른 0 이 섞이면 틀린 수가 된다.</summary>
    [Fact]
    public async Task 화면의_글에_채울_수의_자리가_맞다()
    {
        var html = WebUtility.HtmlDecode(await client.GetStringAsync("/", Cancellation));
        string Text(string name) => Assert.Single(Values(html, $"data-{name}=\"([^\"]*)\""));
        Assert.Equal(WeeklyBossText.Fetch(48), Text("fetch").Replace("0", "48"));
        Assert.Equal(WeeklyBossText.Picked(48), Text("picked").Replace("0", "48"));
        Assert.Equal(WeeklyBossText.PartlyFailed(48), Text("partly-failed-count").Replace("0", "48"));
        Assert.Equal(WeeklyBossText.Progress(48, 48), Text("progress").Replace("0", "48"));
        Assert.Contains("아직 받지 않았습니다", html);
        Assert.Contains(WeeklyBossText.Caution, html);
    }

    private static string Schedule(string fetchedAt, string scheduler, string attempt = "None") => $$"""{"attempt":"{{attempt}}","fetched-at":"{{fetchedAt}}","scheduler":{{scheduler}}}""";

    private static string Body(params string[] schedules) => $$"""{"now":"2026-12-25T06:00:00Z","schedules":[{{string.Join(',', schedules)}}]}""";
}
