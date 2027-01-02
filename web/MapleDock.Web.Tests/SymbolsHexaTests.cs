using System.Net;
using System.Text;
using System.Text.Json;
using MapleDock.Core.Models;
using Microsoft.AspNetCore.Mvc.Testing;

namespace MapleDock.Web.Tests;

public sealed class SymbolsHexaTests(WebApplicationFactory<Program> factory) : FragmentTests(factory)
{
    /// <summary>경험치 바도 class="fill" 이라 막대는 이 안만 본다.</summary>
    private const string GaugeWidth = "class=\"gauge(?s:.*?)class=\"fill\" width=\"([^\"]*)\"";

    private static string Symbols(params object[] symbols) => JsonSerializer.Serialize(new { symbol = symbols });

    private static object Symbol(string name, int force) => new { symbol_name = name, symbol_force = force.ToString() };

    private static string Matrix(params (string Name, int Level, string Type)[] cores) => JsonSerializer.Serialize(new
    {
        character_hexa_core_equipment = cores.Select(core => new { hexa_core_name = core.Name, hexa_core_level = core.Level, hexa_core_type = core.Type }),
    });

    private const string Stat = """
        {"character_hexa_stat_core":[{"slot_id":"0","main_stat_name":"가","main_stat_level":8,"sub_stat_name_1":"나","sub_stat_level_1":6,"sub_stat_name_2":"다","sub_stat_level_2":7,"stat_grade":21}],
         "character_hexa_stat_core_3":[{"slot_id":"0","main_stat_name":"라","main_stat_level":1,"sub_stat_name_1":"","sub_stat_level_1":0,"sub_stat_name_2":null,"stat_grade":0}],
         "preset_hexa_stat_core":[{"slot_id":"0","main_stat_name":"마","main_stat_level":5,"stat_grade":5},{"slot_id":"1","main_stat_name":null,"main_stat_level":0,"stat_grade":0}]}
        """;

    private async Task<string> SymbolsPage(string symbols)
    {
        var (response, text) = await Post("symbols", Responses(("symbol-equipment", symbols)));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        AssertFramed("symbols", text);
        return text;
    }

    private async Task<string> HexaPage(params (string Name, string Response)[] received)
    {
        var (response, text) = await Post("hexa", Responses(received));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        AssertFramed("hexa", text);
        return text;
    }

    /// <summary>비었어도 배너와 경험치 바가 있다.</summary>
    private static void AssertFramed(string page, string text)
    {
        Assert.Equal([page], Values(text, "data-page=\"([^\"]*)\""));
        Assert.Contains("class=\"banner thin\"", text);
        Assert.Contains("class=\"experience number\"", text);
    }

    [Fact]
    public async Task 어센틱심볼이_먼저이고_합계는_구역마다_적는다()
    {
        const string section = "<h3>([^<]*)<", total = "</h3><span[^>]*>([^<]*)<";
        var text = await SymbolsPage(Symbols(Symbol("아케인심볼 : 가", 220), Symbol("어센틱심볼 : 나", 70), Symbol("아케인심볼 : 다", 110), Symbol("그랜드 어센틱심볼 : 라", 30)));
        Assert.Equal(["어센틱심볼", "아케인심볼"], Values(text, section));
        Assert.Equal(["포스 +100", "포스 +330"], Values(text, total));
        Assert.Equal(["나", "그랜드 라", "가", "다"], Values(text, "class=\"tile-name\">([^<]*)<"));

        Assert.Equal(["아케인심볼"], Values(await SymbolsPage(Symbols(Symbol("아케인심볼 : 가", 220))), section));
    }

    [Fact]
    public async Task 심볼의_스탯은_있는_것만_적는다()
    {
        var text = await SymbolsPage(Symbols(
            new { symbol_name = "가", symbol_level = 7, symbol_force = "70", symbol_str = "0", symbol_int = "1700", symbol_drop_rate = "5%", symbol_meso_rate = "0%", symbol_exp_rate = "" },
            Symbol("나", 0)));
        Assert.Contains("Lv. 7 · 포스 +70", text);
        Assert.Equal(["INT +1700 · 드롭 +5%"], Values(text, "class=\"symbol-stats[^>]*>([^<]*)<"));
    }

    [Fact]
    public async Task 심볼의_성장을_막대와_글자로_적는다()
    {
        var text = await SymbolsPage(Symbols(
            new { symbol_name = "가", symbol_growth_count = 420, symbol_require_growth_count = 900 },
            new { symbol_name = "나", symbol_growth_count = 0, symbol_require_growth_count = 0 }));
        Assert.Equal(["46.67%", "100%"], Values(text, GaugeWidth));
        Assert.Contains("<span>성장 420 / 900</span><span>47%</span>", text);
        // 며칠인지는 브라우저가 적는다.
        Assert.Contains("<span>480개 남음</span><strong data-left=\"480\"></strong>", text);
        Assert.Equal(["arcane"], Values(text, "data-daily=\"([^\"]*)\""));
        // 구역마다 같은 칸이 있어 화면 읽기에는 구역도 알린다.
        Assert.Contains("aria-label=\"아케인심볼 하나당 하루에 얻는 수\"", text);
        Assert.Contains("<span>최대 레벨</span><span></span>", text);
    }

    [Fact]
    public async Task 올릴_수_있는_심볼과_레벨이_닿은_부가_효과를_또렷하게_적는다()
    {
        const string effect = "성장 레벨 11 이상: 시험 효과";
        var symbols = Symbols(
            new { symbol_name = "가", symbol_level = 10, symbol_growth_count = 250, symbol_require_growth_count = 100, symbol_other_effect_description = effect },
            new { symbol_name = "나", symbol_level = 11, symbol_growth_count = 0, symbol_require_growth_count = 0, symbol_other_effect_description = effect },
            new { symbol_name = "다", symbol_level = 11, symbol_growth_count = 1, symbol_require_growth_count = 2, symbol_other_effect_description = (string?)null });
        var text = await SymbolsPage(symbols);
        Assert.Contains("<span>성장 250 / 100</span><span class=\"ready\">지금 올릴 수 있음</span>", text);
        Assert.Equal(["1"], Values(text, "data-left=\"([^\"]*)\""));
        Assert.Single(Values(text, "class=\"(ready)\""));
        Assert.Equal(["symbol-effect secondary", "symbol-effect "], Values(text, "<p class=\"(symbol-effect[^\"]*)\">성장 레벨"));
        Assert.Contains("성장 중인 심볼 2개 · 지금 올릴 수 있음 1개", (await Post("overview", Responses(("stat", Fixture("stat")), ("symbol-equipment", symbols)))).Text);
    }

    [Fact]
    public async Task 심볼_그림은_넥슨_주소만_그린다()
    {
        const string nexon = "https://open.api.nexon.com/static/maplestory/item/icon/A";
        var text = await SymbolsPage(Symbols(new { symbol_name = "가", symbol_icon = nexon }, new { symbol_name = "나", symbol_icon = "https://example.com/icon.png" }));
        Assert.Equal([nexon], Values(text, "class=\"symbol-icon\">\\s*<img src=\"([^\"]*)\""));
        Assert.DoesNotContain("example.com", text);
    }

    [Fact]
    public async Task 코어는_종류의_차례로_묶고_모르는_종류는_맨_뒤에_모은다()
    {
        var text = await HexaPage(("hexamatrix-stat", Stat), ("hexamatrix", Matrix(
            ("가", 1, "공용 코어"), ("나", 29, "새 코어"), ("다", 30, "스킬 코어"), ("라", 31, "강화 코어"), ("마", 15, "마스터리 코어"), ("바", 1, "다른 코어"), ("사", 3, "스킬 코어"))));
        Assert.Equal(["지금까지 쓴 솔 에르다", "적용 중인 HEXA 스탯", "목표 레벨", "스킬 코어", "마스터리 코어", "강화 코어", "공용 코어", "기타", "프리셋 HEXA 스탯"], Values(text, "<h3>([^<]*)<"));
        Assert.Equal(["2개", "1개", "1개", "1개", "2개"], Values(text, "</h3><span[^>]*>([^<]*)<"));
        Assert.Equal(["다", "사", "마", "라", "가", "나", "바"], Values(text, "class=\"tile-name\" title=\"([^\"]*)\""));
    }

    [Fact]
    public async Task 만렙부터_색이_바뀌고_막대가_가득_찬다()
    {
        var text = await HexaPage(("hexamatrix", Matrix(("가", 29, "스킬 코어"), ("나", 30, "스킬 코어"), ("다", 31, "스킬 코어"))));
        Assert.Equal(["96.67%", "100%", "100%"], Values(text, GaugeWidth).Skip(2));
        Assert.Equal(["", "maxed", "maxed"], Values(text, "class=\"gauge ([^\"]*)\"").Skip(2));
        Assert.Equal(["Lv. 30", "Lv. 31"], Values(text, "class=\"tile-level number maxed\">([^<]*)<"));
    }

    [Fact]
    public async Task 코어에_쓴_솔_에르다와_조각을_맨_위에_모아_적는다()
    {
        var text = await HexaPage(("hexamatrix-stat", Stat), ("hexamatrix", Matrix(("가", 10, "스킬 코어"), ("무아지경", 1, "스킬 코어"), ("나", 30, "강화 코어"), ("다", 5, "새 코어"))));
        Assert.Equal(["160 / 1,794", "4,203 / 51,553"], Values(text, "class=\"erda-amount number\">([^<]*)<"));
        Assert.Equal(["8%", "8%"], Values(text, "<span class=\"number\">([0-9]+%)<"));
        Assert.Equal(["8.92%", "8.15%"], Values(text, GaugeWidth).Take(2));
        Assert.Contains("<tr><th>스킬 코어</th><td class=\"number\">37</td><td class=\"number\">820</td></tr>", text);
        Assert.Contains("드는 양을 모르는 코어 1개는 빼고 셌습니다.", text);
        Assert.DoesNotContain("지금까지 쓴 솔 에르다", await HexaPage(("hexamatrix-stat", Stat)));
    }

    [Fact]
    public async Task 더_올릴_코어에만_목표를_고르는_칸을_둔다()
    {
        const string select = "<select aria-label=\"([^\"]*)\"";
        var text = await HexaPage(("hexamatrix", Matrix(("가", 10, "스킬 코어"), ("나", 30, "강화 코어"), ("다", 5, "새 코어"), ("라", 0, "마스터리 코어"))));
        Assert.Equal(["가 목표 레벨", "라 목표 레벨"], Values(text, select));
        Assert.Equal(["10", "0"], Values(text, "data-level=\"([^\"]*)\""));
        Assert.Equal(["10", "20", "30", "0"], Values(text, "data-goal=\"([^\"]*)\""));
        Assert.Contains(HexaGoal.Guide, text);
        // 다 올렸거나 드는 수를 모르는 코어뿐이면 고를 것이 없다.
        text = await HexaPage(("hexamatrix", Matrix(("나", 30, "강화 코어"), ("다", 5, "새 코어"))));
        Assert.DoesNotContain(HexaGoal.Title, text);
        Assert.DoesNotContain("가진 조각", text);
    }

    [Fact]
    public async Task 브라우저가_더할_드는_수는_데스크톱의_목표와_같다()
    {
        (string Name, int Level, string Type)[] cores = [("가", 10, "스킬 코어"), ("무아지경", 1, "스킬 코어"), ("나", 29, "강화 코어"), ("다", 0, "마스터리 코어"), ("솔 야누스", 7, "공용 코어"), ("라", 19, "공용 코어"), ("마", 3, "스킬 코어")];
        var text = await HexaPage(("hexamatrix", Matrix(cores)));
        var costs = JsonSerializer.Deserialize<long[][][]>(Assert.Single(Values(text, "data-costs=\"([^\"]*)\"")))!;
        // 드는 수가 같은 코어는 같은 것을 가리킨다.
        Assert.Equal(6, costs.Length);
        var picked = Values(text, "data-cost=\"([^\"]*)\"").Zip(Values(text, "data-level=\"([^\"]*)\""), Values(text, "<select aria-label=\"([^\"]*) 목표 레벨\"")).ToList();
        Assert.Equal(cores.Length, picked.Count);
        foreach (var (cost, level, name) in picked)
        {
            var core = cores.Single(core => core.Name == name);
            Assert.Equal($"{core.Level}", level);
            var steps = costs[int.Parse(cost)];
            var from = core.Level == 0 ? [0, 0] : steps[core.Level - 1];
            Assert.Equal(
                HexaSpending.GoalsOf(new(core.Name, core.Level, 0, core.Type, [])).Select(goal => (goal.Level, goal.Cost.Erda, goal.Cost.Fragments)),
                steps.Select((step, index) => (index + 1, step[0] - from[0], step[1] - from[1])).Skip(core.Level));
        }
    }

    /// <summary>요청은 누구나 보낼 수 있다. 고를 레벨과 드는 수를 코어마다 적으면 한 번에 수백 KB 가 된다.</summary>
    [Fact]
    public async Task 코어가_많아도_응답이_길어지지_않는다()
    {
        async Task<int> LengthOf(int count) => (await HexaPage(("hexamatrix", Matrix([.. Enumerable.Range(0, count).Select(n => ($"코어 {n}", 1, "스킬 코어"))])))).Length;
        Assert.InRange((await LengthOf(Fragments.MaxItems) - await LengthOf(100)) / (Fragments.MaxItems - 100), 1, 1200);
    }

    [Fact]
    public async Task 코어의_이벤트_레벨은_더하지_않고_따로_적는다()
    {
        var matrix = JsonSerializer.Serialize(new
        {
            character_hexa_core_equipment = new[] { (0, 30), (12, 30), (15, 0) }.Select(core => new { hexa_core_level = core.Item1, hexa_core_event_level = core.Item2, hexa_core_type = "공용 코어" }),
        });
        var text = await HexaPage(("hexamatrix", matrix));
        Assert.Equal(["이벤트 Lv. 30", "Lv. 12 · 이벤트 Lv. 30", "Lv. 15"], Values(text, "class=\"tile-level[^>]*>([^<]*)<"));
        Assert.Equal(["100%", "100%", "50%"], Values(text, GaugeWidth).Skip(2));
        Assert.Contains("HEXA 코어 2 / 3 만렙", (await Post("overview", Responses(("stat", Fixture("stat")), ("hexamatrix", matrix)))).Text);
    }

    [Fact]
    public async Task HEXA_스탯은_없는_등급과_이름을_적지_않는다()
    {
        var text = await HexaPage(("hexamatrix-stat", Stat));
        Assert.Equal(["HEXA 스탯 I", "HEXA 스탯 III", "HEXA 스탯 I · 프리셋 1"], Values(text, "<h4>([^<]*)<"));
        Assert.Equal(["등급 21", "등급 5"], Values(text, "class=\"stat-grade secondary\">([^<]*)<"));
        Assert.Equal(["메인 · 가", "부가 · 나", "부가 · 다", "메인 · 라", "메인 · 마"], Values(text, "<dt[^>]*>([^<]*)<"));
        Assert.Equal(["Lv. 8", "Lv. 6", "Lv. 7", "Lv. 1", "Lv. 5"], Values(text, "<dd[^>]*>([^<]*)<"));
    }

    [Theory]
    [InlineData("{}"), InlineData("""{"symbol":null}"""), InlineData("""{"symbol":[]}""")]
    public async Task 빈_심볼은_없다고_알린다(string symbols) => Assert.Contains("장착한 심볼이 없습니다", await SymbolsPage(symbols));

    /// <summary>하나를 받지 못했으면 없다고 단정하지 않는다.</summary>
    [Fact]
    public async Task 빈_HEXA_는_둘_다_받았을_때만_없다고_알린다()
    {
        const string empty = "활성화된 HEXA 코어가 없습니다", unknown = "아직 불러온 HEXA 정보가 없습니다";
        Assert.Contains(empty, await HexaPage(("hexamatrix", "{}"), ("hexamatrix-stat", """{"character_hexa_stat_core":[]}""")));
        Assert.Contains(unknown, await HexaPage(("hexamatrix", "{}")));
        Assert.Contains(unknown, await HexaPage(("hexamatrix-stat", "{}")));
    }

    [Fact]
    public async Task 풀리지_않는_HEXA_는_이름을_돌려주고_나머지를_그린다()
    {
        const string names = "data-unreadable=\"([^\"]*)\"";
        var text = await HexaPage(("hexamatrix", Matrix(("가", 1, "스킬 코어"))), ("hexamatrix-stat", "[]"));
        Assert.Equal(["hexamatrix-stat"], Values(text, names));
        Assert.Contains("스킬 코어", text);

        text = await HexaPage(("hexamatrix", "1"), ("hexamatrix-stat", "[]"));
        Assert.Equal(["hexamatrix hexamatrix-stat"], Values(text, names));
        Assert.Contains("아직 불러온 HEXA 정보가 없습니다", text);

        Assert.DoesNotContain("data-unreadable", await HexaPage(("hexamatrix", "{}")));
    }

    [Theory]
    [InlineData("symbols", "{}"), InlineData("symbols", """{"basic":{"character_name":"가"}}"""), InlineData("symbols", """{"symbol-equipment":{}}""")]
    [InlineData("hexa", "{}"), InlineData("hexa", """{"hexamatrix":{},"hexamatrix-stat":{}}""")]
    public async Task 꼭_있어야_하는_것이_없으면_400_이다(string fragment, string body) =>
        Assert.Equal(HttpStatusCode.BadRequest, (await Post(fragment, body)).Response.StatusCode);

    [Theory]
    [InlineData("""{"symbol":"없음"}"""), InlineData("""{"symbol":[{"symbol_name":"가","symbol_force":"1000000001"}]}""")]
    public async Task 풀리지_않는_심볼은_400_이다(string symbols) =>
        Assert.Equal(HttpStatusCode.BadRequest, (await Post("symbols", Responses(("symbol-equipment", symbols)))).Response.StatusCode);

    [Theory]
    [InlineData(Fragments.MaxItems, HttpStatusCode.OK), InlineData(Fragments.MaxItems + 1, HttpStatusCode.RequestEntityTooLarge)]
    public async Task 심볼과_HEXA_의_수를_제한한다(int count, HttpStatusCode expected)
    {
        static string Empty(int count) => string.Join(',', Enumerable.Repeat("{}", count));
        Assert.Equal(expected, (await Post("symbols", Responses(("symbol-equipment", $$"""{"symbol":[{{Empty(count)}}]}""")))).Response.StatusCode);
        // 코어와 두 가지 스탯을 더해 센다.
        Assert.Equal(expected, (await Post("hexa", Responses(
            ("hexamatrix", $$"""{"character_hexa_core_equipment":[{{Empty(count - 200)}}]}"""),
            ("hexamatrix-stat", $$"""{"character_hexa_stat_core":[{{Empty(100)}}],"preset_hexa_stat_core":[{{string.Join(',', Enumerable.Repeat("""{"main_stat_name":"가"}""", 100))}}]}""")))).Response.StatusCode);
    }

    [Fact]
    public async Task 이름에_든_HTML_은_글자로_보인다()
    {
        const string attack = "\"><img src=x onerror=alert(1)>";
        foreach (var (fragment, name, body) in new[] { ("symbols", "symbol-equipment", Symbols(Symbol(attack, 1))), ("hexa", "hexamatrix", Matrix((attack, 1, "스킬 코어"))) })
        {
            var response = await client.PostAsync($"/fragments/{fragment}", new StringContent(Responses((name, body)), Encoding.UTF8, "application/json"), Cancellation);
            var html = await response.Content.ReadAsStringAsync(Cancellation);
            Assert.Contains("&lt;img src=x onerror=alert(1)&gt;", html);
            Assert.DoesNotContain("<img src=x", html);
        }
    }

    [Fact]
    public async Task 조각에_스타일과_스크립트를_적지_않는다()
    {
        Assert.DoesNotMatch(InlineCode, await SymbolsPage(Symbols(Symbol("가", 1))));
        Assert.DoesNotMatch(InlineCode, await HexaPage(("hexamatrix", Matrix(("가", 30, "스킬 코어"))), ("hexamatrix-stat", Stat)));
    }

    [Fact]
    public async Task 심볼과_HEXA_를_받았으면_개요의_점검과_요약에도_적는다()
    {
        var (_, text) = await Post("overview", Responses(
            ("stat", Fixture("stat")),
            ("symbol-equipment", Symbols(new { symbol_name = "아케인심볼 : 가", symbol_force = "220", symbol_require_growth_count = 900 }, Symbol("어센틱심볼 : 나", 70))),
            ("hexamatrix", Matrix(("가", 30, "스킬 코어"), ("나", 1, "스킬 코어")))));
        Assert.Contains("성장 중인 심볼 1개", text);
        Assert.Contains("아케인포스 +220 · 어센틱포스 +70", text);
        Assert.Contains("HEXA 코어 1 / 2 만렙", text);
        // 심볼 밖에서 오르는 몫이 있어 요약에는 스탯창의 값을 적는다.
        Assert.Contains("아케인포스 900 / 어센틱포스 100", Assert.Single(Values(text, "data-summary=\"([^\"]*)\"")));
    }

    [Fact]
    public async Task 풀리지_않는_심볼과_HEXA_가_있어도_개요를_그린다()
    {
        var (response, text) = await Post("overview", Responses(("stat", Fixture("stat")), ("symbol-equipment", "[]"), ("hexamatrix", "1")));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal((await Post("overview", Responses(("stat", Fixture("stat"))))).Text, text);
    }
}
