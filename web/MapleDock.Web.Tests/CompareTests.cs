using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using MapleDock.Core.Models;
using Microsoft.AspNetCore.Mvc.Testing;

namespace MapleDock.Web.Tests;

/// <summary>캐릭터 비교, 다음 목표 보스, 코어의 다음 레벨과 탭의 묶음. 셈은 데스크톱의 시험이 본다.</summary>
public sealed class CompareTests(WebApplicationFactory<Program> factory) : FragmentTests(factory)
{
    private Task<(HttpResponseMessage Response, string Text)> Compare(string left, string right) =>
        Post("compare", new StringContent($$"""{"left":{{left}},"right":{{right}}}""", Encoding.UTF8, "application/json"));

    private static string Stat(long power, int arcane = 1320, int authentic = 500) =>
        $$"""{"final_stat":[{"stat_name":"전투력","stat_value":"{{power}}"},{"stat_name":"방어율 무시","stat_value":"95"},{"stat_name":"아케인포스","stat_value":"{{arcane}}"},{"stat_name":"어센틱포스","stat_value":"{{authentic}}"}]}""";

    private static string Basic(int level) => $$"""{"character_name":"시험","world_name":"스카니아","character_class":"비숍","character_level":{{level}}}""";

    [Fact]
    public async Task 둘을_나란히_적고_높은_쪽을_알린다()
    {
        var (response, text) = await Compare(Responses(("stat", Stat(20_000_000))), Responses(("stat", Stat(10_000_000)), ("hexamatrix", """{"character_hexa_core_equipment":[]}""")));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(["스탯", "장비", "HEXA"], Values(text, "<caption>([^<]*)<"));
        Assert.Contains("전투력이 2배 높습니다", text);
        Assert.Matches("higher\">2,?000만<span class=\"visually-hidden\"> \\(더 높음\\)</span></td>\\s*<th[^>]*>전투력</th><td class=\"number\">1,?000만<", text);
        // 받지 못한 것과 없는 것.
        Assert.Matches(">-</td><th[^>]*>스킬 코어</th><td class=\"number\">없음<", text);
        Assert.DoesNotMatch(InlineCode, text);
    }

    [Theory]
    [InlineData("{}", "{}"), InlineData("null", "{}"), InlineData("[]", "{}")]
    public async Task 기본_정보가_없으면_거절한다(string left, string right) =>
        Assert.Equal(HttpStatusCode.BadRequest, (await Compare(left, right)).Response.StatusCode);

    [Fact]
    public async Task 개요에_다음_목표_보스를_적고_지난_하루에는_적지_않는다()
    {
        var body = $$"""{"basic":{{Basic(285)}},"stat":{{Stat(60_000_000)}},"potions":[]""";
        var (_, text) = await Post("overview", Json(body + "}"));
        Assert.Matches("class=\"next-boss panel\" aria-label=\"다음 목표 보스\">", text);
        Assert.Matches("<span class=\"number\">전투력 약 [^<]* 더 필요</span>", text);
        Assert.Contains("data-act=\"show-cuts\"", text);
        Assert.DoesNotContain("전투력 약", (await Post("overview", Json(body + ",\"is-past\":true}"))).Text);
        // 레벨이 모자라 갈 곳이 없으면 자리만 숨겨 둔다.
        Assert.Matches("class=\"next-boss panel\"[^>]* hidden", (await Post("overview", Json($$"""{"basic":{{Basic(100)}},"stat":{{Stat(60_000_000)}}}"""))).Text);
    }

    [Fact]
    public async Task 코어마다_다음_레벨에_드는_것을_적는다()
    {
        var (_, text) = await Post("hexa", Responses(("hexamatrix", """{"character_hexa_core_equipment":[{"hexa_core_name":"가","hexa_core_level":10,"hexa_core_type":"스킬 코어"},{"hexa_core_name":"나","hexa_core_level":30,"hexa_core_type":"강화 코어"}]}""")));
        Assert.Equal(["다음 레벨: 솔 에르다 3, 조각 80"], Values(text, "class=\"next-level[^>]*>([^<]*)<"));
        Assert.Equal(["80"], Values(text, "data-fragments=\"([^\"]*)\""));
        Assert.Contains("가진 조각", text);
    }

    [Fact]
    public async Task 탭은_데스크톱과_같은_여섯_묶음이다()
    {
        var html = WebUtility.HtmlDecode(await client.GetStringAsync("/", Cancellation));
        Assert.Equal(CharacterTabs.All.Select(group => group.Title), Values(html, "class=\"tab-name\">([^<]*)<"));
        Assert.Equal(CharacterTabs.All.SelectMany(group => group.Pages).Select(page => page.Page).Order(), Values(html, "role=\"tab\"[^>]* data-page=\"([^\"]*)\"").Order());
        foreach (var page in CharacterTabs.All.SelectMany(group => group.Pages)) Assert.Single(Regex.Matches(html, $" id=\"tab-{page.Page}\""));
    }

    private static StringContent Json(string body) => new(body, Encoding.UTF8, "application/json");
}
