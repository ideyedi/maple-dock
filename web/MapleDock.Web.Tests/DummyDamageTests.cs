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

    /// <summary>공격력 +10% 잠재 하나뿐인 장비.</summary>
    private const string Gear = """{"item_equipment":[{"item_equipment_slot":"모자","item_name":"가","potential_option_grade":"레어","potential_option_1":"공격력 +10%"}]}""";

    /// <summary>고르는 칸 앞까지, 결과의 줄.</summary>
    private static List<string> Lines(string text) => Values(text[..text.IndexOf("class=\"potions\"", StringComparison.Ordinal)], "<p[^>]*>([^<]*)</p>");

    /// <summary>칸에 적은 것. 태그를 빼고 빈칸을 하나로 줄인다.</summary>
    private static string Cell(string text, string id) =>
        Regex.Replace(Regex.Replace(Assert.Single(Values(text, $"(?s)data-potion=\"{id}\".*?class=\"potion-text\">(.*?)</label>")), "<[^>]*>", " "), @"\s+", " ").Trim();

    private static string? Total(string text) => Values(text, "class=\"potions\" data-total=\"([^\"]*)\"").SingleOrDefault();

    private static bool AsksToReceive(string text) => text.Contains("data-act=\"receive\"");

    private static DummyState? StateOf(string text) => Values(text, "data-state=\"({.*})\"").SingleOrDefault() is { } json ? JsonSerializer.Deserialize<DummyState>(json, JsonSerializerOptions.Web) : null;

    private static bool IsReady(string text) => Values(text, "class=\"dummy-result\"([^>]*)>").Single().Contains("data-ready");

    [Fact]
    public async Task 읽은_값과_초당_데미지와_도핑한_값을_적는다()
    {
        var (response, text) = await Draw($$"""{"damage":"12조","time":"2분","potions":["great-hero","모르는 물약",null,"blue-star"],"state":{{State}}}""");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        // 데미지 10% 는 500 에 더해져 1.02 배다.
        Assert.Equal(["12조 · 2분", "노도핑 DPS", "1,000억", "도핑 적용 1,145억 (노도핑보다 +14.5%)", "공격력% 80%로 가정"], Lines(text));
        Assert.Equal(("고급 대영웅 +2.0% 데미지 10%", "반짝이는 파란별 +12.3% 방무 20%"), (Cell(text, "great-hero"), Cell(text, "blue-star")));
        Assert.Equal("+14.5%", Total(text));
        Assert.True(IsReady(text));
        Assert.DoesNotMatch(InlineCode, text);
    }

    /// <summary>앞의 기록이 깨졌어도 적은 것은 셈한다.</summary>
    [Theory]
    [InlineData("""{"damage":"10조","time":"120초","date":"2025-12-28","state":{"power":8000000}}""", "지난번(2025년 12월 28일)보다 +20.0%, 전투력은 +25.0%")]
    [InlineData("""{"damage":"10조","time":"2분","date":"2025-12-28"}""", "지난번(2025년 12월 28일)보다 +20.0%")]
    [InlineData("""{"damage":"10조","time":"3분","date":"2025-12-28"}""", "지난번(2025년 12월 28일)과는 측정 시간이 달라 견줄 수 없습니다.")]
    [InlineData("null", null), InlineData("3", null), InlineData("[]", null), InlineData("{}", null), InlineData("""{"damage":"10조","time":"2분","date":"어제"}""", null), InlineData("""{"damage":"10조","time":"2분","date":"2025-12-28","state":{"power":-1}}""", null)]
    public async Task 바로_앞의_기록과_견준다(string before, string? expected)
    {
        var (response, text) = await Draw($$"""{"damage":"12조","time":"2분","state":{{State}},"before":{{before}}}""");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(["12조 · 2분", "노도핑 DPS", "1,000억", .. expected is null ? Array.Empty<string>() : [expected]], Lines(text));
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

    [Fact]
    public async Task 장비를_함께_보내면_공격력_퍼센트도_풀어_돌려준다()
    {
        var (_, received) = await Draw($$"""{"damage":"12조","time":"2분","potions":["honor"],"stat":{{Fixture("stat")}},"item-equipment":{{Gear}}}""");
        Assert.Equal(new DummyState(12_345_678, 90, new DamageStats(1_500, 250, 40, new GearAttackPercent(10, false))), StateOf(received));
        Assert.Contains("장비에서 읽은 공격력% 10%", Lines(received));
        Assert.False(AsksToReceive(received));
        // 0% 는 읽은 값이지 없는 것이 아니다.
        var (_, none) = await Draw($$"""{"stat":{{Fixture("stat")}},"item-equipment":{{Gear.Replace("공격력 +10%", "점프력 +10%")}}}""");
        Assert.Equal(0, StateOf(none)?.Damage?.AttackPercent?.Value);
        Assert.Contains("장비에서 읽은 공격력% 0%", none);
        Assert.False(AsksToReceive(none));
        // 전에 저장한 기록에는 공격력%만 채우고 그때의 스탯은 둔다.
        var (_, filled) = await Draw($$"""{"state":{{State}},"stat":{{Fixture("stat")}},"item-equipment":{{Gear}}}""");
        Assert.Equal(new DummyState(10_000_000, 90, new DamageStats(5_000, 400, 100, new GearAttackPercent(10, false))), StateOf(filled));
    }

    [Fact]
    public async Task 피해량이_없어도_칸마다_증가율을_보인다()
    {
        var (response, text) = await Draw($$"""{"potions":["great-hero"],"stat":{{Fixture("stat")}}}""");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Empty(Lines(text));
        Assert.False(IsReady(text));
        Assert.Equal("+2.9%", Total(text));
        Assert.All(Potion.All, potion => Assert.Matches(@" \+\d+\.\d%| · 계산 제외$", Cell(text, potion.Id)));
        // 장비가 없으면 가정했다고 밝히고, 받을 수 있게 한다.
        Assert.Contains("공격력% 80%로 가정", text);
        Assert.True(AsksToReceive(text));
        Assert.Contains(DummyDoping.PotionSource, WebUtility.HtmlDecode(text));
    }

    [Fact]
    public async Task 스탯이_없으면_숫자_없이_받는_버튼을_둔다()
    {
        var (_, text) = await Draw("""{"potions":["honor"]}""");
        Assert.Null(StateOf(text));
        Assert.True(AsksToReceive(text));
        Assert.True(string.IsNullOrEmpty(Total(text)));
        Assert.All(Potion.All, potion => Assert.DoesNotMatch(@"\+\d+\.\d%", Cell(text, potion.Id)));
        // 그림이 없는 물약이 없고, 그림은 우리 것이거나 CSP 가 허락한 곳의 것이다.
        var addresses = Values(text, "<img src=\"([^\"]*)\"");
        Assert.Equal(Potion.All.Count, addresses.Count);
        foreach (var address in addresses.Where(address => !address.StartsWith("https://open.api.nexon.com/static/maplestory/", StringComparison.Ordinal)))
        {
            using var picture = await client.GetAsync($"/{address.TrimStart('/')}", Cancellation);
            Assert.Equal((HttpStatusCode.OK, "image/png"), (picture.StatusCode, picture.Content.Headers.ContentType?.MediaType));
        }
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
    [InlineData("-1"), InlineData("1001"), InlineData("1e999"), InlineData("\"NaN\"")]
    public async Task 터무니없는_공격력_퍼센트는_거절한다(string percent) =>
        Assert.Equal(HttpStatusCode.BadRequest, (await Draw(State.Insert(State.Length - 2, $$""","attackPercent":{"value":{{percent}},"isMagic":false}""").Insert(0, "{\"state\":") + "}")).Response.StatusCode);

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
        Assert.Equal($"{DummyDamageModel.Explanation}\n도핑 적용 1,029억 (노도핑보다 +2.9%)\n공격력% 80%로 가정\n실전 예상 DPS 약 130억~170억 (혼자 잡은 기록에 맞춘 어림값)", help);

        // 1234만 5678 ÷ 1000만 의 1.1648 제곱은 1.278 이다.
        (line, help, _) = await Overview(saved.Replace("12345678", "10000000"), Fixture("stat"));
        Assert.StartsWith("내 허수딜 1,278억 · ", line);
        Assert.Contains("잰 값은 1,000억이고, 그 뒤 전투력이 달라져(1000만 → 1234만 5678) 그만큼 고쳤습니다. 20% 이상 달라졌으니", help);
    }

    /// <summary>개요는 장비를 부르지 않는다. 기록에 읽어 둔 공격력%가 있으면 허수딜 기록과 같은 값이 나와야 한다.</summary>
    [Theory]
    [InlineData("""{"value":30,"isMagic":true}""", "장비에서 읽은 마력% 30%"), InlineData("""{"value":0,"isMagic":false}""", "장비에서 읽은 공격력% 0%"), InlineData("null", "공격력% 80%로 가정")]
    public async Task 개요도_기록에_저장한_공격력_퍼센트로_셈한다(string percent, string expected)
    {
        var saved = $$"""{"damage":"12조","time":"2분","potions":["honor"],"date":"{{Today}}","state":{"power":12345678,"ignoreDefence":90,"damage":{"attack":1500,"damage":250,"criticalDamage":40,"attackPercent":{{percent}}} } }""";
        var lines = Lines((await Draw(saved)).Text);
        Assert.Equal(expected, lines[^1]);
        var (_, help, _) = await Overview(saved, Fixture("stat"));
        Assert.Contains($"\n{lines[^2]}\n{expected}\n", help);

        // 받아 둔 장비가 있으면 그것이 새것이다.
        var (_, text) = await Post("overview", Responses(("stat", Fixture("stat")), ("dummy", saved), ("item-equipment", Gear)));
        Assert.Contains("\n장비에서 읽은 공격력% 10%\n", text);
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

    /// <summary>첫 화면에 실으면 압축해 45KB 라는 한도를 넘는다.</summary>
    [Fact]
    public async Task 물약_칸은_첫_화면에_싣지_않고_조각에_모두_둔다()
    {
        Assert.DoesNotContain("data-potion", await client.GetStringAsync("/", Cancellation));
        var (_, text) = await Draw("{}");
        Assert.Equal(Potion.All.Select(potion => potion.Id).Order(), Values(text, "data-potion=\"([^\"]*)\"").Order());
        Assert.DoesNotMatch("<input[^>]*data-potion[^>]* checked", text);
    }
}
