using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using MapleDock.Core.Bosses;
using MapleDock.Core.Models;
using Microsoft.AspNetCore.Mvc.Testing;

namespace MapleDock.Web.Tests;

/// <summary>도구의 허수딜 기록과 개요의 한 줄. 읽고 셈하는 규칙은 데스크톱의 DummyDamageTests 가 본다.</summary>
public sealed class DummyDamageTests(WebApplicationFactory<Program> factory) : FragmentTests(factory)
{
    private const string State = """{"power":10000000,"ignoreDefence":90,"damage":{"attack":5000,"damage":400,"criticalDamage":100}}""";
    private static readonly GameDate Today = GameDate.Containing(DateTimeOffset.UtcNow);

    private Task<(HttpResponseMessage Response, string Text)> Draw(string entry) => Post("dummy-damage", new StringContent(entry, Encoding.UTF8, "application/json"));

    private static List<string> Lines(string text) => Values(text, "<p[^>]*>([^<]*)</p>");

    private static bool IsReady(string text) => Values(text, "class=\"dummy-result\"([^>]*)>").Single().Contains("data-ready");

    [Fact]
    public async Task 읽은_값과_초당_데미지와_도핑한_값을_적는다()
    {
        var (response, text) = await Draw($$"""{"damage":"12조","time":"2분","potions":["great-hero","모르는 물약",null,"blue-star"],"state":{{State}}}""");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        // 데미지 10% 는 500 에 더해져 1.02 배다.
        Assert.Equal(["12조 · 2분", "노도핑 DPS", "1,000억", "도핑 적용 1,020억 (노도핑보다 +2.0%)"], Lines(text));
        Assert.Equal(["고급 대영웅|+2.0%", "반짝이는 파란별|허수아비 방어율을 몰라 계산에서 뺐음"], Regex.Matches(text, "<li><span[^>]*>([^<]*)</span><span[^>]*>([^<]*)</span></li>").Select(match => $"{match.Groups[1]}|{match.Groups[2]}"));
        Assert.True(IsReady(text));
        Assert.DoesNotMatch(InlineCode, text);
    }

    /// <summary>받은 스탯은 셈에 쓰는 것만 돌려주어 기록과 함께 두게 한다. 그대로 돌려보내면 같은 값이다.</summary>
    [Fact]
    public async Task 스탯은_쓰는_것만_풀어_돌려준다()
    {
        const string entry = """{"damage":"12조","time":"2:00","potions":["seiram"],""";
        var (_, received) = await Draw($$"""{{entry}}"stat":{{Fixture("stat")}}}""");
        var state = Assert.Single(Values(received, "data-state=\"({.*})\""));
        Assert.Equal(new DummyState(12_345_678, 90, new DamageStats(1_500, 250, 40)), JsonSerializer.Deserialize<DummyState>(state, JsonSerializerOptions.Web));
        Assert.Equal(received, (await Draw($$"""{{entry}}"state":{{state}}}""")).Text);
    }

    [Theory]
    [InlineData("""{"damage":"12조"}""", "12조"), InlineData("""{"time":"90초"}""", "1분 30초"), InlineData("{}")]
    [InlineData("""{"damage":"많이","time":"잠깐"}""", DummyDamageModel.TotalHelp, DummyDamageModel.TimeHelp)]
    [InlineData("""{"damage":"12345","time":"120"}""", "1만 2345 · 2분", DummyDamageModel.TooSmall)]
    public async Task 다_읽히지_않으면_저장하지_못하게_하고_까닭을_적는다(string entry, params string[] lines)
    {
        var (response, text) = await Draw(entry);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(lines, Lines(text));
        Assert.False(IsReady(text));
    }

    [Theory]
    [InlineData(""), InlineData("null"), InlineData("[]"), InlineData("""{"damage":12}"""), InlineData("""{"potions":"seiram"}"""), InlineData("""{"state":{"power":0}}"""), InlineData("""{"state":{"damage":{"attack":0}}}""")]
    public async Task 읽을_수_없는_본문은_거절한다(string entry) => Assert.Equal(HttpStatusCode.BadRequest, (await Draw(entry)).Response.StatusCode);

    private async Task<(string Line, string Help, string Action)> Overview(string dummy, string stat)
    {
        var (response, text) = await Post("overview", Responses(("stat", stat), ("dummy", dummy)));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.DoesNotMatch(InlineCode, text);
        return (Assert.Single(Values(text, "<div class=\"dps\">\\s*<p>([^<]*)</p>")), Assert.Single(Values(text, "id=\"dps-tip\"[^>]*>([^<]*)<button")), Assert.Single(Values(text, "data-act=\"write-dummy\"[^>]*>([^<]*)<")));
    }

    [Fact]
    public async Task 기록이_있으면_개요에_허수딜을_보인다()
    {
        var saved = $$"""{"damage":"12조","time":"2분","potions":["great-hero"],"date":"{{Today}}","state":{"power":12345678} }""";
        var (line, help, action) = await Overview(saved, Fixture("stat"));
        Assert.Equal(($"내 허수딜 1,000억 · {Today.Date.Month}월 {Today.Date.Day}일 측정", "허수딜 고치기"), (line, action));
        Assert.Equal($"{DummyDamageModel.Explanation}\n도핑 적용 1,029억 (노도핑보다 +2.9%)\n실전 예상 DPS 약 130억~170억 (혼자 잡은 기록에 맞춘 어림값)", help);

        // 1234만 5678 ÷ 1000만 의 1.1648 제곱은 1.278 이다.
        (line, help, _) = await Overview(saved.Replace("12345678", "10000000"), Fixture("stat"));
        Assert.StartsWith("내 허수딜 1,278억 · ", line);
        Assert.Contains("잰 값은 1,000억이고, 그 뒤 전투력이 달라져(1000만 → 1234만 5678) 그만큼 고쳤습니다. 20% 이상 달라졌으니", help);
    }

    /// <summary>브라우저에 둔 것이 깨져도 개요는 열린다.</summary>
    [Theory]
    [InlineData("null"), InlineData("[]"), InlineData("{}"), InlineData("\"12조\""), InlineData("""{"damage":12}"""), InlineData("""{"damage":"12조","time":"2분"}"""), InlineData("""{"damage":"12조","time":"2분","date":"어제"}""")]
    [InlineData("""{"damage":"많이","time":"2분","date":"2026-12-28"}"""), InlineData("""{"damage":"12조","time":"2분","date":"2026-12-28","state":{"power":-1}}""")]
    public async Task 깨진_기록은_없는_것으로_친다(string dummy)
    {
        var (line, help, action) = await Overview(dummy, Fixture("stat"));
        Assert.Equal(("실전 예상 DPS 약 130억~170억", BossCutText.Dps, "허수딜 적기"), (line, help, action));
    }

    [Fact]
    public async Task 처음에는_켠_도핑이_없다()
    {
        var html = await client.GetStringAsync("/", Cancellation);
        Assert.Equal(Potion.All.Select(potion => potion.Id).Order(), Values(html, "data-potion=\"([^\"]*)\"").Order());
        Assert.DoesNotMatch("<input[^>]*data-potion[^>]* checked", html);
    }
}
