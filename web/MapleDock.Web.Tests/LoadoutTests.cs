using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using MapleDock.Core.Models;
using Microsoft.AspNetCore.Mvc.Testing;

namespace MapleDock.Web.Tests;

public sealed class LoadoutTests(WebApplicationFactory<Program> factory) : FragmentTests(factory)
{
    private const string HyperStat = """
        {"use_preset_no":"2",
         "hyper_stat_preset_1":[{"stat_type":"STR","stat_level":0,"stat_increase":null},{"stat_type":"크리티컬 확률","stat_level":5,"stat_increase":"크리티컬 확률 5% 증가"},{"stat_type":"DEX","stat_level":0,"stat_increase":null}],
         "hyper_stat_preset_1_remain_point":1234,
         "hyper_stat_preset_2":[{"stat_type":"STR","stat_level":3,"stat_increase":"힘 90 증가"},{"stat_type":"크리티컬 확률","stat_level":0,"stat_increase":null}],
         "hyper_stat_preset_2_remain_point":0,
         "hyper_stat_preset_3":[],"hyper_stat_preset_3_remain_point":null}
        """;

    private const string SetEffect = """
        {"set_effect":[
          {"set_name":"가 세트","total_set_count":1,"set_effect_info":[],"set_option_full":[{"set_count":2,"set_option":"공격력 : +5"}]},
          {"set_name":"나 세트","total_set_count":4,"set_effect_info":[{"set_count":2,"set_option":"공격력 : +10"},{"set_count":4,"set_option":"올스탯 : +15"}],
           "set_option_full":[{"set_count":2,"set_option":"공격력 : +10"},{"set_count":4,"set_option":"올스탯 : +15"},{"set_count":5,"set_option":"보스 데미지 : +10%"}]},
          {"set_name":"다 세트","total_set_count":2,"set_effect_info":[{"set_count":2,"set_option":"마력 : +7"}],"set_option_full":[{"set_count":2,"set_option":"마력 : +7"}]}]}
        """;

    private const string EmptyHyper = """{"hyper_stat_preset_1":[],"hyper_stat_preset_2":[],"hyper_stat_preset_3":[]}""";
    private const string EmptyAbility = """{"ability_info":[],"ability_preset_1":null,"ability_preset_2":null,"ability_preset_3":null}""";
    private const string EmptySets = """{"set_effect":[]}""";

    private static string Line(string grade, string value) => $$"""{"ability_no":"1","ability_grade":"{{grade}}","ability_value":"{{value}}"}""";

    /// <summary>1번이 적용 중이고 3번은 비었다.</summary>
    private static string Ability(string value = "보스 몬스터 공격 시 데미지 20% 증가", string number = "1") => $$"""
        {"preset_no":{{number}},"ability_grade":"레전드리","ability_info":[{{Line("레전드리", value)}}],"remain_fame":1234567,
         "ability_preset_1":{"ability_preset_grade":"레전드리","ability_info":[{{Line("레전드리", value)}},{{Line("유니크", "버프 스킬의 지속 시간 38% 증가")}}]},
         "ability_preset_2":{"ability_preset_grade":"에픽","ability_info":[{{Line("에픽", "아이템 드롭률 10% 증가")}}]},
         "ability_preset_3":null}
        """;

    private async Task<string> Draw(params (string Name, string Response)[] received)
    {
        var (response, text) = await Post("loadout", Responses(received));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(["loadout"], Values(text, "data-page=\"([^\"]*)\""));
        Assert.Contains("class=\"banner thin\"", text);
        Assert.Contains("class=\"experience number\"", text);
        Assert.DoesNotMatch(InlineCode, text);
        return text;
    }

    private static string Words(string html) => Regex.Replace(html, "(<[^>]*>|\\s)+", " ").Trim();

    private static List<string> Titles(string text) => Values(text, "<h3>([^<]*)<");

    [Fact]
    public async Task 하이퍼스탯은_스탯마다_한_줄에_프리셋_셋을_견준다()
    {
        var text = await Draw(("hyper-stat", HyperStat), ("ability", Ability()), ("set-effect", SetEffect));
        Assert.Equal(["하이퍼스탯", "어빌리티", "세트 효과", "유니온"], Titles(text));
        Assert.Contains("하이퍼스탯 2번 · 어빌리티 1번 적용 중", text);
        Assert.DoesNotContain("받지 못한 자료", text);
        Assert.Equal(["스탯 1번 2번 3번 프리셋 2 상승량", "STR 0 3 0 힘 90 증가", "크리티컬 확률 5 0 0"], Values(text, "<tr>((?s:.*?))</tr>").Select(Words));
        Assert.Equal(["프리셋 1 남은 포인트 1,234", "프리셋 2 적용 중 남은 포인트 0", "프리셋 3"], Values(text, "<button type=\"button\" class=\"choice number\"[^>]*>((?s:.*?))</button>").Select(Words));
        Assert.Equal(["false", "true", "false"], Values(text, "data-hyper=\"\\d\" aria-pressed=\"([^\"]*)\""));
        Assert.Equal(["남은 포인트 1,234"], Values(text, "<span class=\"warning\">([^<]*)<"));
        // 누르면 브라우저가 바꿔 적을 것.
        Assert.Equal(["프리셋 1 상승량", "", "크리티컬 확률 5% 증가"], Values(text, "data-increase-1=\"([^\"]*)\""));
        // 상승량을 보이는 칸과 올리지 않은 칸.
        Assert.Equal(["secondary", "active", "secondary", "", "active secondary", "secondary"], Values(text, "<td class=\"number ([^\"]*)\">\\d").Select(kind => kind.Trim()));
    }

    [Fact]
    public async Task 어빌리티는_줄마다_등급의_색을_입히고_빈_프리셋을_알린다()
    {
        var text = await Draw(("ability", Ability()));
        Assert.Equal(["프리셋 1 적용 중", "프리셋 2", "프리셋 3"], Values(text, "<h4[^>]*>([^<]*)<"));
        Assert.Equal(["legendary", "unique", "epic"], Values(text, "<li class=\"grade ([^\"]*)\""));
        Assert.Single(Values(text, "class=\"panel tile loadout-card (active)\""));
        Assert.Contains("남은 명성치 1,234,567", text);
        Assert.Contains(AbilityPreset.EmptyText, text);
    }

    /// <summary>줄은 화면(app.css 의 white-space)이 바꾼다. 데스크톱은 온 줄바꿈을 그대로 보인다.</summary>
    [Fact]
    public async Task 글에_든_줄바꿈을_그대로_둔다()
    {
        var text = await Draw(("hyper-stat", HyperStat.Replace("힘 90 증가", "힘 90 증가\\n민첩 90 증가")), ("ability", Ability("첫 줄\\n둘째 줄")), ("set-effect", SetEffect.Replace("공격력 : +5", "공격력 : +5\\n마력 : +5").Replace("마력 : +7", "마력 : +7\\n공격력 : +7")));
        Assert.All(["힘 90 증가\n민첩 90 증가", "첫 줄\n둘째 줄", "공격력 : +5\n마력 : +5", "마력 : +7\n공격력 : +7"], line => Assert.Contains($">{line}<", text));
    }

    [Fact]
    public async Task 적용_중인_어빌리티가_몇_번인지_모르면_따로_한_장을_둔다()
    {
        var text = await Draw(("ability", Ability(number: "null")));
        Assert.Equal(["적용 중", "프리셋 1", "프리셋 2", "프리셋 3"], Values(text, "<h4[^>]*>([^<]*)<"));
        Assert.DoesNotContain("번 적용 중", text);
    }

    [Fact]
    public async Task 세트는_적용_중인_효과와_다음_단계를_적는다()
    {
        var text = await Draw(("set-effect", SetEffect));
        Assert.Equal(
            ["나 세트 4개 2세트 공격력 : +10 4세트 올스탯 : +15 5세트까지 1개 더 보스 데미지 : +10%", "다 세트 2개 2세트 마력 : +7", "가 세트 1개 2세트까지 1개 더 공격력 : +5"],
            Values(text, "(<li class=\"panel tile loadout-card\">(?s:.*?)(?=<li class=\"panel|</section>))").Select(set => WebUtility.HtmlDecode(Words(set))));
    }

    [Theory]
    [InlineData("hyper-stat", "하이퍼스탯"), InlineData("ability", "어빌리티"), InlineData("set-effect", "세트 효과")]
    public async Task 하나가_없거나_풀리지_않으면_나머지를_그리고_이름을_알린다(string name, string title)
    {
        (string Name, string Response)[] all = [("hyper-stat", HyperStat), ("ability", Ability()), ("set-effect", SetEffect)];
        var missing = await Draw([.. all.Where(entry => entry.Name != name)]);
        Assert.DoesNotContain("data-unreadable", missing);
        // 목록이 통째로 없으면 비었다고 하지 않고 풀리지 않은 것으로 친다.
        var broken = await Draw([.. all.Select(entry => entry.Name == name ? (name, "{}") : entry)]);
        Assert.Equal([name], Values(broken, "data-unreadable=\"([^\"]*)\""));
        foreach (var text in new[] { missing, broken })
        {
            Assert.Contains($"받지 못한 자료: {title}<", text);
            Assert.Equal(3, Titles(text).Count);
            Assert.DoesNotContain(title, Titles(text));
        }
    }

    [Fact]
    public async Task 빈_구역은_없다고_알리고_남은_포인트는_적는다()
    {
        var text = await Draw(("hyper-stat", """{"hyper_stat_preset_1":[],"hyper_stat_preset_1_remain_point":7,"hyper_stat_preset_2":[],"hyper_stat_preset_3":[]}"""), ("ability", Ability()), ("set-effect", EmptySets));
        Assert.Contains(Loadout.NoHyperStat, text);
        Assert.Contains("남은 포인트 7", text);
        Assert.Contains(Loadout.NoSetEffect, text);
        Assert.Contains(Loadout.NoAbility, await Draw(("ability", EmptyAbility), ("set-effect", SetEffect)));
    }

    /// <summary>하나를 받지 못했으면 없다고 단정하지 않는다.</summary>
    [Fact]
    public async Task 빈_세팅은_모두_받았을_때만_비었다고_알린다()
    {
        Assert.Contains(Loadout.EmptyText, await Draw(("hyper-stat", EmptyHyper), ("ability", EmptyAbility), ("set-effect", EmptySets)));
        Assert.Contains(Loadout.NotLoadedText, await Draw(("hyper-stat", EmptyHyper), ("ability", EmptyAbility)));
        Assert.Contains(Loadout.NotLoadedText, await Draw(("hyper-stat", "[]"), ("ability", "1"), ("set-effect", "{}")));
    }

    [Theory]
    [InlineData(Fragments.MaxRows, HttpStatusCode.OK), InlineData(Fragments.MaxRows + 1, HttpStatusCode.RequestEntityTooLarge)]
    public async Task 세팅의_줄_수를_제한한다(int count, HttpStatusCode expected)
    {
        static string Many(int count, Func<int, string> item) => string.Join(',', Enumerable.Range(0, count).Select(item));
        // 스탯 200줄, 적용 중인 어빌리티와 그 프리셋 100줄씩, 나머지는 세트.
        var lines = Many(100, n => Line("레어", $"옵션 {n}"));
        var body = Responses(
            ("hyper-stat", $$"""{"hyper_stat_preset_1":[{{Many(200, n => $$"""{"stat_type":"스탯 {{n}}","stat_level":1}""")}}],"hyper_stat_preset_2":[],"hyper_stat_preset_3":[]}"""),
            ("ability", $$"""{"preset_no":1,"ability_info":[{{lines}}],"ability_preset_1":{"ability_info":[{{lines}}]},"ability_preset_2":null,"ability_preset_3":null}"""),
            ("set-effect", $$"""{"set_effect":[{{Many(count - 300, n => $$"""{"set_name":"세트 {{n}}","set_effect_info":[],"set_option_full":[]}""")}}]}"""));
        Assert.Equal(expected, (await Post("loadout", body)).Response.StatusCode);
    }

    [Fact]
    public async Task 기본_정보가_없으면_400_이다() =>
        Assert.Equal(HttpStatusCode.BadRequest, (await Post("loadout", $$"""{"set-effect":{{SetEffect}}}""")).Response.StatusCode);

    [Fact]
    public async Task 이름에_든_HTML_은_글자로_보인다()
    {
        const string attack = "<img src=x onerror=alert(1)>";
        var response = await client.PostAsync("/fragments/loadout", new StringContent(Responses(
            ("hyper-stat", HyperStat.Replace("STR", attack)), ("ability", Ability(attack)), ("set-effect", SetEffect.Replace("나 세트", attack))), Encoding.UTF8, "application/json"), Cancellation);
        var html = await response.Content.ReadAsStringAsync(Cancellation);
        Assert.Contains("&lt;img src=x onerror=alert(1)&gt;", html);
        Assert.DoesNotContain("<img src=x", html);
    }

    /// <summary>스탯을 받지 못했으면 보스컷이 없어 적을 곳도 없다. 풀리지 않는 어빌리티는 없는 것으로 친다.</summary>
    [Fact]
    public async Task 어빌리티를_받아_두었으면_사냥_세팅일_수_있다고_보스컷에_적는다()
    {
        const string hunting = "사냥 세팅일 수 있습니다";
        const string schedule = """{"daily_contents":[],"weekly_contents":[],"boss_contents":[{"content_name":"윌","difficulty":"hard","cycle":"bossWeekly","registration_flag":"true","complete_flag":"false"}]}""";
        (string, string)[] stat = [("stat", Fixture("stat")), ("stat-fetched-at", "\"2026-12-24T08:30:00.000Z\"")];
        async Task<string> Scheduler(params (string, string)[] received)
        {
            var (response, text) = await Post("scheduler", Responses([("scheduler", schedule), .. received]));
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            return text;
        }

        var plain = await Scheduler(stat);
        var noted = await Scheduler([.. stat, ("ability", Ability("메소 획득량 20% 증가"))]);
        Assert.Contains("<p class=\"star\">어빌리티에 메소 획득량이 있어 사냥 세팅일 수 있습니다</p>", noted);
        // 판정은 그대로다.
        Assert.Equal(Values(plain, "(<li class=\"boss\"(?s:.*?)</li>)"), Values(noted, "(<li class=\"boss\"(?s:.*?)</li>)"));
        Assert.Contains("메소 획득량과 아이템 드롭률이 있어", await Scheduler([.. stat, ("ability", Ability("메소 획득량, 아이템 드롭률 증가"))]));

        // 적용 중이 아닌 프리셋(2번)의 드롭률은 보지 않는다.
        Assert.Equal(plain, await Scheduler([.. stat, ("ability", Ability())]));
        Assert.Equal(plain, await Scheduler([.. stat, ("ability", "{}")]));
        Assert.DoesNotContain(hunting, await Scheduler(("ability", Ability("메소 획득량 20% 증가"))));
    }
}
