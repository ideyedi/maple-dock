using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc.Testing;

namespace MapleDock.Web.Tests;

public sealed class ExpirationTests(WebApplicationFactory<Program> factory) : FragmentTests(factory)
{
    /// <summary>지금의 한국 날짜에서 센 날. 시험을 돌리는 기기의 시간대와 관계없다.</summary>
    private static string Day(int days) => DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(9)).AddDays(days).ToString("yyyy-MM-ddT23:59+09:00");

    private static string Gear(params (string Slot, string Name, string Expiry)[] items) =>
        $$"""{"item_equipment":[{{string.Join(',', items.Select(item => $$"""{"item_equipment_slot":"{{item.Slot}}","item_equipment_part":"부위","item_name":"{{item.Name}}","date_expire":"{{item.Expiry}}"}"""))}}]}""";

    private static string CashItems(IEnumerable<(string Slot, string Name, string Expiry, string OptionExpiry)> items) =>
        string.Join(',', items.Select(item => $$"""{"cash_item_equipment_slot":"{{item.Slot}}","cash_item_name":"{{item.Name}}","date_expire":"{{item.Expiry}}","date_option_expire":"{{item.OptionExpiry}}"}"""));

    private static string Cash(params (string Slot, string Name, string Expiry, string OptionExpiry)[] items) => $$"""{"cash_item_equipment_base":[{{CashItems(items)}}]}""";

    private async Task<string> Expiration(params (string Name, string Response)[] received)
    {
        var (response, text) = await Post("expiration", Responses(received));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return text;
    }

    private static List<string> Names(string text) => Values(text, "class=\"expiration-name\" title=\"[^\"]*\">([^<]*)<");
    private static List<string> Kinds(string text) => Values(text, "class=\"choice\"[^>]*>([^<]*)<");
    private static string? Urgent(string text) => Values(text, "data-urgent=\"([^\"]*)\"").SingleOrDefault();

    [Fact]
    public async Task 만료된_것부터_남은_기간_순으로_그린다()
    {
        var text = await Expiration(
            ("item-equipment", Gear(("모자", "가", Day(40)), ("신발", "기한 없음", ""))),
            ("pet-equipment", $$"""
                {"pet_1_name":"나","pet_1_nickname":"별명","pet_1_date_expire":"{{Day(5)}}","pet_1_equipment":{"item_name":"다","item_date_expire":"{{Day(20)}}"},
                 "pet_2_name":"라","pet_2_date_expire":"{{Day(-3)}}"}
                """),
            ("cashitem-equipment", Cash(("모자", "마", "expired", ""), ("망토", "바", Day(50), Day(2)))));
        Assert.Equal(["마", "라", "바", "별명 (나)", "다", "가", "바"], Names(text));
        Assert.Equal(["캐시 · 모자", "펫 · 펫 2", "캐시 · 망토 옵션", "펫 · 펫 1", "펫 · 펫 1 장비", "장비 · 모자", "캐시 · 망토"], Values(text, "class=\"secondary\">([^<]* · [^<]*)<"));
        Assert.Equal(["전체 (7)", "장비 (1)", "펫 (3)", "캐시 (3)"], Kinds(text));
        Assert.Equal(["Cash", "Pet", "Cash", "Pet", "Pet", "Equipment", "Cash"], Values(text, "data-category=\"([^\"]*)\""));
        Assert.DoesNotContain("data-unreadable", text);
    }

    [Fact]
    public async Task 급한_것을_글자와_색으로_알린다()
    {
        int[] days = [-1, 0, 1, 7, 8, 30, 31];
        var text = await Expiration(("item-equipment", Gear([.. days.Select(day => ($"자리{day}", "가", Day(day))), ("반지", "가", "expired")])));
        Assert.Equal(
            ["error 만료됨", "error 만료됨", "warning 오늘 만료", "warning D-1", "warning D-7", " D-8", " D-30", " D-31"],
            Regex.Matches(text, "expiration-date number\">\\s*<strong(?: class=\"([^\"]*)\")?>([^<]*)<").Select(match => $"{match.Groups[1].Value} {match.Groups[2].Value}"));
        Assert.Equal(["만료 2", "7일 내 3", "30일 내 2"], Values(text, "<span class=\"(?:error|warning|secondary)\">([^<]* \\d+)<"));
        Assert.Equal("5", Urgent(text));
        Assert.Contains("기간 만료", text);

        text = await Expiration(("item-equipment", Gear(("모자", "가", Day(31)))));
        Assert.DoesNotMatch("만료 \\d|일 내", text);
        Assert.Equal("0", Urgent(text));
    }

    /// <summary>장비, 펫, 캐시, 점검, 배지가 같은 규칙으로 센다. 다음에 끝나는 때는 창으로 돌아올 때 다시 그릴지 보는 데 쓴다.</summary>
    [Fact]
    public async Task 시각이_지났으면_오늘이라도_만료로_센다()
    {
        var now = DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(9));
        var (ended, next) = (now.AddMinutes(-3).ToString("yyyy-MM-ddTHH:mmzzz"), DateTimeOffset.FromUnixTimeSeconds(now.AddMinutes(5).ToUnixTimeSeconds()));
        (string, string)[] received =
        [
            ("item-equipment", Gear(("모자", "가", ended))),
            ("pet-equipment", $$"""{"pet_1_name":"나","pet_1_date_expire":"{{ended}}","pet_2_name":"다","pet_2_date_expire":"{{next.ToOffset(now.Offset):yyyy-MM-ddTHH:mm:sszzz}}"}"""),
            ("cashitem-equipment", Cash(("모자", "라", ended, Day(3)))),
        ];
        var text = await Expiration(received);
        Assert.Equal(["만료 3", "7일 내 2"], Values(text, "<span class=\"(?:error|warning)\">([^<]* \\d+)<"));
        Assert.Equal(3, Values(text, "<strong class=\"error\">(만료됨)<").Count());
        var overview = (await Post("overview", Responses([("stat", Fixture("stat")), .. received]))).Text;
        Assert.Contains("만료된 아이템 3개", overview);
        Assert.Contains("7일 이내 만료 예정 2개", overview);
        foreach (var page in new[] { text, overview })
        {
            Assert.Equal("5", Urgent(page));
            Assert.InRange(long.Parse(Assert.Single(Values(page, "data-ends-in=\"([^\"]*)\""))), 1, (next - now).TotalMilliseconds);
        }
    }

    /// <summary>배포한 서버와 CI 는 UTC 다. 서버의 시간대로 적으면 전날이 나온다.</summary>
    [Fact]
    public async Task 끝나는_때를_한국_시각으로_적는다() =>
        Assert.Contains("2030년 1월 2일 00:30", await Expiration(("item-equipment", Gear(("모자", "가", "2030-01-02T00:30+09:00")))));

    [Fact]
    public async Task 프리셋에_겹친_캐시는_한_번만_센다()
    {
        (string, string, string, string) hat = ("모자", "가", Day(3), "");
        var text = await Expiration(("cashitem-equipment",
            $$"""{"cash_item_equipment_base":[{{CashItems([hat])}}],"cash_item_equipment_preset_1":[{{CashItems([hat, ("신발", "나", Day(4), "")])}}]}"""));
        Assert.Equal(["가", "나"], Names(text));
        Assert.Equal(["전체 (2)", "장비 (0)", "펫 (0)", "캐시 (2)"], Kinds(text));
    }

    [Fact]
    public async Task 적용_중이_아닌_프리셋에만_있는_장비도_그리고_배지에_센다()
    {
        var pendant = $$"""{"item_equipment_slot":"펜던트","item_name":"가","date_expire":"{{Day(2)}}"}""";
        var text = await Expiration(("item-equipment", $$"""{"preset_no":1,"item_equipment":[],"item_equipment_preset_2":[{{pendant}}],"item_equipment_preset_3":[{{pendant}}]}"""));
        Assert.Equal(["장비 · 프리셋 2 펜던트"], Values(text, "class=\"secondary\">([^<]* · [^<]*)<"));
        Assert.Equal("1", Urgent(text));
    }

    [Fact]
    public async Task 켜_둔_월드_공유_펫과_다른_모습의_캐시도_그린다()
    {
        var text = await Expiration(
            ("pet-equipment", $$"""{"pet_activate_flag":"1","world_share_pet_1_name":"가","world_share_pet_1_date_expire":"{{Day(5)}}"}"""),
            ("cashitem-equipment", $$"""{"character_class":"제로","additional_cash_item_equipment_base":[{{CashItems([("모자", "나", "", Day(3))])}}]}"""));
        Assert.Equal(["캐시 · 베타 모자 옵션", "펫 · 월드 공유 펫 1"], Values(text, "class=\"secondary\">([^<]* · [^<]*)<"));
        Assert.Equal("2", Urgent(text));
    }

    [Fact]
    public async Task 칭호는_장비에_넣고_배지와_점검에도_센다()
    {
        var gear = ("item-equipment", $$"""{"item_equipment":[],"title":{"title_name":"가","date_expire":"{{Day(5)}}","date_option_expire":"expired"} }""");
        var text = await Expiration(gear);
        Assert.Equal(["장비 · 칭호 옵션", "장비 · 칭호"], Values(text, "class=\"secondary\">([^<]* · [^<]*)<"));
        Assert.Equal(["전체 (2)", "장비 (2)", "펫 (0)", "캐시 (0)"], Kinds(text));
        Assert.Equal("2", Urgent(text));
        text = (await Post("overview", Responses(("stat", Fixture("stat")), gear))).Text;
        Assert.Contains("만료된 아이템 1개", text);
        Assert.Contains("7일 이내 만료 예정 1개", text);
        Assert.Equal("2", Urgent(text));
    }

    /// <summary>받지 못한 채로 없다고 적지 않는다. 장비를 못 받은 것은 알림 띠가 말한다.</summary>
    [Fact]
    public async Task 항목이_없으면_받았는지에_따라_안내가_다르다()
    {
        const string none = "기간제 항목이 없습니다", missing = "아직 불러온 만료일 정보가 없습니다";
        foreach (var (guide, received) in new (string, (string, string)[])[]
                 {
                     (none, [("pet-equipment", "{}"), ("cashitem-equipment", "{}")]),
                     (missing, [("item-equipment", Gear(("모자", "가", ""))), ("pet-equipment", "{}")]),
                     (missing, [("cashitem-equipment", "{}")]),
                 })
        {
            var text = await Expiration(received);
            Assert.Equal([guide], Values(text, "role=\"status\">([^<]*)<"));
            Assert.Empty(Kinds(text));
        }
    }

    [Fact]
    public async Task 풀리지_않은_것만_빼고_이름을_돌려준다()
    {
        var text = await Expiration(("item-equipment", "{}"), ("pet-equipment", "{}"), ("cashitem-equipment", "{}"));
        Assert.Equal(["item-equipment"], Values(text, "data-unreadable=\"([^\"]*)\""));
        Assert.Contains("기간제 항목이 없습니다", text);

        text = await Expiration(("item-equipment", Gear(("모자", "가", Day(3)))), ("pet-equipment", "1"), ("cashitem-equipment", "[]"));
        Assert.Equal(["pet-equipment cashitem-equipment"], Values(text, "data-unreadable=\"([^\"]*)\""));
        Assert.Equal(["가"], Names(text));
    }

    [Theory]
    [InlineData("""{"pet-equipment":{}}"""), InlineData("""{"basic":{},"pet-equipment":{}}""")]
    public async Task 기본_정보가_없으면_400_이다(string body) =>
        Assert.Equal(HttpStatusCode.BadRequest, (await Post("expiration", body)).Response.StatusCode);

    [Theory]
    [InlineData(Fragments.MaxRows, HttpStatusCode.OK), InlineData(Fragments.MaxRows + 1, HttpStatusCode.RequestEntityTooLarge)]
    public async Task 줄_수를_제한한다(int count, HttpStatusCode expected)
    {
        var cash = Cash([.. Enumerable.Range(0, count).Select(index => ($"자리{index}", "가", "expired", ""))]);
        Assert.Equal(expected, (await Post("expiration", Responses(("cashitem-equipment", cash)))).Response.StatusCode);
    }

    [Fact]
    public async Task 개요의_점검과_배지도_펫과_캐시까지_센다()
    {
        async Task<string> Overview(params (string, string)[] received) => (await Post("overview", Responses([("stat", Fixture("stat")), .. received]))).Text;
        var text = await Overview(("pet-equipment", """{"pet_1_name":"가","pet_1_date_expire":"expired"}"""), ("cashitem-equipment", Cash(("모자", "나", Day(3), ""))));
        Assert.Contains("만료된 아이템 1개", text);
        Assert.Contains("7일 이내 만료 예정 1개", text);
        Assert.Contains("<p class=\"secondary\">장비, 심볼, HEXA, 오늘 일정</p>", text);
        Assert.Equal("2", Urgent(text));
        // 아무것도 받지 않았으면 배지를 바꾸지 않는다.
        Assert.Null(Urgent(await Overview()));
    }

    [Fact]
    public async Task 이름은_글자로_적고_넥슨_그림만_그린다()
    {
        const string nexon = "https://open.api.nexon.com/static/maplestory/item/icon/A";
        static string Pet(string icon) => $$"""{"pet_1_name":"<b>가","pet_1_date_expire":"expired","pet_1_icon":"{{icon}}"}""";
        var response = await client.PostAsync("/fragments/expiration", new StringContent(Responses(("pet-equipment", Pet(nexon))), null, "application/json"), Cancellation);
        var html = await response.Content.ReadAsStringAsync(Cancellation);
        Assert.Contains("&lt;b&gt;", html);
        Assert.DoesNotContain("<b>", html);
        Assert.Contains($"src=\"{nexon}\"", html);
        Assert.DoesNotContain("example.com", await Expiration(("pet-equipment", Pet("https://example.com/icon"))));
    }
}
