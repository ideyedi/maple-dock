using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using MapleDock.Core.Models;
using Microsoft.AspNetCore.Mvc.Testing;

namespace MapleDock.Web.Tests;

public sealed class UnionTests(WebApplicationFactory<Program> factory) : FragmentTests(factory)
{
    private const string Level = """{"union_level":8500,"union_grade":"시험 등급"}""";
    private const string Raider = """
        {"use_preset_no":2,"union_state_stat":["STR 7 증가"],"union_raider_stat":["INT 420 증가","적 공격마다 70%의 확률로 순수 HP의 8% 회복"],
         "union_state_stat_preset":[{"preset_no":1,"union_state_stat":["STR 5 증가","방어율 무시 3% 증가"]},{"preset_no":2,"union_state_stat":["STR 7 증가"]},{"preset_no":3,"union_state_stat":[]}]}
        """;
    private const string Champion = """{"champion_badge_total_info":[{"stat":"올스탯 40, 최대 HP/MP 2000 증가"}]}""";

    private static string Artifact(string remaining = "3") => $$"""
        {"use_preset_no":1,"union_artifact_effect":[{"name":"올스탯 15 증가","level":1}],"union_artifact_remain_ap":9,
         "union_artifact_preset_1":{"union_artifact_effect":[{"name":"올스탯 15 증가","level":1}],"union_artifact_remain_ap":{{remaining}} } }
        """;

    private static readonly (string Name, string Response)[] All = [("union", Level), ("union-raider", Raider), ("union-artifact", Artifact()), ("union-champion", Champion)];

    /// <summary>넘긴 것을 모두 한국 시각 12월 25일 14시 3분에 받았다.</summary>
    private static string Received(params (string Name, string Response)[] union) => Timed([.. union.Select(entry => (entry.Name, entry.Response, "2026-12-25T05:03:00.000Z"))]);

    private static string Timed(params (string Name, string Response, string At)[] union) => Responses(
        [.. union.Select(entry => (entry.Name, entry.Response)), ("union-fetched-at", $"{{{string.Join(',', union.Select(entry => $"\"{entry.Name}\":\"{entry.At}\""))}}}")]);

    private async Task<string> Draw(string json)
    {
        var (response, text) = await Post("loadout", json);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.DoesNotMatch(InlineCode, text);
        return text;
    }

    private static string Words(string html) => Regex.Replace(html, "(<[^>]*>|\\s)+", " ").Trim();

    /// <summary>유니온 구역의 글.</summary>
    private static string Union(string text) => Words(Assert.Single(Values(text, "(<section class=\"union\">(?s:.*?)</section>)")));

    [Fact]
    public async Task 받기_전에는_버튼과_설명만_둔다()
    {
        var text = await Draw(Responses(("set-effect", """{"set_effect":[{"set_name":"가","total_set_count":1,"set_effect_info":[],"set_option_full":[]}]}""")));
        Assert.Equal($"{UnionText.Title} API 키 넣기 {UnionText.Fetch} {UnionText.NotLoaded} 유니온은 넥슨을 네 번 더 불러야 해 내 API 키로만 받습니다.", Union(text));
        Assert.Contains($"id=\"fetch-union\" class=\"number own-key\" data-loading=\"{UnionText.Loading}\"", text);
    }

    [Fact]
    public async Task 넷을_데스크톱과_같은_차례와_글로_그린다()
    {
        var text = await Draw(Received(All));
        Assert.Equal(
            "유니온 레벨 8,500 · 시험 등급 12월 25일 14:03 조회 API 키 넣기 유니온 받기 · 호출 4건"
            + " 유니온 스탯 프리셋 1 STR 증가 5 방어율 무시 증가 3% 프리셋 2 적용 중 STR 증가 7 방어율 무시 증가 - 비어 온 프리셋: 3번"
            + " 공격대원 효과 INT 420 증가 적 공격마다 70%의 확률로 순수 HP의 8% 회복"
            + " 아티팩트 효과 아티팩트 AP 3 남음 프리셋 1 적용 중 올스탯 증가 15 · Lv.1"
            + " 챔피언 휘장 효과 합계 올스탯 40, 최대 HP/MP 2000 증가",
            Union(text));
        Assert.Equal(["", "active", "active"], Values(text, "<li class=\"panel tile loadout-card ([^\"]*)\">"));
        Assert.Equal(["방어율 무시 증가 -"], Values(text, "<li class=\"secondary\">(.*?)</li>").Select(Words));
        // 세팅 셋을 받지 못했어도 유니온은 보인다.
        Assert.Contains($"<p class=\"secondary\">{Loadout.NotLoadedText}</p>", text);
        Assert.DoesNotContain("data-unreadable", text);
    }

    [Theory]
    [InlineData("3", "<span class=\"number warning\">아티팩트 AP 3 남음</span>"), InlineData("0", null), InlineData("null", "<span class=\"number warning\">아티팩트 AP 9 남음</span>")]
    public async Task 적용_중인_프리셋의_AP_를_먼저_적는다(string remaining, string? expected)
    {
        var text = await Draw(Received(("union-artifact", Artifact(remaining))));
        if (expected is null) Assert.DoesNotContain("아티팩트 AP", text);
        else Assert.Contains(expected, text);
    }

    [Theory]
    [InlineData("union", "유니온 레벨"), InlineData("union-raider", "유니온 공격대"), InlineData("union-artifact", "유니온 아티팩트"), InlineData("union-champion", "유니온 챔피언")]
    public async Task 하나가_없거나_풀리지_않으면_나머지를_그리고_이름을_알린다(string name, string title)
    {
        var missing = await Draw(Received([.. All.Where(entry => entry.Name != name)]));
        Assert.DoesNotContain("data-unreadable", missing);
        var broken = await Draw(Received([.. All.Select(entry => entry.Name == name ? (name, "{}") : entry)]));
        Assert.Equal([name], Values(broken, "data-unreadable=\"([^\"]*)\""));
        Assert.Equal(Union(missing), Union(broken));
        Assert.Contains($"받지 못한 자료: {title}<", missing);
    }

    [Fact]
    public async Task 비어_온_것은_유니온이_없다고_하지_않는다()
    {
        var text = await Draw(Received(
            ("union", """{"union_level":null,"union_grade":null}"""), ("union-raider", """{"use_preset_no":null,"union_state_stat":null,"union_raider_stat":[],"union_state_stat_preset":null}"""),
            ("union-artifact", """{"union_artifact_effect":null}"""), ("union-champion", """{"champion_badge_total_info":null}""")));
        Assert.All([UnionText.NoStats, UnionText.NoMembers, UnionText.NoArtifact, UnionText.NoBadges, "응답에 유니온 레벨과 등급이 없습니다", "남은 아티팩트 AP는 응답에 없습니다"], expected => Assert.Contains(expected, text));
    }

    [Fact]
    public async Task 전에_받은_것은_언제_것인지_적는다() =>
        Assert.Contains("전에 받은 자료: 유니온 레벨(12월 24일 14:03)<", await Draw(Timed(("union", Level, "2026-12-24T05:03:00.000Z"), ("union-champion", Champion, "2026-12-25T05:03:00.000Z"))));

    [Fact]
    public async Task 받은_시각이_없거나_달력을_넘으면_400_이다()
    {
        Assert.Equal(HttpStatusCode.BadRequest, (await Post("loadout", Responses(("union", Level)))).Response.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Post("loadout", Timed(("union", Level, "9999-12-31T23:59:00Z")))).Response.StatusCode);
    }

    /// <summary>수치를 떼지 못해 프리셋마다 줄이 모두 다르면 줄 수가 둘의 곱이 된다. 넘으면 공격대만 빼고 나머지를 그린다.</summary>
    [Theory]
    [InlineData(10, 16, false), InlineData(10, 19, false), InlineData(10, 21, true), InlineData(4000, 1, true)]
    public async Task 공격대의_줄이_너무_많으면_공격대만_뺀다(int presets, int effects, bool isDropped)
    {
        var stats = Enumerable.Range(1, presets).Select(n => $$"""{"preset_no":{{n}},"union_state_stat":[{{string.Join(',', Enumerable.Range(0, effects).Select(effect => $"\"효과{n}가{effect}\""))}}]}""");
        var raider = $$"""{"use_preset_no":null,"union_state_stat":[],"union_raider_stat":[],"union_state_stat_preset":[{{string.Join(',', stats)}}]}""";
        var text = await Draw(Received([.. All.Select(entry => entry.Name == "union-raider" ? (entry.Name, raider) : entry)]));
        Assert.Equal(isDropped ? ["union-raider"] : [], Values(text, "data-unreadable=\"([^\"]*)\""));
        Assert.Equal(isDropped, text.Contains("받지 못한 자료: 유니온 공격대<", StringComparison.Ordinal));
        Assert.Contains("레벨 8,500", text);
        Assert.Contains("아티팩트 AP 3 남음", text);
    }

    [Fact]
    public async Task 공격대가_아닌_유니온의_줄이_너무_많으면_그리지_않는다()
    {
        var badges = string.Join(',', Enumerable.Repeat("""{"stat":"가"}""", 2001));
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, (await Post("loadout", Received(("union-champion", $$"""{"champion_badge_total_info":[{{badges}}]}""")))).Response.StatusCode);
    }

    [Fact]
    public async Task 효과에_든_HTML_은_글자로_보인다()
    {
        var body = Received([.. All.Select(entry => (entry.Name, entry.Response.Replace("증가", "<b>증가</b>").Replace("시험 등급", "<b>등급</b>")))]);
        var html = await (await client.PostAsync("/fragments/loadout", new StringContent(body, Encoding.UTF8, "application/json"), Cancellation)).Content.ReadAsStringAsync(Cancellation);
        Assert.Contains("&lt;b&gt;", html);
        Assert.DoesNotContain("<b>", html);
    }
}
