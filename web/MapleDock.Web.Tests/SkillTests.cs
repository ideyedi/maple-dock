using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc.Testing;

namespace MapleDock.Web.Tests;

public sealed class SkillTests(WebApplicationFactory<Program> factory) : FragmentTests(factory)
{
    private const string Attack = "<img src=x onerror=alert(1)>";

    private static object Skill(string? name, int level = 1, string? effect = "효과", string? summary = "설명", string icon = "https://open.api.nexon.com/static/maplestory/skill/icon/A", string? next = null) =>
        new { skill_name = name, skill_level = level, skill_effect = effect, skill_effect_next = next, skill_description = summary, skill_icon = icon };

    private static string Skills(params object[] skills) => JsonSerializer.Serialize(new { character_skill = skills });

    private static string Links(object? own, params object[] received) => JsonSerializer.Serialize(new { character_link_skill = received, character_owned_link_skill = own });

    private async Task<string> Draw(string fragment, string json)
    {
        var (response, text) = await Post(fragment, json);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        return text;
    }

    private static string Groups(params (string Resource, string Body)[] groups) => $"{{{string.Join(',', groups.Select(group => $"\"{group.Resource}\":{group.Body}"))}}}";

    private Task<string> DrawGroup(string resource, string body) => Draw("skill-groups", Groups((resource, body)));

    private static List<string> Names(string html) => Values(html, "class=\"skill-name\">([^<]*)<");

    /// <summary>브라우저는 이 자리의 차례대로 부른다. 많이 보는 차수가 먼저다.</summary>
    [Fact]
    public async Task 껍데기에_부를_차례대로_자리를_둔다()
    {
        var text = await Draw("skills", Responses());
        Assert.Equal(["skills"], Values(text, "data-page=\"([^\"]*)\""));
        Assert.All(["시험캐릭터", "Lv. 251", "45.678%", "배운 스킬이 없습니다"], expected => Assert.Contains(expected, text));
        string[] order = ["skill-6", "skill-5", "skill-hyperactive", "skill-hyperpassive", "skill-4", "skill-3", "skill-2.5", "skill-2", "skill-1.5", "skill-1", "skill-0", "link-skill"];
        // 버튼과 목록에 한 벌씩.
        Assert.Equal([.. order, .. order], Values(text, "data-resource=\"([^\"]*)\""));
        Assert.DoesNotMatch(InlineCode, text);
    }

    [Fact]
    public async Task 묶음을_그린다()
    {
        var text = await DrawGroup("skill-hyperactive", Skills(Skill("가", 30), Skill("나", 7)));
        Assert.Equal(["하이퍼A"], Values(text, "class=\"choice\" data-group=\"하이퍼 액티브\"[^>]*>([^<]*)<"));
        Assert.Contains("<h3>하이퍼 액티브<span class=\"skill-count muted number\">2개</span></h3>", text);
        Assert.Equal(["가", "나"], Names(text));
        Assert.Equal(["30", "7"], Values(text, "class=\"skill-level secondary number\">([^<]*)<"));
        Assert.Equal(["가, 레벨 30", "나, 레벨 7"], Values(text, "aria-label=\"([^\"]*)\""));
        Assert.Contains("Lv. 30", text);
        Assert.DoesNotMatch(InlineCode, text);
    }

    [Fact]
    public async Task 효과_다음_레벨_설명의_차례이고_없으면_문단도_없다()
    {
        // 줄바꿈까지 그대로 보이므로 앞뒤에 다른 글자가 없어야 한다.
        var text = await DrawGroup("skill-6", Skills(Skill("가", effect: "첫 줄\n둘째 줄", summary: "풀이", next: "다음\n효과")));
        Assert.Matches("(?s)<p class=\"skill-effect\">첫 줄\n둘째 줄</p>.*<div class=\"skill-next\"><h4>다음 레벨</h4><p>다음\n효과</p></div>.*<p class=\"skill-summary\">풀이</p>", text);
        text = await DrawGroup("skill-6", Skills(Skill("가", effect: null, summary: "", next: "")));
        Assert.DoesNotContain("<p class=\"skill-effect\"", text);
        Assert.DoesNotContain("다음 레벨", text);
        Assert.DoesNotContain("<p class=\"skill-summary\"", text);
    }

    [Fact]
    public async Task 배우지_않은_스킬은_빠지고_링크는_내_것이_먼저다()
    {
        Assert.Equal(["나"], Names(await DrawGroup("skill-5", Skills(Skill("가", 0), Skill("나")))));
        Assert.Equal(["내 것", "가", "나"], Names(await DrawGroup("link-skill", Links(Skill("내 것", 0), Skill("가", 0), Skill("나")))));
        Assert.Equal(["가"], Names(await DrawGroup("link-skill", Links(Skill(null), Skill("가")))));
    }

    [Fact]
    public async Task 여럿을_한_번에_그리고_풀리지_않는_것만_뺀다()
    {
        var text = await Draw("skill-groups", Groups(("skill-6", Skills(Skill("가"))), ("skill-5", "null"), ("skill-4", """{"character_skill":"-"}"""), ("skill-0", "{}"), ("link-skill", Links(Skill("나")))));
        Assert.Equal(["skill-6", "skill-0", "link-skill"], Values(text, "data-resource=\"([^\"]*)\""));
        Assert.Equal(["6차 스킬", "링크 스킬"], Values(text, "class=\"choice\" data-group=\"([^\"]*)\""));
        Assert.Equal(["가", "나"], Names(text));
    }

    [Theory]
    [InlineData("{}"), InlineData("""{"character_skill":null}"""), InlineData("""{"character_skill":[{"skill_name":"가","skill_level":0}]}""")]
    public async Task 스킬이_없으면_빈_자리다(string body)
    {
        Assert.Equal("<div data-resource=\"skill-0\"></div>", (await DrawGroup("skill-0", body)).Trim());
        Assert.Equal("<div data-resource=\"link-skill\"></div>", (await DrawGroup("link-skill", "{}")).Trim());
    }

    [Theory]
    [InlineData("null"), InlineData("[]"), InlineData("{"), InlineData("""{"skill-7":{}}""")]
    public async Task 형식이_틀리면_400_이다(string body) =>
        Assert.Equal(HttpStatusCode.BadRequest, (await Post("skill-groups", body)).Response.StatusCode);

    [Theory]
    [InlineData(SkillFragments.MaxSkills, HttpStatusCode.OK), InlineData(SkillFragments.MaxSkills + 1, HttpStatusCode.RequestEntityTooLarge)]
    public async Task 스킬_수를_모두_합쳐_제한한다(int count, HttpStatusCode expected) =>
        Assert.Equal(expected, (await Post("skill-groups", Groups(("skill-6", Skills(Skill("가"))), ("skill-0", Skills([.. Enumerable.Repeat(Skill("가"), count - 1)]))))).Response.StatusCode);

    [Fact]
    public async Task 그림은_넥슨_주소만_그린다()
    {
        // 칸과 설명에 한 번씩.
        Assert.Equal(2, Regex.Count(await DrawGroup("skill-6", Skills(Skill("가"))), "<img src=\"https://open[.]api[.]nexon[.]com/"));
        Assert.DoesNotContain("<img", await DrawGroup("skill-6", Skills(Skill("가", icon: "https://example.com/icon"))));
    }

    [Fact]
    public async Task 스킬에_든_HTML_은_글자로_보인다()
    {
        var body = new StringContent(Groups(("skill-6", Skills(Skill(Attack + "\"", effect: Attack, summary: Attack, next: Attack)))), System.Text.Encoding.UTF8, "application/json");
        var html = await (await client.PostAsync("/fragments/skill-groups", body, Cancellation)).Content.ReadAsStringAsync(Cancellation);
        // aria-label, title, 칸, 설명 칸의 이름, 효과, 다음 레벨, 설명.
        Assert.Equal(7, Regex.Count(html, "&lt;img src=x onerror=alert\\(1\\)&gt;"));
        Assert.DoesNotContain("<img src=x", html);
        Assert.DoesNotContain("&gt;\"\"", html);
    }

    /// <summary>SkillsModel 은 Avalonia 에 기대어 연결하지 못하고 이름만 옮겨 적었다.</summary>
    [Fact]
    public void 묶음의_이름이_데스크톱과_같다()
    {
        var names = Regex.Matches(Fixture("SkillsModel.cs"), "\"([^\"]+)\" => \"([^\"]+)\",").Select(match => (From: match.Groups[1].Value, To: match.Groups[2].Value)).ToLookup(name => name.From.Contains(' '));
        Assert.NotEmpty(names[false]);
        Assert.NotEmpty(names[true]);
        Assert.All(names[false], name => Assert.Equal(name.To, SkillFragments.Title(name.From)));
        Assert.All(names[true], name => Assert.Equal(name.To, SkillFragments.ShortTitle(name.From)));
        Assert.Equal("2.5차", SkillFragments.ShortTitle(SkillFragments.Title("2.5")));
    }
}
