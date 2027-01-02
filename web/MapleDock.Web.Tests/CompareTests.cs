using System.Net;
using System.Text;
using System.Text.Json;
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

    private static string Gear(params (string Slot, string Name, int Stars, string Grade)[] items) => JsonSerializer.Serialize(new
    {
        item_equipment = items.Select(item => new { item_equipment_slot = item.Slot, item_equipment_part = item.Slot, item_name = item.Name, starforce = $"{item.Stars}", potential_option_grade = item.Grade }),
    });

    private static string Named(string name) => $$"""{"character_name":"{{name}}","world_name":"스카니아","character_class":"비숍","character_level":280}""";

    [Fact]
    public async Task 부위별_장비는_맨_아래에_두고_낮은_부위를_결론_아래에_적는다()
    {
        const string plain = "(?:<[^>]*>|\\s)*";
        var (response, text) = await Compare(
            Responses(("basic", Named("왼쪽이")), ("stat", Stat(20_000_000)), ("item-equipment", Gear(("모자", "가 모자", 22, "유니크"), ("장갑", "가 장갑", 10, "레전드리"), ("망토", "가 망토", 5, "레어")))),
            Responses(("basic", Named("오른쪽이")), ("stat", Stat(10_000_000)), ("item-equipment", Gear(("모자", "나 모자", 17, "유니크"), ("장갑", "나 장갑", 12, "레전드리")))));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Matches($"2배 높습니다{plain}왼쪽이 쪽이 낮은 부위 1곳: 장갑{plain}오른쪽이 쪽이 낮은 부위 2곳: 모자, 망토{plain}{CharacterComparison.OtherDays}{plain}<table", text);
        Assert.Matches($"</table>{plain}{GearComparison.Title}{plain}{Regex.Escape(GearComparison.Basis)}", text);
        // 부위, 왼쪽, 오른쪽의 차례로 읽힌다.
        Assert.Matches($">모자{plain}왼쪽이: {plain}가 모자{plain}<span class=\"higher\">★22<span class=\"visually-hidden\"> \\(더 높음\\){plain}잠재 유니크{plain}오른쪽이: {plain}나 모자{plain}<span>★17</span>", text);
        Assert.Matches($"<p class=\"secondary\"><span class=\"visually-hidden\">오른쪽이: </span>{GearComparison.Empty}</p>", text);
        Assert.DoesNotMatch(InlineCode, text);
    }

    [Fact]
    public async Task 장비를_받지_못한_쪽이_있으면_부위별_장비가_없다()
    {
        var gear = Gear(("모자", "가 모자", 22, "유니크"));
        var (_, text) = await Compare(Responses(("item-equipment", gear)), Responses(("stat", Stat(10_000_000))));
        Assert.DoesNotContain(GearComparison.Title, text);
        Assert.DoesNotContain("compare-summary", text);
        // 결론이 없어도 낮은 부위는 보인다.
        Assert.Contains("낮은 부위 1곳: 모자", (await Compare(Responses(("item-equipment", gear)), Responses(("item-equipment", Gear(("모자", "가 모자", 1, "유니크")))))).Text);
    }

    [Fact]
    public async Task 풀지_못한_응답은_어느_쪽의_무엇인지_알려_앞서_받은_것으로_되돌리게_한다()
    {
        var (response, text) = await Compare(Responses(("stat", "[]")), Responses(("stat", Stat(10_000_000)), ("hexamatrix", "[]")));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("data-unreadable=\"0.stat 1.hexamatrix\"", text);
        Assert.Contains("<table", text);
        // 기본 정보가 없으면 그릴 것이 없다.
        (response, text) = await Compare(Responses(), Responses(("basic", "[]")));
        Assert.Equal((HttpStatusCode.OK, "<div class=\"compare-result\" data-unreadable=\"1.basic\"></div>"), (response.StatusCode, text));
        Assert.DoesNotContain("data-unreadable", (await Compare(Responses(), Responses())).Text);
    }

    [Fact]
    public async Task 조회한_날이_다르다는_글은_브라우저가_보일_때까지_숨겨_둔다() =>
        Assert.Matches($"<p[^>]* data-part=\"other-days\" hidden[^>]*>{CharacterComparison.OtherDays}</p>", (await Compare(Responses(), Responses())).Text);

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
        Assert.Equal(Values(text, "<strong>([^<]* (?:이지|노멀|하드|카오스|익스트림))</strong>"), Values(text, "data-act=\"show-cuts\" data-title=\"([^\"]*)\""));
        Assert.Contains("data-act=\"show-cuts\"", text);
        Assert.DoesNotContain("전투력 약", (await Post("overview", Json(body + ",\"is-past\":true}"))).Text);
        // 보스컷에 나오는 경고는 개요에도 나온다. 받아 둔 어빌리티가 없으면 사냥 세팅은 적지 않는다.
        const string few = "<p class=\"star\">이 전투력대에서 혼자 잡은 기록이 적어 덜 정확합니다</p>";
        Assert.DoesNotContain(few, text);
        body = body.Replace("60000000", "15000000", StringComparison.Ordinal);
        (_, text) = await Post("overview", Json(body + "}"));
        Assert.Contains(few, text);
        Assert.DoesNotContain("사냥 세팅", text);
        const string ability = ""","ability":{"preset_no":1,"ability_info":[{"ability_grade":"레전드리","ability_value":"메소 획득량 20% 증가"}],"ability_preset_1":null,"ability_preset_2":null,"ability_preset_3":null}}""";
        Assert.Contains("<p class=\"star\">어빌리티에 메소 획득량이 있어 사냥 세팅일 수 있습니다</p>", (await Post("overview", Json(body + ability))).Text);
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

    /// <summary>compare.js 가 첫 버튼을 찾기로 본다. 칸에서 Enter 를 누르면 그것이 눌린다.</summary>
    [Fact]
    public async Task 비교의_닉네임_칸은_비교하기보다_앞에_있고_호출_수를_적는다()
    {
        var html = WebUtility.HtmlDecode(await client.GetStringAsync("/", Cancellation));
        Assert.Matches($"<section id=\"compare\"(?s:.*?)aria-label=\"{CharacterComparison.FindName}\"(?s:.*?)<button type=\"submit\"[^>]*>{CharacterComparison.FindText}</button>(?s:.*?)class=\"primary\" hidden", html);
    }

    private static StringContent Json(string body) => new(body, Encoding.UTF8, "application/json");
}
