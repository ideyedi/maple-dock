using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using MapleDock.Core.Bosses;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;

namespace MapleDock.Web.Tests;

public sealed class WebTests(WebApplicationFactory<Program> factory) : FragmentTests(factory)
{
    private static string CharacterList(params (string Name, string World, string Job, int Level)[] characters) => JsonSerializer.Serialize(new
    {
        account_list = new[]
        {
            new
            {
                character_list = characters.Select((character, index) => new
                {
                    ocid = index.ToString(),
                    character_name = character.Name,
                    world_name = character.World,
                    character_class = character.Job,
                    character_level = character.Level,
                }),
            },
        },
    });

    [Fact]
    public async Task 카드는_레벨_순이고_월드는_한_줄씩이다()
    {
        var (response, text) = await Post("characters", CharacterList(
            ("나", "루나", "비숍", 200), ("가", "루나", "히어로", 200), ("다", "스카니아", "모르는직업", 250), ("라", "모르는월드", "아델", 210)));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/html", response.Content.Headers.ContentType?.MediaType);
        Assert.True(response.Headers.CacheControl?.NoStore);
        Assert.Equal(["다", "라", "가", "나"], Values(text, "data-name=\"([^\"]*)\""));
        Assert.Equal(["2", "3", "1", "0"], Values(text, "data-character=\"([^\"]*)\""));
        Assert.Equal(["전체", "스카니아", "모르는월드", "루나"], Values(text, "class=\"row-title\">([^<]*)<"));
        Assert.Contains("aria-label=\"가, 루나 히어로, 레벨 200\"", text);
    }

    [Fact]
    public async Task 카드_그림은_홈페이지_것이고_모르면_두지_않는다()
    {
        var (_, text) = await Post("characters", CharacterList(("가", "루나", "히어로", 200), ("나", "모르는월드", "모르는직업", 100)));
        Assert.Equal(["https://lwi.nexon.com/maplestory/guide/char_info/char1.png"], Values(text, "class=\"job\" src=\"([^\"]*)\""));
        Assert.Single(Values(text, "class=\"job muted\">(그림 없음)<"));
        // 월드 목록의 줄과 카드에 하나씩.
        Assert.Equal(2, Values(text, "src=\"(https://ssl[.]nexon[.]com/[^\"]*)\"").Count);
        Assert.All(Values(text, "<img class=\"job\"([^>]*)>"), image => Assert.Contains("loading=\"lazy\"", image));
    }

    [Fact]
    public async Task 개요를_그린다()
    {
        var (response, text) = await Post("overview", Responses(("stat", Fixture("stat"))));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        Assert.Equal(["overview"], Values(text, "data-page=\"([^\"]*)\""));
        Assert.All(
            ["스카니아 · 나이트로드 · 시험길드 길드", "Lv. 251", "45.678%", "1234만 5678", "스탯 공격력", "캐릭터 점검", "받은 자료에서는 특이 사항 없음"],
            expected => Assert.Contains(expected, text));
        // 0 으로 온 '재사용 대기시간 미적용'은 적지 않는다.
        Assert.Equal(
            ["재사용 대기시간 감소 1초", "재사용 대기시간 감소 3%", "속성 내성 무시 10%", "상태이상 추가 데미지 1%", "소환수 지속시간 증가 5%", "공격 속도 6"],
            Regex.Matches(Assert.Single(Values(text, "<h3>전투 보조</h3>((?s:.*?))</section>")), "<dt[^>]*>([^<]*)</dt><dd[^>]*>([^<]*)<").Select(line => $"{line.Groups[1].Value} {line.Groups[2].Value}"));
    }

    [Fact]
    public async Task 전투력_아래에_실전_예상_DPS_와_도움말을_둔다()
    {
        var (_, text) = await Post("overview", Responses(("stat", Fixture("stat"))));
        Assert.Equal(["실전 예상 DPS 약 130억~170억"], Values(text, "<div class=\"dps\">\\s*<p>([^<]*)</p>"));
        Assert.Equal(["DPS 설명"], Values(text, "popovertarget=\"dps-tip\"[^>]* aria-label=\"([^\"]*)\""));
        Assert.Equal([BossCutText.Dps], Values(text, "<div id=\"dps-tip\" class=\"tooltip\" popover>([^<]*)<button"));
        Assert.Equal(["허수딜 적기"], Values(text, "data-act=\"write-dummy\"[^>]*>([^<]*)<"));
        Assert.DoesNotMatch(InlineCode, text);

        var (_, unknown) = await Post("overview", Responses(("stat", Fixture("stat").Replace("\"전투력\"", "\"모르는 스탯\""))));
        Assert.Contains("<p class=\"power maple\">-</p>", unknown);
        Assert.DoesNotContain("DPS", unknown);
    }

    /// <summary>오래 접속하지 않은 캐릭터는 스탯이 비어 온다. 이름과 레벨까지 잃지 않고, 받지 못한 것과 풀리지 않은 것을 가린다.</summary>
    [Theory]
    [InlineData(null), InlineData("{}"), InlineData("[]")]
    public async Task 스탯이_없어도_개요에_이름과_레벨을_그린다(string? stat)
    {
        var (response, text) = await Post("overview", stat is null ? Responses() : Responses(("stat", stat)));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("class=\"banner thin\"", text);
        Assert.All(["스카니아 · 나이트로드 · 시험길드 길드", "아직 불러온 정보가 없습니다", "Lv. 251", "45.678%"], expected => Assert.Contains(expected, text));
        Assert.DoesNotContain("캐릭터 점검", text);
        Assert.Equal(stat is null ? [] : ["stat"], Values(text, "data-unreadable=\"([^\"]*)\""));
    }

    [Fact]
    public async Task 장비를_그린다()
    {
        var (response, text) = await Post("equipment", Responses(("item-equipment", Fixture("item-equipment"))));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(["equipment"], Values(text, "data-page=\"([^\"]*)\""));
        Assert.Equal(["프리셋 1 적용 중", "프리셋 2", "프리셋 3"], Values(text, "class=\"choice\"[^>]* data-preset[^>]*>([^<]*)<"));
        Assert.Equal(["지금 적용 중인 장비입니다.", "프리셋 1과 다른 자리 25곳을 점으로 표시했습니다.", "프리셋 1과 다른 자리 25곳을 점으로 표시했습니다."],
            Values(text, "class=\"difference secondary\">([^<]*)<"));
        Assert.Equal(75, Regex.Count(text, "role=\"radio\""));
        Assert.Contains("aria-label=\"모자: 시험용 모자 1\"", text);
        // 가장 많은 구간의 막대가 끝까지 찬다.
        Assert.Contains("class=\"fill\" width=\"100%\"", text);
    }

    [Fact]
    public async Task 옵션_합계의_방어율_무시는_곱해서_적는다()
    {
        static string Item(string slot, int ignore) => $$"""{"item_equipment_slot":"{{slot}}","item_name":"{{slot}}","item_total_option":{"ignore_monster_armor":"{{ignore}}"} }""";
        var (_, text) = await Post("equipment", Responses(("item-equipment",
            $$"""{"preset_no":1,"item_equipment":[],"item_equipment_preset_1":[{{Item("무기", 20)}},{{Item("모자", 15)}},{{Item("상의", 5)}},{{Item("하의", 5)}}],"item_equipment_preset_2":[{{Item("무기", 20)}}]}""")));
        Assert.Equal(["+38.6%", "+20%(-18.6%)", "+0%(-38.6%)"], Values(text, "(?s)방어율 무시</dt>\\s*<dd class=\"number\">(.*?)</dd>").Select(value => Regex.Replace(Regex.Replace(value, "<[^>]*>", ""), "\\s+", " ").Trim()));
    }

    [Fact]
    public async Task 장비를_받았으면_개요의_요약에도_적는다()
    {
        var (_, text) = await Post("overview", Responses(("stat", Fixture("stat")), ("item-equipment", Fixture("item-equipment"))));
        Assert.Contains("스타포스", Assert.Single(Values(text, "data-summary=\"([^\"]*)\"")));
    }

    /// <summary>하나라도 받지 않았으면 이상이 없다고 단정하지 않는다.</summary>
    [Fact]
    public async Task 점검할_것을_모두_받았을_때만_특이_사항이_없다고_적는다()
    {
        (string Name, string Response)[] received =
        [
            ("item-equipment", Fixture("item-equipment")), ("pet-equipment", "{}"), ("cashitem-equipment", "{}"),
            ("symbol-equipment", "{\"symbol\":[]}"), ("hexamatrix", "{\"character_hexa_core_equipment\":[]}"),
            ("scheduler", "{\"daily_contents\":[],\"weekly_contents\":[],\"boss_contents\":[]}"),
        ];
        async Task<string> Overview(IEnumerable<(string, string)> some) => (await Post("overview", Responses([("stat", Fixture("stat")), .. some]))).Text;
        Assert.Contains("모두 살펴봤습니다", await Overview(received));
        foreach (var (missing, name) in received.Zip(["장비", "펫", "캐시", "심볼", "HEXA", "오늘 일정"]))
        {
            var text = await Overview(received.Where(item => item != missing));
            Assert.Contains("받은 자료에서는 특이 사항 없음", text);
            Assert.Contains($"아직 받지 않은 자료: {name}<", text);
            // 적은 수와 부를 것이 같다. 내 키가 있을 때만 보인다.
            Assert.Contains("class=\"number own-key\"", text);
            Assert.Equal([$$"""{"{{missing.Name}}":"{{name}}"}"""], Values(text, "data-rest=\"({[^}]*})\"").Select(Regex.Unescape));
            Assert.Contains(">나머지 받기 · 호출 1건<", text);
        }
        Assert.Contains(">나머지 받기 · 호출 6건<", await Overview([]));
        Assert.DoesNotContain("fetch-rest", await Overview(received));
        Assert.DoesNotContain("fetch-rest", (await Post("overview", Responses(("stat", Fixture("stat")), ("is-past", "true")))).Text);
        // 닉네임으로 추가한 캐릭터에는 일정이 오지 않는다.
        Assert.Contains("모두 살펴봤습니다", await Overview([.. received.Where(item => item.Name != "scheduler"), ("is-added", "true")]));
    }

    /// <summary>풀리지 않는 것은 받지 않은 것으로 친다. 그 때문에 개요까지 잃지 않는다.</summary>
    [Theory]
    [InlineData("{}"), InlineData("[]"), InlineData("1")]
    public async Task 풀리지_않는_장비가_있어도_개요를_그린다(string gear)
    {
        var (response, text) = await Post("overview", Responses(("stat", Fixture("stat")), ("item-equipment", gear)));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal((await Post("overview", Responses(("stat", Fixture("stat"))))).Text, text);
    }

    /// <summary>장비 프리셋이 없던 때(2024-01-19 전)의 장비. 이날 보기에서도 같다.</summary>
    [Theory]
    [InlineData(false), InlineData(true)]
    public async Task 프리셋이_없던_때의_장비는_프리셋_1_로_그린다(bool isPast)
    {
        var old = JsonNode.Parse(Fixture("item-equipment"))!.AsObject();
        foreach (var name in new[] { "preset_no", "item_equipment_preset_1", "item_equipment_preset_2", "item_equipment_preset_3" }) old[name] = null;
        var body = Responses(("item-equipment", old.ToJsonString()));
        var (response, text) = await Post("equipment", isPast ? body.Insert(1, "\"is-past\":true,") : body);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(["프리셋 1 적용 중", "프리셋 2", "프리셋 3"], Values(text, "class=\"choice\"[^>]* data-preset[^>]*>([^<]*)<"));
        Assert.Equal(old["item_equipment"]!.AsArray().Count, Values(text, "role=\"radio\"[^>]* data-item=\"([^\"]*)\"").Count());
    }

    /// <summary>프리셋마다 든 장비. 자리와 이름 말고는 넘긴 것만 채운다.</summary>
    private static string Gear(int? applied, params (string Slot, string Name, string Fields)[][] presets) => $$"""
        {"preset_no":{{applied?.ToString() ?? "null"}},"item_equipment":[]{{string.Concat(presets.Select((items, index) =>
            $",\"item_equipment_preset_{index + 1}\":[{string.Join(',', items.Select(item => $$"""{"item_equipment_slot":"{{item.Slot}}","item_equipment_part":"부위","item_name":"{{item.Name}}"{{item.Fields}}}"""))}]"))}}}
        """;

    private async Task<string> Equipment(string gear) => (await Post("equipment", Responses(("item-equipment", gear)))).Text;

    [Fact]
    public async Task 보이는_것이_모두_같은_장비만_상세를_함께_쓴다()
    {
        const string total = ",\"item_total_option\":{\"str\":\"7\"}";
        var text = await Equipment(Gear(1,
            [("모자", "가", total), ("신발", "나", "")],
            [("모자", "가", total), ("신발", "나", ",\"soul_name\":\"소울\"")],
            [("모자", "가", ",\"item_total_option\":{\"str\":\"8\"}")]));
        Assert.Equal(["0", "1", "2", "3"], Values(text, "<article[^>]* data-item=\"([^\"]*)\""));
        Assert.Equal(["0", "1", "0", "2", "3"], Values(text, "role=\"radio\"[^>]* data-item=\"([^\"]*)\""));
        // 2번은 소울이 다르고 3번은 신발이 없다.
        Assert.Equal(2, Regex.Count(text, "프리셋 1과 다른 자리 1곳을 점으로 표시했습니다."));
        Assert.Equal(2, Values(text, "(class=\"differs\")").Count());
        Assert.Equal(["다른 점: 소울"], Values(text, ">(다른 점: [^<]*)<"));
    }

    [Fact]
    public async Task 프리셋_비교에_에디셔널_등급과_다른_점을_적는다()
    {
        const string epic = ",\"potential_option_grade\":\"유니크\",\"additional_potential_option_grade\":\"에픽\",\"additional_potential_option_1\":\"STR +6\"";
        var text = await Equipment(Gear(1, [("모자", "가", epic)], [("모자", "가", epic.Replace("+6", "+7") + ",\"item_add_option\":{\"str\":\"5\"}")], [("모자", "나", "")]));
        Assert.Equal(["에디셔널 에픽", "에디셔널 에픽"], Values(text, "<span class=\"grade epic\">([^<]*)<"));
        Assert.Equal(["다른 점: 에디셔널, 추가옵션"], Values(text, ">(다른 점: [^<]*)<"));
    }

    [Fact]
    public async Task 프리셋마다_맞춘_세트를_적는다()
    {
        var text = await Equipment(Gear(1,
            [("모자", "앱솔랩스 모자", ""), ("장갑", "앱솔랩스 장갑", ""), ("벨트", "몽환의 벨트", ""), ("펜던트", "고통의 근원", ""), ("눈장식", "마력이 깃든 안대", "")],
            [("모자", "가", "")],
            []));
        Assert.Equal(["칠흑 3세트 · 앱솔랩스 2세트", "맞춘 세트가 없습니다."],
            Values(text, "class=\"sets\">([^<]*)<").Select(sets => System.Net.WebUtility.HtmlDecode(sets).Replace('\u00A0', ' ')));
        Assert.Equal(2, Regex.Count(text, "이벤트 세트는 빼고 셌습니다."));
    }

    [Fact]
    public async Task 한벌옷을_입으면_하의_자리가_비었다고_하지_않는다()
    {
        var text = await Equipment(Gear(1, [("상의", "가", "")], [("상의", "나", "")]).Replace("\"부위\",\"item_name\":\"가\"", "\"한벌옷\",\"item_name\":\"가\""));
        Assert.Equal(["하의: 한벌옷", "하의", "하의"], Values(text, "aria-label=\"(하의[^\"]*)\""));
        Assert.Equal(["한벌옷이 하의 자리까지 차지합니다.", "하의 자리가 비어 있습니다.", "하의 자리가 비어 있습니다."], Values(text, "data-empty=\"([^\"]*하의[^\"]*)\""));
        Assert.Single(Values(text, "<span>(한벌옷)</span>"));
    }

    [Fact]
    public async Task 장비의_상세를_적는다()
    {
        const string rest = """
            ,"starforce":"12","scroll_upgrade":"4","scroll_upgradeable_count":"1","date_expire":"2030-01-02T23:59+09:00","soul_name":"소울","soul_option":"공격력 +3%"
            ,"item_total_option":{"str":"30","all_stat":"6","max_hp":"0"},"item_base_option":{"str":"10"},"item_add_option":{"all_stat":"6"},"item_etc_option":{"str":"8"},"item_starforce_option":{"str":"12"}
            ,"potential_option_grade":"레전드리","potential_option_1":"보스 몬스터 데미지 +40%","additional_potential_option_grade":"모르는등급"
            """;
        var text = await Equipment(Gear(null, [("무기", "가", rest)]));
        Assert.Equal(["★★★★★", "★★★★★", "★★"], Values(text, "<span class=\"star\"[^>]*>(★+)<"));
        Assert.Equal(["STR+3010812", "올스탯+6%6%"], Values(text, "<tr><th>(.*?)</tr>").Where(row => !row.StartsWith("옵션") && !row.StartsWith("잠재")).Select(row => Regex.Replace(row, "<[^>]*>", "")));
        Assert.Contains(">부위 · 주문서 4회, 남은 횟수 1<", text);
        Assert.Contains(">부위 · 특수 반지 레벨 4 · 가위 3회 남음<", await Equipment(Gear(1, [("반지1", "가", ",\"special_ring_level\":4,\"cuttable_count\":\"3\"")])));
        Assert.Contains("2030년 1월 2일 23:59까지", text);
        Assert.Contains("class=\"grade legendary\">잠재능력 레전드리<", text);
        Assert.Contains("class=\"grade \">에디셔널 잠재능력 모르는등급<", text);
        Assert.DoesNotContain("exceptional", text);
        Assert.Contains("기간 만료", await Equipment(Gear(1, [("무기", "가", ",\"date_expire\":\"expired\"")])));
    }

    [Fact]
    public async Task 잠재능력은_옵션_합계와_따로_더한다()
    {
        const string rest = ",\"potential_option_grade\":\"레전드리\",\"potential_option_1\":\"INT +12%\",\"potential_option_2\":\"LUK +9%\"";
        var gear = Gear(1, [("모자", "가", rest + ",\"item_total_option\":{\"int\":\"5\"}")], [("모자", "나", rest.Replace("LUK +9%", "스킬 재사용 대기시간 -1초"))], [("모자", "다", rest.Replace("LUK +9%", "데미지 9% 증가"))]);
        var text = await Equipment(gear.Replace("{\"preset_no\"", "{\"character_class\":\"비숍\",\"preset_no\""));
        Assert.Contains("<h3>주요 옵션 합계<span class=\"secondary\">잠재능력 제외</span></h3>", text);
        Assert.Contains("<h3>잠재능력 합계<span class=\"secondary\">에디셔널, 소울 포함</span></h3>", text);
        Assert.Equal(["INT +5", "INT +12%", "INT +0 (-5)", "INT +12%", "재사용 대기시간 -1초 (-1초)", "INT +0 (-5)", "INT +12%"],
            Values(text, "<div class=\"total\">((?s:.*?))</div>").Select(row => Regex.Replace(Regex.Replace(row, "<[^>]*>", " "), @"\s+", " ").Trim()));
        Assert.Equal(["(-1초)"], Values(text, "<span class=\"more\">([^<]*)<"));
        Assert.Equal(["읽지 못한 줄 1개는 빠졌습니다."], Values(text, "<p class=\"missed secondary\">([^<]*)<"));
    }

    [Fact]
    public async Task 추가옵션이_몇급인지_적는다()
    {
        var gear = Gear(1, [("모자", "가", ",\"item_add_option\":{\"luk\":\"60\",\"attack_power\":\"5\",\"all_stat\":\"5\"}"), ("신발", "나", "")]);
        var text = await Equipment(gear.Replace("{\"preset_no\"", "{\"character_class\":\"나이트로드\",\"preset_no\""));
        Assert.Equal(["추가옵션 130급"], Values(text, "<strong class=\"additional\">([^<]*)<"));
        Assert.Contains("LUK 1 = 1급, 공격력 1 = 4급, 올스탯 1% = 10급", text);
        // 직업을 모르면 셀 기준이 없다.
        Assert.DoesNotContain("additional-grade", await Equipment(gear));
    }

    [Fact]
    public async Task 봉인과_소울_잠재능력과_익셉셔널을_적는다()
    {
        var text = await Equipment(Gear(1, [("무기", "가", """
            ,"potential_option_grade":"레전드리","potential_option_flag":"true","additional_potential_option_flag":"true"
            ,"soul_potential_grade":"유니크","soul_potential_amplified_grade":2,"soul_potential_option_1":"공격력 +9%"
            ,"item_exceptional_option":{"str":"15","exceptional_upgrade":1}
            """)], [("무기", "가", ",\"potential_option_grade\":\"레전드리\"")]));
        // 봉인만 달라도 상세를 따로 둔다.
        Assert.Equal(["0", "1"], Values(text, "<article[^>]* data-item=\"([^\"]*)\""));
        Assert.Equal(["잠재능력 레전드리 · 봉인", "에디셔널 잠재능력 · 봉인", "소울 잠재능력 유니크 · 증폭 2단계", "잠재능력 레전드리"], Values(text, "<h4 class=\"grade [a-z]*\">([^<]*)<"));
        Assert.Contains("공격력 +9%", text);
        Assert.Contains(">익셉셔널 강화 1회: STR +15. 표에 익셉셔널 칸이 없어 총합이 나머지 칸의 합과 다를 수 있습니다.<", text);
    }

    [Fact]
    public async Task 합계는_적용_중인_프리셋과의_차이까지_적는다()
    {
        static string Str(int value) => $",\"starforce\":\"17\",\"item_total_option\":{{\"str\":\"{value}\"}}";
        var text = await Equipment(Gear(2, [("모자", "가", Str(5))], [("모자", "나", Str(8))], [("모자", "다", Str(9))]));
        Assert.Equal(["2"], Values(text, "class=\"gear\" data-preset=\"([^\"]*)\""));
        Assert.Equal(["+5 (-3)", "+8", "+9 (+1)"], Values(text, "<dd class=\"number\">((?s:.*?))</dd>").Select(value => Regex.Replace(value, "(<[^>]*>|\\s)+", " ").Trim()));
        Assert.Equal(["합계 17", "합계 17", "합계 17"], Values(text, ">(합계 [^<]*)<"));
    }

    /// <summary>게임에 자리가 새로 생겨도 빠뜨리지 않는다. 그 자리는 비교에도 나온다.</summary>
    [Fact]
    public async Task 모르는_자리와_빈_자리도_둔다()
    {
        var text = await Equipment(Gear(9, [("모자", "가", "")], [("새 자리", "나", "")]));
        Assert.Contains("aria-label=\"새 자리: 나\"", text);
        Assert.Contains("새 자리 자리가 비어 있습니다.", text);
        Assert.Contains("aria-label=\"무기\"", text);
        // 적용 중인 번호를 믿을 수 없으면 1번부터 보인다.
        Assert.Equal(["1"], Values(text, "class=\"gear\" data-preset=\"([^\"]*)\""));
        Assert.DoesNotContain("적용 중<", text);
    }

    [Fact]
    public async Task 모르는_직업과_월드도_그린다()
    {
        var basic = Fixture("basic").Replace("나이트로드", "모르는직업").Replace("스카니아", "모르는월드").Replace("https://example.com/character", "");
        var (response, text) = await Post("overview", Responses(("basic", basic), ("stat", Fixture("stat"))));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("모르는월드 · 모르는직업", text);
        Assert.Contains("hero/default.", Assert.Single(Values(text, "<img[^>]* src=\"([^\"]*)\"")));
        Assert.DoesNotContain("class=\"shield", text);
    }

    [Fact]
    public async Task 캐릭터_그림은_넥슨_주소만_그린다()
    {
        const string nexon = "https://open.api.nexon.com/static/maplestory/character/look/A";
        var (_, text) = await Post("overview", Responses(("basic", Fixture("basic").Replace("https://example.com/character", nexon)), ("stat", Fixture("stat"))));
        Assert.Contains($"data-address=\"{nexon}\"", text);
        (_, text) = await Post("overview", Responses(("stat", Fixture("stat"))));
        Assert.DoesNotContain("example.com", text);
    }

    [Fact]
    public async Task 이름에_든_HTML_은_글자로_보인다()
    {
        const string attack = "<img src=x onerror=alert(1)>";
        var responses = new[]
        {
            await client.PostAsync("/fragments/characters", Json(Fixture("character-list").Replace("시험캐릭터", attack).Replace("ocid-1", "'><b>")), Cancellation),
            await client.PostAsync("/fragments/equipment", Json(Responses(
                ("basic", Fixture("basic").Replace("시험캐릭터", attack)), ("item-equipment", Fixture("item-equipment").Replace("시험용 모자 1", attack)))), Cancellation),
        };
        foreach (var response in responses)
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var html = await response.Content.ReadAsStringAsync(Cancellation);
            Assert.Contains("&lt;img src=x onerror=alert(1)&gt;", html);
            Assert.DoesNotContain("<img src=x", html);
            Assert.DoesNotContain("<b>", html);
        }

        static StringContent Json(string json) => new(json, Encoding.UTF8, "application/json");
    }

    [Theory]
    [InlineData("characters", ""), InlineData("characters", "{"), InlineData("characters", "null"), InlineData("characters", "[]"), InlineData("characters", """{"account_list":"없음"}""")]
    [InlineData("overview", ""), InlineData("overview", "{"), InlineData("overview", "null"), InlineData("overview", "[]"), InlineData("overview", "{}")]
    [InlineData("overview", """{"basic":{},"stat":{}}"""), InlineData("overview", """{"basic":1,"stat":null}""")]
    [InlineData("equipment", "{}"), InlineData("equipment", """{"basic":{},"item-equipment":"\ud800"}""")]
    public async Task 형식이_틀리면_400_이다(string fragment, string body)
    {
        var (response, text) = await Post(fragment, body);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("응답을 해석하지 못했습니다.", text);
        Assert.True(response.Headers.Contains("Content-Security-Policy"));
        Assert.True(response.Headers.CacheControl?.NoStore);
    }

    [Fact]
    public async Task UTF8_이_아닌_본문도_400_이다()
    {
        var content = new ByteArrayContent([.. "{\"account_list\":[{\"character_list\":[{\"ocid\":\""u8, 0xFF, .. "\"}]}]}"u8]);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        Assert.Equal(HttpStatusCode.BadRequest, (await Post("characters", content)).Response.StatusCode);
    }

    [Theory]
    [InlineData("text/plain"), InlineData("application/x-www-form-urlencoded"), InlineData(null)]
    public async Task JSON_이_아니면_받지_않는다(string? type)
    {
        var content = new ByteArrayContent(Encoding.UTF8.GetBytes(Fixture("character-list")));
        content.Headers.ContentType = type is null ? null : new MediaTypeHeaderValue(type);
        Assert.Equal(HttpStatusCode.UnsupportedMediaType, (await Post("characters", content)).Response.StatusCode);
    }

    [Theory]
    [InlineData(Fragments.MaxBody, HttpStatusCode.OK), InlineData(Fragments.MaxBody + 1, HttpStatusCode.RequestEntityTooLarge)]
    public async Task 본문_크기를_제한한다(int size, HttpStatusCode expected)
    {
        var body = """{"account_list":[]}""".PadRight(size);
        Assert.Equal(expected, (await Post("characters", body)).Response.StatusCode);

        using var chunked = new HttpRequestMessage(HttpMethod.Post, "/fragments/characters") { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        chunked.Headers.TransferEncodingChunked = true;
        Assert.Equal(expected, (await client.SendAsync(chunked, Cancellation)).StatusCode);
    }

    private async Task<HttpResponseMessage> PostPacked(string fragment, byte[] body, string encoding = "gzip")
    {
        var content = new ByteArrayContent(body) { Headers = { ContentType = new MediaTypeHeaderValue("application/json"), ContentEncoding = { encoding } } };
        return (await Post(fragment, content)).Response;
    }

    private static byte[] Gzip(string text)
    {
        using var compressed = new MemoryStream();
        using (var gzip = new GZipStream(compressed, CompressionMode.Compress)) gzip.Write(Encoding.UTF8.GetBytes(text));
        return compressed.ToArray();
    }

    /// <summary>한도는 푼 크기로 센다. 끝의 것은 60KB 로 압축한 64MB 다.</summary>
    [Theory]
    [InlineData(Fragments.MaxBody, HttpStatusCode.OK), InlineData(Fragments.MaxBody + 1, HttpStatusCode.RequestEntityTooLarge), InlineData(64 * 1024 * 1024, HttpStatusCode.RequestEntityTooLarge)]
    public async Task 압축한_본문도_푼_크기를_제한한다(int size, HttpStatusCode expected) =>
        Assert.Equal(expected, (await PostPacked("characters", Gzip("""{"account_list":[]}""".PadRight(size)))).StatusCode);

    /// <summary>큰 본문을 끝까지 풀지 않는다. 끝이 없는 본문도 한도에서 멈춘다.</summary>
    [Fact]
    public async Task 한도를_넘으면_더_읽지_않는다()
    {
        var endless = new EndlessStream();
        var context = new DefaultHttpContext { Request = { ContentType = "application/json", Body = endless } };
        var result = await Fragments.RenderAsync(context.Request, _ => throw new InvalidOperationException());
        Assert.Equal(StatusCodes.Status413PayloadTooLarge, Assert.IsAssignableFrom<IStatusCodeHttpResult>(result).StatusCode);
        Assert.InRange(endless.Sent, Fragments.MaxBody, 2 * Fragments.MaxBody);
    }

    private sealed class EndlessStream : MemoryStream
    {
        public long Sent { get; private set; }

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            buffer.Span.Fill((byte)' ');
            Sent += buffer.Length;
            return ValueTask.FromResult(buffer.Length);
        }
    }

    [Fact]
    public async Task 압축이_깨졌으면_400_이다()
    {
        var body = Gzip(Fixture("character-list"));
        foreach (var (broken, encoding) in new[] { (Encoding.UTF8.GetBytes("{}"), "gzip"), (body[..^20], "gzip"), (body, "br"), (body, "deflate") })
        {
            Assert.Equal(HttpStatusCode.BadRequest, (await PostPacked("characters", broken, encoding)).StatusCode);
        }
    }

    [Theory]
    [InlineData(Fragments.MaxObjects, HttpStatusCode.OK), InlineData(Fragments.MaxObjects + 1, HttpStatusCode.RequestEntityTooLarge)]
    public async Task 묶음_수를_제한한다(int count, HttpStatusCode expected)
    {
        // 바깥 묶음까지 세어 count 개다.
        var accounts = string.Join(',', Enumerable.Repeat("{}", count - 1));
        Assert.Equal(expected, (await Post("characters", $$"""{"account_list":[{{accounts}}]}""")).Response.StatusCode);
    }

    [Theory]
    [InlineData(Fragments.MaxCharacters, HttpStatusCode.OK), InlineData(Fragments.MaxCharacters + 1, HttpStatusCode.RequestEntityTooLarge)]
    public async Task 캐릭터_수를_제한한다(int count, HttpStatusCode expected)
    {
        // 계정을 합쳐 센다.
        static string Characters(int count) => $$"""{"character_list":[{{string.Join(',', Enumerable.Repeat("""{"ocid":"0","character_name":"가"}""", count))}}]}""";
        Assert.Equal(expected, (await Post("characters", $$"""{"account_list":[{{Characters(1000)}},{{Characters(count - 1000)}}]}""")).Response.StatusCode);
    }

    /// <summary>한도 안에서도 이름을 길게 채운 목록 넷을 한꺼번에 그리면 메모리가 모자란다.</summary>
    [Fact]
    public async Task 캐릭터_목록은_하나씩_그린다()
    {
        await Fragments.LargeGate.WaitAsync(Cancellation);
        var drawing = Post("characters", Fixture("character-list"));
        try
        {
            await Task.Delay(200, Cancellation);
            Assert.False(drawing.IsCompleted);
        }
        finally
        {
            Fragments.LargeGate.Release();
        }
        Assert.Equal(HttpStatusCode.OK, (await drawing).Response.StatusCode);
    }

    [Theory]
    [InlineData(Fragments.MaxItems, HttpStatusCode.OK), InlineData(Fragments.MaxItems + 1, HttpStatusCode.RequestEntityTooLarge)]
    public async Task 장비_수를_제한한다(int count, HttpStatusCode expected)
    {
        var items = Enumerable.Range(0, count).Select(index => ($"자리{index}", "가", "")).ToArray();
        Assert.Equal(expected, (await Post("equipment", Responses(("item-equipment", Gear(1, items[..100], items[100..]))))).Response.StatusCode);
    }

    [Theory]
    [InlineData("+"), InlineData("&"), InlineData("<"), InlineData("\\u002b")]
    public async Task 바꿔_적을_글자_수를_제한한다(string character)
    {
        string Named(int count) => $$"""{"account_list":[{"character_list":[{"ocid":"0","character_name":"{{string.Concat(Enumerable.Repeat(character, count))}}"}]}]}""";
        Assert.Equal(HttpStatusCode.OK, (await Post("characters", Named(Fragments.MaxEscapes))).Response.StatusCode);
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, (await Post("characters", Named(Fragments.MaxEscapes + 1))).Response.StatusCode);
    }

    /// <summary>같은 장비를 거듭 그리면 커진다. 한글을 숫자로 바꿔 적어도 커진다.</summary>
    [Fact]
    public async Task 장비_조각은_작고_압축해_보낸다()
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/fragments/equipment")
        {
            Content = new StringContent(Responses(("item-equipment", Fixture("item-equipment"))), Encoding.UTF8, "application/json"),
            Headers = { { "Accept-Encoding", "gzip, br" } },
        };
        var response = await client.SendAsync(request, Cancellation);
        Assert.Equal(["gzip"], response.Content.Headers.ContentEncoding);
        var body = await response.Content.ReadAsByteArrayAsync(Cancellation);
        Assert.InRange(body.Length, 1, 25 * 1024);
        using var html = new MemoryStream();
        await new GZipStream(new MemoryStream(body), CompressionMode.Decompress).CopyToAsync(html, Cancellation);
        Assert.InRange(html.Length, 1, 220 * 1024);
        Assert.Contains("시험용 모자 1", Encoding.UTF8.GetString(html.ToArray()));
    }

    [Theory]
    [InlineData("/", HttpStatusCode.OK), InlineData("/notices", HttpStatusCode.OK), InlineData("/app.js", HttpStatusCode.OK), InlineData("/app.css", HttpStatusCode.OK)]
    [InlineData("/none", HttpStatusCode.NotFound)]
    public async Task 모든_응답에_보안_헤더가_있다(string path, HttpStatusCode expected)
    {
        var response = await client.GetAsync(path, Cancellation);
        Assert.Equal(expected, response.StatusCode);
        Assert.Equal(
            "default-src 'none'; script-src 'self' 'wasm-unsafe-eval'; style-src 'self'; font-src 'self'; connect-src 'self' https://open.api.nexon.com https://lwi.nexon.com; "
            + "img-src 'self' https://open.api.nexon.com https://ssl.nexon.com https://lwi.nexon.com; form-action 'none'; base-uri 'none'; frame-ancestors 'none'",
            Assert.Single(response.Headers.GetValues("Content-Security-Policy")));
        Assert.Equal("nosniff", Assert.Single(response.Headers.GetValues("X-Content-Type-Options")));
        Assert.Equal("no-referrer", Assert.Single(response.Headers.GetValues("Referrer-Policy")));
    }

    /// <summary>주소만 받은 사람이 보는 글이다. 화면이 늘면 이 글도 늘린다.</summary>
    [Fact]
    public async Task 페이지_설명과_링크_미리보기에_화면의_이름이_있다()
    {
        var html = await client.GetStringAsync("/", Cancellation);
        var description = Assert.Single(Values(html, "name=\"description\" content=\"([^\"]*)\""));
        Assert.Equal(description, Assert.Single(Values(html, "property=\"og:description\" content=\"([^\"]*)\"")));
        // 개요에서 보는 것은 스탯이다.
        Assert.All(Values(html, "class=\"tab-name\">([^<]*)<").Select(name => name == "개요" ? "스탯" : name).Concat(["강화 통계", "소식", "매물 추옵"]), name => Assert.Contains(name, description));
    }

    /// <summary>표의 이름과 안내는 데스크톱의 화면에 적힌 것과 같다. 숫자가 든 문구는 enhancement.js 에 옮겨 적은 것이라 여기서 보지 못한다.</summary>
    [Fact]
    public async Task 강화_통계의_문구가_데스크톱과_같다()
    {
        var html = WebUtility.HtmlDecode(await client.GetStringAsync("/", Cancellation));
        var screen = Assert.Single(Values(html, "(<section id=\"enhancement\"(?s:.*?)</section>\\s*</main>)"));
        Assert.Matches("^<section[^>]* hidden", screen);
        var texts = Values(Fixture("EnhancementView.axaml"), " (?:Text|Content)=\"([^\"{]+)\"");
        Assert.NotEmpty(texts);
        // 하루만 보는 줄은 첫 화면이 커지지 않게 모듈이 만든다.
        var script = await client.GetStringAsync("/enhancement.js", Cancellation);
        Assert.All(texts, text => Assert.Contains(text, text == "기간 전체로" ? script : screen));
    }

    /// <summary>키 없이 쓰는 도구는 넥슨을 부르지 않는 것뿐이다. 도구를 더할 때 잘못 붙이면 여기서 드러난다.</summary>
    [Fact]
    public async Task 키_없이는_매물_계산만_쓴다()
    {
        var html = await client.GetStringAsync("/", Cancellation);
        Assert.Equal(["open-listing"], Values(html, "<(?:button|a)[^>]* id=\"([^\"]*)\"[^>]* data-keyless"));
    }

    /// <summary>키를 넣을지 정하는 데 필요한 말은 접힌 곳에 들어가면 안 된다.</summary>
    [Fact]
    public async Task 키를_보내지_않는다는_말은_접지_않는다()
    {
        var html = WebUtility.HtmlDecode(await client.GetStringAsync("/", Cancellation));
        foreach (var pattern in new[] { "(<section id=\"key-setup\"(?s:.*?)</section>)", "(<dialog id=\"key-dialog\"(?s:.*?)</dialog>)" })
        {
            Assert.Contains("키는 이 브라우저에만 저장하고 우리 서버로 보내지 않습니다.", Regex.Replace(Assert.Single(Values(html, pattern)), "<details>(?s:.*?)</details>", ""));
        }
    }

    /// <summary>스크립트가 돌지 않으면 폼이 그대로 제출된다. 이름이 없는 입력칸은 실리지 않는다.</summary>
    [Fact]
    public async Task 키_입력칸은_폼으로_나가지_않는다()
    {
        var html = await client.GetStringAsync("/", Cancellation);
        var inputs = Values(html, "(<input[^>]*>)");
        Assert.All(inputs, input => Assert.DoesNotMatch(@"\sname\s*=", input));
        var input = Assert.Single(inputs, input => input.Contains("id=\"key\""));
        Assert.Contains("type=\"password\"", input);
        Assert.Contains("autocomplete=\"off\"", input);
        Assert.DoesNotMatch(InlineCode, html);
    }

    [Fact]
    public async Task 조각에_스타일과_스크립트를_적지_않는다()
    {
        foreach (var (fragment, body) in new[]
                 {
                     ("characters", Fixture("character-list")), ("overview", Responses(("stat", Fixture("stat")))), ("equipment", Responses(("item-equipment", Fixture("item-equipment")))),
                     ("expiration", Responses(("item-equipment", Fixture("item-equipment")))), ("history", Responses(("records", """{"items":[],"days":[]}"""))), ("news", "{}"),
                 })
        {
            Assert.DoesNotMatch(InlineCode, (await Post(fragment, body)).Text);
        }
    }

    /// <summary>데스크톱에서 연결한 파일까지 모두 지문이 붙은 주소로 나온다.</summary>
    [Fact]
    public async Task 그림과_서체와_스타일을_지문이_붙은_주소로_준다()
    {
        var html = await client.GetStringAsync("/", Cancellation) + (await Post("overview", Responses(("stat", Fixture("stat"))))).Text;
        var addresses = Values(html, "(?:src|href|data-font|data-style)=\"([^\":]+[.](?:webp|png|ttf|css|svg|ico))\"");
        Assert.Equal(["app", "character", "enhancement", "equipment", "growth", "history", "icon", "loadout", "maplestory-bold", "news", "offline", "overview", "scheduler", "settings", "skills", "thief", "touch-icon", "weekly-boss"],
            addresses.Select(address => Path.GetFileName(address).Split('.')[0]).Distinct().Order(StringComparer.Ordinal));
        foreach (var address in addresses)
        {
            Assert.Matches(@"[.][0-9a-z]{10}[.]\w+$", address);
            Assert.NotEmpty(await client.GetByteArrayAsync(address, Cancellation));
        }
    }

    /// <summary>캐릭터 목록이 와야 보이는 화면의 모양은 첫 화면이 커지지 않게 따로 받는다. 목록 없이 여는 화면이 거기에만 있는 이름을 쓰면 모양 없이 보인다.</summary>
    [Fact]
    public async Task 목록_없이_여는_화면은_먼저_받는_모양만_쓴다()
    {
        var home = await client.GetStringAsync("/", Cancellation);
        Assert.Equal(["app"], Values(home, "rel=\"(?:stylesheet|preload)\" href=\"([^.\"]*)"));
        Assert.StartsWith("character.", Assert.Single(Values(home, "data-style=\"([^\"]*)\"")));

        var needsList = "<section id=\"(?:character|weekly-boss|compare|dummy-damage)\"(?s:.*?)(?=<section id=\"(?:news|listing|enhancement|dummy-damage)\")";
        Assert.Equal(4, Regex.Count(home, needsList));
        var html = Regex.Replace(home, needsList, "") + await client.GetStringAsync("/notices", Cancellation)
            + (await Post("news", """{"notice":{"notice":[{"title":"시험","url":"https://maplestory.nexon.com/News/1","date":"2026-01-02T10:00+09:00"}]}}""")).Text
            + (await Post("listing", """{"main":"dex","stat":60}""")).Text;
        var used = Values(html, " class=\"([^\"]*)\"").SelectMany(names => names.Split(' ', StringSplitOptions.RemoveEmptyEntries));
        Assert.Contains("news-row", used);
        Assert.Contains("listing-grade", used);

        var late = await NamesIn("/character.css");
        Assert.Contains("banner", late);
        Assert.Empty(used.Intersect(late.Except(await NamesIn("/app.css"))));

        async Task<List<string>> NamesIn(string address) => Values(Regex.Replace(await client.GetStringAsync(address, Cancellation), @"/[*](?s:.*?)[*]/", ""), "[.]([a-z][a-z0-9-]*)");
    }

    [Fact]
    public async Task 검색_로봇은_첫_화면만_본다()
    {
        Assert.Equal(["User-agent: *", "Disallow: /fragments"], (await client.GetStringAsync("/robots.txt", Cancellation)).Split('\n', StringSplitOptions.RemoveEmptyEntries));
        Assert.DoesNotContain("noindex", await client.GetStringAsync("/", Cancellation));
    }

    /// <summary>모듈이 받아지지 않은 것을 알리려면 모듈이 아니어야 하고 먼저 돌아야 한다.</summary>
    [Fact]
    public async Task 모듈보다_먼저_실패를_듣는다()
    {
        var html = await client.GetStringAsync("/", Cancellation);
        Assert.Matches("<script defer src=\"load-failure[.][^\"]*\"></script>\\s*<script type=\"module\" src=\"m/[0-9a-f]{16}/app[.]js\"></script>", html);
        Assert.Matches("<section id=\"load-failed\"[^>]* hidden", html);
    }

    /// <summary>첫 그리기보다 먼저 돌아야 키 화면이 비치지 않는다. defer 나 모듈이면 늦다.</summary>
    [Fact]
    public async Task 키가_있는지는_화면을_그리기_전에_본다()
    {
        var head = Assert.Single(Values(await client.GetStringAsync("/", Cancellation), "<head>((?s:.*?))</head>"));
        var script = Assert.Single(Values(head, "<script src=\"(stored-key[.][^\"]*)\"></script>"));
        // 키를 두는 이름이 두 파일에 있다.
        var name = Assert.Single(Values(await client.GetStringAsync("/nexon.js", Cancellation), "STORED_KEY = (\"[^\"]*\")"));
        Assert.Contains($"getItem({name})", await client.GetStringAsync(script, Cancellation));
    }

    /// <summary>처음부터 쓰는 모듈이 늘면 미리 받을 목록에도 넣는다. 빠지면 앞의 것을 읽은 뒤에야 받는다. 열 때 받는 모듈(import())은 넣지 않는다.</summary>
    [Fact]
    public async Task 처음부터_쓰는_모듈만_미리_받는다()
    {
        var html = await client.GetStringAsync("/", Cancellation);
        var preloaded = Values(html, "rel=\"modulepreload\" href=\"([^\"]*)\"");
        var imported = new HashSet<string>();
        var folder = Values(html, "type=\"module\" src=\"([^\"]*/)app[.]js\"").Single();
        foreach (var module in preloaded.Append($"{folder}app.js"))
        {
            imported.UnionWith(Values(await client.GetStringAsync(module, Cancellation), "from \"[.]/([^\"]*)\""));
        }
        Assert.Equal(imported.Select(module => folder + module).Order(), preloaded.Order());
    }

    /// <summary>캐릭터의 모듈은 character-loader.js 가 이름을 적어 두고 한꺼번에 받는다. 빠지면 앞의 것을 읽은 뒤에야 받고, 처음부터 쓰는 것이나 쓰지 않는 것은 넣지 않는다.</summary>
    [Fact]
    public async Task 캐릭터의_모듈을_빠짐없이_한꺼번에_받는다()
    {
        var loader = await client.GetStringAsync("/character-loader.js", Cancellation);
        var listed = Values(Values(loader, "const MODULES = \\[(.*?)\\]").Single(), "\"([^\"]*)\"");
        var first = Values(await client.GetStringAsync("/", Cancellation), "rel=\"modulepreload\" href=\"[^\"]*/([^\"/]*)[.]js\"");
        var used = new HashSet<string>();
        var left = new Stack<string>(["character", "library", "looks"]);
        while (left.TryPop(out var module))
        {
            if (first.Contains(module) || !used.Add(module)) continue;
            foreach (var name in Values(await client.GetStringAsync($"/{module}.js", Cancellation), "from \"[.]/([^\"]*)[.]js\"")) left.Push(name);
        }
        Assert.Equal(used.Order(StringComparer.Ordinal), listed);
        // 미리 받지 못한 것을 기억해 다시 받지 않는 브라우저가 있다.
        Assert.DoesNotContain("\"modulepreload\"", loader);
    }

    /// <summary>폴더 이름만 떼고 같은 파일을 준다. 오래 두게 하는 것은 게시한 것에서만 하므로 e2e.mjs 가 본다.</summary>
    [Theory]
    [InlineData("/m/0123456789abcdef/app.js", HttpStatusCode.OK), InlineData("/m/0123456789abcdef/none.js", HttpStatusCode.NotFound), InlineData("/m/0123456789abcdef/app.css", HttpStatusCode.NotFound)]
    [InlineData("/m/app.js", HttpStatusCode.NotFound), InlineData("/m/a/b/app.js", HttpStatusCode.NotFound), InlineData("/m//app.js", HttpStatusCode.NotFound)]
    public async Task 모듈의_폴더는_이름만_있다(string address, HttpStatusCode expected)
    {
        var response = await client.GetAsync(address, Cancellation);
        Assert.Equal(expected, response.StatusCode);
        if (expected != HttpStatusCode.OK) return;
        Assert.Equal(await client.GetStringAsync("/app.js", Cancellation), await response.Content.ReadAsStringAsync(Cancellation));
        Assert.True(response.Headers.CacheControl?.NoCache);
    }

    /// <summary>웹의 색은 데스크톱의 테마와 같다. 이름은 테마의 이름을 낱말로 나눈 것이다.</summary>
    [Fact]
    public async Task 색이_데스크톱과_같다()
    {
        var theme = Regex.Matches(Fixture("Theme.axaml"), "<SolidColorBrush x:Key=\"(\\w+)\" Color=\"(#\\w+)\"")
            .Concat(Regex.Matches(Fixture("ThemeBrushes.cs"), "IBrush (\\w+) = new ImmutableSolidColorBrush\\(Color[.]Parse\\(\"(#\\w+)\""))
            .GroupBy(match => match.Groups[1].Value)
            .ToDictionary(group => group.Key, group => group.First().Groups[2].Value.ToLowerInvariant());
        // 고른 줄의 보조 글자는 이름 없이 스타일에 바로 적혀 있다.
        theme["SelectedSecondary"] = Regex.Match(Fixture("Theme.axaml"), "ListBoxItem:selected TextBlock[.]secondary\"><Setter Property=\"Foreground\" Value=\"(#\\w+)\"").Groups[1].Value.ToLowerInvariant();
        var css = await client.GetStringAsync("/app.css", Cancellation);
        var colors = Regex.Matches(css, "--([a-z0-9-]+): (#\\w+);");
        Assert.NotEmpty(colors);
        Assert.All(colors, color =>
        {
            var name = string.Concat(color.Groups[1].Value.Split('-').Select(word => char.ToUpperInvariant(word[0]) + word[1..]));
            Assert.Equal(theme.GetValueOrDefault(name) ?? theme.GetValueOrDefault(name + "Brush"), AlphaFirst(color.Groups[2].Value));
        });
        const string Color = "#[0-9a-fA-F]{3,8}\\b(?=[^{}]*;)";
        Assert.Equal(colors.Count, Regex.Count(css, Color));
        Assert.DoesNotMatch(Color, await client.GetStringAsync("/character.css", Cancellation));

        // CSS 는 투명도를 뒤에, axaml 은 앞에 적는다.
        static string AlphaFirst(string color) => color.Length == 9 ? $"#{color[7..]}{color[1..7]}" : color;
    }

    [Fact]
    public async Task 고지에_웹이_쓰는_것만_있다()
    {
        var html = WebUtility.HtmlDecode(await client.GetStringAsync("/notices", Cancellation));
        Assert.Contains("넥슨과 관련 없는 비공식 서비스입니다.", html);
        Assert.Contains("FONTRIX", html);
        Assert.Contains("ISC License", html);
        Assert.Contains("CC BY-NC-SA 3.0", html);
        Assert.Contains("Tesseract.js 7.0.0", html);
        Assert.Contains("TERMS AND CONDITIONS FOR USE, REPRODUCTION, AND DISTRIBUTION", html);
        Assert.DoesNotContain("Avalonia", html);
    }
}
