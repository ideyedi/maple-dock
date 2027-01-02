using System.Globalization;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using MapleDock.Core.Bosses;
using MapleDock.Core.Models;
using MapleDock.Core.OpenApi;
using MapleDock.Web.Components;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Endpoint = MapleDock.Core.OpenApi.Endpoint;

namespace MapleDock.Web.Tests;

public sealed class SchedulerTests(WebApplicationFactory<Program> factory) : FragmentTests(factory)
{
    private const string FetchedAt = "\"2026-12-24T08:30:00.000Z\"";

    private static string Content(string name, int now, int max, bool isRegistered = true) =>
        $$"""{"content_name":"{{name}}","type":"contents","registration_flag":"{{isRegistered}}","now_count":{{now}},"max_count":{{max}} }""";

    private static string Boss(string name, string difficulty, string cycle, bool isComplete = false, bool isRegistered = true) =>
        $$"""{"content_name":"{{name}}","difficulty":"{{difficulty}}","cycle":"{{cycle}}","registration_flag":"{{isRegistered}}","complete_flag":"{{isComplete}}"}""";

    private static string Schedule(string[] daily, string[] weekly, string[] boss, int? cleared = 1, int? limit = 12) => $$"""
        {"daily_contents":[{{string.Join(',', daily)}}],"weekly_contents":[{{string.Join(',', weekly)}}],"boss_contents":[{{string.Join(',', boss)}}],
         "weekly_boss_clear_count":{{cleared?.ToString() ?? "null"}},"weekly_boss_clear_limit_count":{{limit?.ToString() ?? "null"}} }
        """;

    private static string Bosses(params string[] boss) => Schedule([], [], boss);

    private static string WithStat(string schedule, string? stat = null, string fetchedAt = FetchedAt) =>
        Responses(("scheduler", schedule), ("stat", stat ?? Fixture("stat")), ("stat-fetched-at", fetchedAt));

    private async Task<string> Draw(string json)
    {
        var (response, text) = await Post("scheduler", json);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(["scheduler"], Values(text, "data-page=\"([^\"]*)\""));
        Assert.DoesNotMatch(InlineCode, text);
        return text;
    }

    private static List<string> Names(string text) => Values(text, "class=\"entry-name\"[^>]*>([^<]*)<");

    /// <summary>보스마다 칸에 달린 속성과 내용.</summary>
    private static List<string> Cells(string text) => Values(text, "(<li class=\"boss\"(?s:.*?)</li>)");

    /// <summary>그 속성이 있는 보스의 이름.</summary>
    private static List<string> With(string text, string attribute) => [.. Cells(text).Where(cell => Regex.IsMatch(cell[..cell.IndexOf('>')], $" {attribute}[ =]?")).SelectMany(Names)];

    private static string Words(string html) => Regex.Replace(html, "(<[^>]*>|\\s)+", " ").Trim();

    [Fact]
    public async Task 세_묶음을_차례대로_그린다()
    {
        var text = await Draw(Responses(("scheduler", Schedule(
            [Content("[일일 퀘스트] 가", 2, 7), Content("[일일 퀘스트] 나", 1, 1, isRegistered: false)],
            [Content("[주간] 다", 1, 3)],
            [Boss("라", "hard", "bossWeekly", isComplete: true), Boss("마", "모르는난이도", "모르는주기", isRegistered: false)]))));
        Assert.Equal(["일일 콘텐츠", "주간 콘텐츠", "보스"], Values(text, "<h3[^>]*>([^<]*)<"));
        // 되풀이되는 말머리만 뗀다. 온 이름은 title 에 있다.
        Assert.Equal(["가", "나", "[주간] 다", "라", "마"], Names(text));
        Assert.Equal(["[일일 퀘스트] 가", "[일일 퀘스트] 나", "[주간] 다", "라", "마"], Values(text, "class=\"entry-name\" title=\"([^\"]*)\""));
        Assert.Equal(["라", "마"], Values(text, "data-boss=\"([^\"]*)\""));
        Assert.Equal(["2 / 7", "1 / 1", "1 / 3"], Values(text, "class=\"entry-count number\">([^<]*)<"));
        Assert.Equal([" data-registered", " data-done", " data-registered"], Values(text, "<li class=\"entry\"([^>]*)>"));
        Assert.Contains("주간 보스 결정석 1 / 12", text);
        Assert.Contains("class=\"panel bosses\" data-done=\"1\" data-total=\"12\"", text);
        Assert.Equal(["라"], With(text, "data-done"));
        Assert.Equal(["라"], With(text, "data-registered"));
        Assert.Equal(["라 완료 라 하드 주간", "마 마 모르는난이도 모르는주기"], Cells(text).Select(Words));
        Assert.Contains("class=\"difficulty easy\">모르는난이도<", text);
    }

    /// <summary>표가 아직 새것이라 조각으로는 볼 수 없어, 화면에 오늘을 바꿔 넘긴다.</summary>
    [Theory]
    [InlineData(63, false), InlineData(64, true)]
    public async Task 보스_표가_낡았으면_보스컷에_한_줄로_알린다(int days, bool isOld)
    {
        static T Read<T>(CharacterResource<T> resource, string json) where T : class => Endpoint.Character(resource, "").Decode(Encoding.UTF8.GetBytes(json));
        var (basic, scheduler) = (Read(CharacterResource.Basic, Fixture("basic")), Read(CharacterResource.Scheduler, Bosses(Boss("윌", "hard", "bossWeekly"))));
        var today = GameDate.Parse(BossTable.Current.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture))!.Value.AddDays(days);
        var cut = new BossCutModel(BossTable.Current, CombatState.From(basic, Read(CharacterResource.Stat, Fixture("stat")))!, basic.Job, default, today);
        await using var services = new ServiceCollection().BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, NullLoggerFactory.Instance);
        var html = await renderer.Dispatcher.InvokeAsync(async () => (await renderer.RenderComponentAsync<SchedulerPage>(ParameterView.FromDictionary(new Dictionary<string, object?>
        {
            ["Basic"] = basic, ["Scheduler"] = scheduler, ["Cut"] = cut, ["HuntingText"] = "사냥 세팅",
        }))).ToHtmlString());
        Assert.Equal(isOld ? [cut.OldTableText!, "사냥 세팅"] : ["사냥 세팅"], Values(WebUtility.HtmlDecode(html), "<p class=\"star\">([^<]*)</p>").Where(text => text != cut.Warning));
    }

    [Fact]
    public async Task 묶음이_비었으면_그리지_않는다()
    {
        Assert.Equal(["주간 콘텐츠"], Values(await Draw(Responses(("scheduler", Schedule([], [Content("가", 0, 1)], [])))), "<h3[^>]*>([^<]*)<"));
    }

    /// <summary>끝낸 수에서 빼는 것은 scheduler.js 가 data-unknown 을 보고 한다.</summary>
    [Fact]
    public async Task 완료를_알_수_없는_항목은_표시_없이_점수만_적는다()
    {
        var text = await Draw(Responses(("scheduler", Schedule([], [Content("가", 12500, 0), Content("나", 0, 1), Content("다", 1, 1)], []))));
        Assert.Equal([" data-registered data-unknown", " data-registered", " data-registered data-done"], Values(text, "<li class=\"entry\"([^>]*)>"));
        Assert.Equal(["12,500", "0 / 1", "1 / 1"], Values(text, "class=\"entry-count number\">([^<]*)<"));
        Assert.Single(Values(text, "(class=\"undone\")"));
    }

    [Fact]
    public async Task 한_난이도를_잡은_보스는_남은_보스가_아니다()
    {
        string[] bosses = [Boss("윌", "normal", "bossWeekly", isComplete: true), Boss("윌", "hard", "bossWeekly"), Boss("윌", "easy", "bossDaily"), Boss("스우", "normal", "bossWeekly"), Boss("시즌 보스 가", "normal", "bossWeekly")];
        Assert.Equal(["윌", "스우", "시즌 보스 가"], With(await Draw(Responses(("scheduler", Bosses(bosses)))), "data-remaining"));
        // 열둘을 채우면 주간 보스는 시즌 보스만 남는다.
        Assert.Equal(["윌", "시즌 보스 가"], With(await Draw(Responses(("scheduler", Schedule([], [], bosses, cleared: 12)))), "data-remaining"));
    }

    [Fact]
    public async Task 해볼_만한_것은_남은_보스에서만_고른다()
    {
        var text = await Draw(WithStat(Bosses(Boss("윌", "normal", "bossWeekly"), Boss("진 힐라", "normal", "bossWeekly"))));
        Assert.Equal(["윌"], With(text, "data-worth"));
        Assert.Equal(["전체", "남은 보스", "해볼 만", "완료", "주간", "월간", "일간"], Values(text, "data-filter=\"[^\"]*\">([^<]*)<"));
        text = await Draw(WithStat(Bosses(Boss("윌", "normal", "bossWeekly", isComplete: true))));
        Assert.Empty(With(text, "data-worth"));
    }

    [Fact]
    public async Task 추가한_캐릭터에는_일정_없이_보스_표의_보스컷을_보인다()
    {
        var text = await Draw(Responses(("stat", Fixture("stat")), ("stat-fetched-at", FetchedAt), ("is-added", "true"), ("potions", "[]")));
        Assert.Equal(["보스컷"], Values(text, "<h3[^>]*>([^<]*)<"));
        Assert.Equal(["전체", "해볼 만"], Values(text, "data-filter=\"[^\"]*\">([^<]*)<"));
        Assert.Equal(BossTable.Current.Bosses.Select(boss => boss.Name), Values(text, "data-boss=\"([^\"]*)\""));
        Assert.All(Cells(text), cell => Assert.Contains("class=\"tip\"", cell));
        Assert.NotEmpty(With(text, "data-worth"));
        Assert.Contains("id=\"potion-picker\"", text);
        // 끝낸 수와 일정에만 있는 것은 없다.
        Assert.Contains("data-total=\"0\"", text);
        Assert.Empty(With(text, "data-done"));
        Assert.DoesNotContain("인게임 등록 항목만 보기", text);
        Assert.DoesNotContain("결정석", text);
        Assert.DoesNotContain("data-show", text);
        Assert.Contains("보스컷만 보입니다", text);
        // 일정이 잘못 섞여 와도 보이지 않는다.
        Assert.DoesNotContain("모르는 보스", await Draw(Responses(
            ("scheduler", Bosses(Boss("모르는 보스", "easy", "bossDaily"))), ("stat", Fixture("stat")), ("stat-fetched-at", FetchedAt), ("is-added", "true"))));
    }

    [Theory]
    [InlineData(null), InlineData("{}")]
    public async Task 추가한_캐릭터의_스탯이_없으면_까닭을_적는다(string? stat)
    {
        var text = await Draw(stat is null ? Responses(("is-added", "true")) : Responses(("stat", stat), ("stat-fetched-at", FetchedAt), ("is-added", "true")));
        Assert.Contains("스탯이 없어 보스컷을 계산할 수 없습니다", text);
        Assert.DoesNotContain("class=\"schedule", text);
    }

    [Fact]
    public async Task 보스컷을_칸에_적는다()
    {
        var text = await Draw(WithStat(Bosses(
            Boss("윌", "normal", "bossWeekly"), Boss("스우", "hard", "bossWeekly"), Boss("루시드", "hard", "bossWeekly"), Boss("검은 마법사", "hard", "bossMonthly"), Boss("모르는 보스", "easy", "bossDaily"))));
        var cells = Cells(text);
        Assert.Matches("노도핑 [0-9,]+만~[0-9,]+만 갈림 흙도핑 [0-9,]+만~[0-9,]+만 갈림$", Words(cells[0]));
        Assert.Contains("<strong class=\"star\">갈림<", cells[0]);
        Assert.Contains("<strong class=\"secondary\">부족<", cells[1]);
        Assert.Contains("<strong class=\"warning\">빠듯함<", cells[1]);
        Assert.Equal("루 루시드 하드 주간 결정 5970만 부족 배율 1.26배 레벨 1.2 × 방어율 0.7 × 포스 1.5", Words(cells[2]));
        Assert.Equal("검 검은 마법사 하드 월간 결정 4억 6500만 입장 255", Words(cells[3]));
        // 표에 없는 보스에는 결과도 설명도 없다.
        Assert.Equal("모 모르는 보스 이지 일간", Words(cells[4]));
        Assert.Equal(["윌 노멀 보스컷 자세히", "스우 하드 보스컷 자세히", "루시드 하드 보스컷 자세히", "검은 마법사 하드 보스컷 자세히"], Values(text, "aria-label=\"([^\"]*자세히)\""));
        Assert.Contains("data-show=\"bosses\"", text);
        // 셈의 한계와 출처를 빠뜨리지 않는다.
        Assert.All(
            [
                "내 전투력 1,234만", BossCutText.Explanation, BossCutText.Doping, BossCutText.Rate, BossCutText.Ample, BossCutText.Varies, BossCutText.Tight, BossCutText.Short,
                BossCutText.Unknown, BossCutText.Limit, BossCutText.Source, "이 전투력대에서 혼자 잡은 기록이 적어",
            ],
            expected => Assert.Contains(expected, text));
    }

    private static string WithPotions(string schedule, string potions, string? stat = null) =>
        Responses(("scheduler", schedule), ("stat", stat ?? Fixture("stat")), ("stat-fetched-at", FetchedAt), ("potions", potions));

    private static List<string> Checked(string text) => [.. Values(text, "(<input[^>]*data-potion=[^>]*>)").Where(input => Regex.IsMatch(input, " checked[ >=]")).SelectMany(input => Values(input, "data-potion=\"([^\"]*)\""))];

    [Fact]
    public async Task 켠_물약으로_보스컷을_셈한다()
    {
        var schedule = Bosses(Boss("윌", "normal", "bossWeekly"));
        var cheap = await Draw(WithPotions(schedule, """["seiram","extreme","red-star"]"""));
        Assert.Equal(["seiram", "extreme", "red-star"], Checked(cheap));
        Assert.Equal(Potion.All.Count, Values(cheap, "(data-potion=)").Count);
        Assert.All([BossCutText.PickedDoping, BossCutText.PotionRules, BossCutText.PotionSource, "내 도핑: 데미지 약 +"], expected => Assert.Contains(expected, cheap));
        // 흙도핑 셋만 켜면 고르지 않을 때와 값이 같다.
        var before = Words(Assert.Single(Cells(await Draw(WithStat(schedule)))));
        Assert.Equal(before.Replace("흙도핑", "내 도핑"), Words(Assert.Single(Cells(cheap))));

        var none = await Draw(WithPotions(schedule, "[]"));
        Assert.Empty(Checked(none));
        Assert.Contains("켠 물약이 없어 노도핑만 보입니다", none);
        Assert.DoesNotContain("내 도핑", Words(Assert.Single(Cells(none))));

        // 모르는 이름과 이름이 아닌 것은 버린다.
        Assert.Equal(["honor"], Checked(await Draw(WithPotions(schedule, """["없어진 물약",null,"honor","honor"]"""))));
        // 앞 배포에서는 함께 켤 수 있던 비약은 나중에 켠 것만 남는다.
        Assert.Equal(["great-hero"], Checked(await Draw(WithPotions(schedule, """["guild","boss-killer","penetration","great-hero"]"""))));
        Assert.Equal(HttpStatusCode.BadRequest, (await Post("scheduler", WithPotions(schedule, "[1]"))).Response.StatusCode);
    }

    [Fact]
    public async Task 값을_모르는_보스의_칸은_비우고_혼자_잡은_값이라는_것은_한_번만_적는다()
    {
        var html = await Draw(Responses(("scheduler", Bosses(Boss("스우", "hard", "bossWeekly"), Boss("윌", "easy", "bossWeekly"), Boss("벨로나", "hard", "bossWeekly")))));
        Assert.Equal(["스 스우 하드 주간 결정 4890만", "윌 윌 이지 주간 결정 1610만", "벨 벨로나 하드 주간"], Cells(html).Select(Words));
        Assert.Equal(["결정은 혼자 잡았을 때의 값입니다"], Values(html, "crystal-note secondary\">([^<]*)<"));
        Assert.DoesNotContain("crystal-note", await Draw(Responses(("scheduler", Bosses(Boss("벨로나", "hard", "bossWeekly"))))));
    }

    [Fact]
    public async Task 방무_물약을_켜면_물약_뒤의_배율과_내_도핑만_셈한_까닭을_적는다()
    {
        const string stat = """{"final_stat":[{"stat_name":"전투력","stat_value":"400000000"},{"stat_name":"방어율 무시","stat_value":"75"},{"stat_name":"아케인포스","stat_value":"1320"},{"stat_name":"어센틱포스","stat_value":"230"},{"stat_name":"공격력","stat_value":"8000"},{"stat_name":"마력","stat_value":"1000"},{"stat_name":"데미지","stat_value":"60"},{"stat_name":"보스 몬스터 데미지","stat_value":"380"},{"stat_name":"크리티컬 데미지","stat_value":"100"}]}""";
        var schedule = Bosses(Boss("진 힐라", "normal", "bossWeekly"));
        var drawn = Assert.Single(Cells(await Draw(WithPotions(schedule, """["blue-star","vip"]""", stat))));
        Assert.Contains("노도핑: 방어율 무시 77.8%부터 (지금\u00a075%)", drawn);
        var cell = Words(drawn);
        Assert.Matches("^진 진 힐라 노멀 주간 결정 6760만 노도핑 방무 부족 배율 0.42배 레벨 1.12 × 방어율 0.25 × 포스 1.5 물약 뒤 0.82배 레벨 1.12 × 방어율 0.49 × 포스 1.5 내 도핑 [0-9,.]+만~[0-9,.]+만 넉넉함$", cell);
        Assert.DoesNotContain("물약 뒤", Words(Assert.Single(Cells(await Draw(WithPotions(schedule, """["red-star"]""", stat))))));
    }

    /// <summary>장비는 장비나 만료 탭을 본 뒤에만 온다.</summary>
    [Fact]
    public async Task 물약마다_증가율과_셈에_쓴_공격력_퍼센트를_적는다()
    {
        var schedule = Bosses(Boss("윌", "normal", "bossWeekly"));
        var assumed = await Draw(WithPotions(schedule, "[]"));
        Assert.Contains("공격력% 80%로 가정", assumed);
        Assert.Contains("장비 탭을 열면", assumed);
        // 방무만 올리는 것은 보스마다 달라 숫자가 없다.
        Assert.Equal(Potion.All.Count - 2, Values(assumed, "(<strong class=\"number\">\\+\\d+\\.\\d%</strong>)").Count);
        Assert.Equal(2, Values(assumed, "( · 보스마다 다름)").Count);

        const string gear = """{"item_equipment":[{"item_equipment_slot":"모자","item_name":"가","potential_option_grade":"레어","potential_option_1":"공격력 +10%"}]}""";
        var read = await Draw(Responses(("scheduler", schedule), ("stat", Fixture("stat")), ("stat-fetched-at", FetchedAt), ("potions", "[]"), ("item-equipment", gear)));
        Assert.Contains("장비에서 읽은 공격력% 10%", read);
        Assert.DoesNotContain("장비 탭을 열면", read);
        // 풀리지 않는 장비는 없는 것으로 친다.
        Assert.Contains("공격력% 80%로 가정", await Draw(Responses(("scheduler", schedule), ("stat", Fixture("stat")), ("stat-fetched-at", FetchedAt), ("potions", "[]"), ("item-equipment", "[]"))));
    }

    /// <summary>앞 배포의 화면은 물약을 보내지 않는다. 눌러도 듣지 않는 칸을 보이지 않는다.</summary>
    [Fact]
    public async Task 물약을_고를_수_없으면_흙도핑으로_보인다()
    {
        var schedule = Bosses(Boss("윌", "normal", "bossWeekly"));
        var text = await Draw(WithStat(schedule));
        Assert.Contains(BossCutText.Doping, text);
        Assert.DoesNotContain("data-potion", text);
        // 스탯이 없으면 고른 것이 와도 보스컷이 없다.
        Assert.DoesNotContain("data-potion", await Draw(Responses(("scheduler", schedule), ("potions", "[]"))));
    }

    /// <summary>브라우저가 켜고 끄는 규칙에 쓰는 것이 Core 와 같다.</summary>
    [Fact]
    public async Task 물약의_규칙을_브라우저에_그대로_넘긴다()
    {
        var text = await Draw(WithPotions(Bosses(Boss("윌", "normal", "bossWeekly")), "[]"));
        foreach (var potion in Potion.All)
        {
            var input = Assert.Single(Values(text, $"(<input[^>]*data-potion=\"{potion.Id}\"[^>]*>)"));
            Assert.Equal([string.Join(' ', potion.Kinds)], Values(input, "data-kinds=\"([^\"]*)\""));
            Assert.Equal(potion.TakesSlot, Regex.IsMatch(input, " data-slot[ >=]"));
        }
        var script = await client.GetStringAsync("/scheduler.js", Cancellation);
        Assert.Contains($"const CHEAP = [{string.Join(", ", Potion.Cheap.Select(id => $"\"{id}\""))}];", script);
        Assert.Contains($"const SLOTS = {Potion.Slots};", script);
    }

    [Fact]
    public async Task 넉넉한_결과와_모자란_포스를_적는다()
    {
        var stat = Regex.Replace(Fixture("stat"), "(\"아케인포스\",\"stat_value\":)\"900\"", "$1\"500\"");
        Assert.Contains("주간 · 포스 -", Words(Assert.Single(Cells(await Draw(WithStat(Bosses(Boss("윌", "normal", "bossWeekly")), stat))))));
        stat = Regex.Replace(Fixture("stat"), "(\"전투력\",\"stat_value\":)\"[0-9]+\"", "$1\"300000000\"");
        Assert.Contains("<strong class=\"ok\">넉넉함<", await Draw(WithStat(Bosses(Boss("윌", "normal", "bossWeekly")), stat)));
    }

    [Theory]
    [InlineData("\"2026-12-24T15:30:00Z\"", "스탯 12월 25일 00:30 조회"), InlineData("\"2026-12-24T14:59:00.000Z\"", "스탯 12월 24일 23:59 조회")]
    public async Task 스탯의_조회_시각은_한국_시각이다(string fetchedAt, string expected) =>
        Assert.Contains(expected, await Draw(WithStat(Bosses(Boss("윌", "normal", "bossWeekly")), fetchedAt: fetchedAt)));

    [Theory]
    [InlineData("null"), InlineData("\"어제\""), InlineData("1"), InlineData("\"9999-12-31T23:59:59Z\"")]
    public async Task 스탯의_시각이_없거나_읽을_수_없으면_400_이다(string fetchedAt) =>
        Assert.Equal(HttpStatusCode.BadRequest, (await Post("scheduler", WithStat(Bosses(Boss("윌", "normal", "bossWeekly")), fetchedAt: fetchedAt))).Response.StatusCode);

    /// <summary>접속하지 않은 캐릭터는 스탯이 비어 온다. 그 때문에 일정까지 잃지 않는다.</summary>
    [Theory]
    [InlineData(null, null), InlineData("{}", "stat"), InlineData("""{"final_stat":[{"stat_name":"전투력","stat_value":"100000000"}]}""", null)]
    public async Task 스탯이_모자라면_보스컷만_뺀다(string? stat, string? unreadable)
    {
        var schedule = Bosses(Boss("윌", "normal", "bossWeekly"));
        var text = await Draw(stat is null ? Responses(("scheduler", schedule)) : WithStat(schedule, stat));
        Assert.Equal("윌 윌 노멀 주간 결정 2050만", Words(Assert.Single(Cells(text))));
        Assert.All(["해볼 만", "보스컷", "내 전투력", "scheduler-tip\" title"], unexpected => Assert.DoesNotContain(unexpected, text));
        Assert.Equal(unreadable is null ? [] : [unreadable], Values(text, "data-unreadable=\"([^\"]*)\""));
    }

    [Theory]
    [InlineData("{}", "등록된 스케줄러 항목이 없습니다", false)]
    [InlineData("null", "아직 불러온 스케줄러 정보가 없습니다", false)]
    [InlineData("[]", "아직 불러온 스케줄러 정보가 없습니다", true)]
    public async Task 일정이_없으면_까닭을_적는다(string schedule, string expected, bool isUnreadable)
    {
        var text = await Draw(Responses(("scheduler", schedule)));
        Assert.Contains(expected, text);
        Assert.DoesNotContain("class=\"schedule", text);
        Assert.Equal(isUnreadable ? ["scheduler"] : [], Values(text, "data-unreadable=\"([^\"]*)\""));
        // 이름과 경험치는 그대로 보인다.
        Assert.Contains("Lv. 251", text);
    }

    /// <summary>오래 접속하지 않으면 일정이 비거나 보스만 빠져 온다.</summary>
    [Fact]
    public async Task 일정에_보스가_없어도_보스컷은_보인다()
    {
        // 개요의 다음 목표 보스는 이름과 난이도로 칸을 찾는다.
        Assert.Contains("data-title=\"선택받은 세렌 하드\"", await Draw(WithStat("{}")));
        const string reason = "이번 주 보스를 알 수 없어 보스컷만 보입니다";
        var text = await Draw(WithStat("{}"));
        Assert.Equal(BossTable.Current.Bosses.Count, Cells(text).Count);
        Assert.Contains(reason, text);
        Assert.Contains("<h3 tabindex=\"-1\">보스컷</h3>", text);
        Assert.Equal(["all", "worth"], Values(text, "data-filter=\"([^\"]*)\""));
        // 끝냈는지도 주간인지도 모른다. 등록한 것만 보는 칸과 내려가는 버튼은 걸릴 것이 없어 두지 않는다.
        Assert.Equal(BossTable.Current.Bosses.Count, With(text, "data-unknown").Count);
        Assert.Empty(With(text, "data-cycle"));
        Assert.Matches("<section class=\"panel bosses\" data-total=\"0\">", text);
        Assert.DoesNotContain("인게임 등록 항목만 보기", text);
        Assert.DoesNotContain("data-show", text);
        Assert.Contains("data-page=\"scheduler\" data-empty", text);

        // 콘텐츠는 왔고 보스는 등록하지 않은 월간만 왔다.
        string[] weekly = [Content("시험 주간", 0, 3)], monthly = [Boss("검은 마법사", "hard", "bossMonthly", isRegistered: false)];
        text = await Draw(WithStat(Schedule([], weekly, monthly, 0, 0)));
        Assert.Equal("시험 주간", Names(text)[0]);
        Assert.Equal(BossTable.Current.Bosses.Count, Cells(text).Count);
        Assert.Contains(reason, text);
        Assert.Contains("인게임 등록 항목만 보기", text);
        Assert.Contains("data-show", text);
        Assert.DoesNotContain("data-empty", text);

        // 셈하지 못하거나 등록한 보스가 왔거나, 레벨이 낮아 상한만 0 이면 온 그대로다.
        Assert.Equal(["검은 마법사"], Cells(await Draw(Responses(("scheduler", Schedule([], weekly, monthly, 0, 0))))).SelectMany(Names));
        Assert.Single(Cells(await Draw(WithStat(Schedule([], weekly, [Boss("검은 마법사", "hard", "bossMonthly")], 0, 0)))));
        Assert.Single(Cells(await Draw(WithStat(Bosses(Boss("자쿰", "easy", "bossDaily", isRegistered: false))))));
    }

    [Fact]
    public async Task 기본_정보가_없으면_400_이다()
    {
        Assert.Equal(HttpStatusCode.BadRequest, (await Post("scheduler", "{}")).Response.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Post("scheduler", Responses(("basic", "{}"), ("scheduler", "{}")))).Response.StatusCode);
    }

    /// <summary>레벨이 낮은 캐릭터는 보스가 있어도 전체가 0 으로 온다. 수가 오지 않으면 브라우저가 센다.</summary>
    [Fact]
    public async Task 보스의_전체가_없으면_결정석을_적지_않는다()
    {
        string[] bosses = [Boss("가", "easy", "bossDaily")];
        var text = await Draw(Responses(("scheduler", Schedule([], [], bosses, 0, 0))));
        Assert.DoesNotContain("결정석", text);
        Assert.Contains("data-done=\"0\" data-total=\"0\"", text);
        Assert.Contains("class=\"panel bosses\">", await Draw(Responses(("scheduler", Schedule([], [], bosses, null, null)))));
    }

    [Fact]
    public async Task 온_글자는_글자로_보인다()
    {
        const string attack = "<img src=x onerror=alert(1)>' x=";
        var response = await client.PostAsync("/fragments/scheduler", new StringContent(WithStat(Schedule([Content(attack, 0, 1)], [], [Boss(attack, attack, attack)])), new System.Net.Http.Headers.MediaTypeHeaderValue("application/json")), Cancellation);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync(Cancellation);
        Assert.Contains("&lt;img src=x onerror=alert(1)&gt;", html);
        Assert.DoesNotContain("<img src=x", html);
        Assert.Contains("data-cycle=\"&lt;img", html);
    }

    [Theory]
    [InlineData(Fragments.MaxRows, HttpStatusCode.OK), InlineData(Fragments.MaxRows + 1, HttpStatusCode.RequestEntityTooLarge)]
    public async Task 항목_수를_제한한다(int count, HttpStatusCode expected)
    {
        var schedule = Schedule(
            [.. Enumerable.Repeat(Content("가", 0, 1), 100)], [.. Enumerable.Repeat(Content("나", 0, 1), 100)], [.. Enumerable.Repeat(Boss("윌", "normal", "bossWeekly"), count - 200)]);
        Assert.Equal(expected, (await Post("scheduler", WithStat(schedule))).Response.StatusCode);
    }

    [Fact]
    public async Task 일정을_받았으면_개요의_점검과_요약에도_적는다()
    {
        var (_, text) = await Post("overview", Responses(("stat", Fixture("stat")), ("scheduler", Bosses(Boss("윌", "normal", "bossWeekly")))));
        Assert.Matches("남은 주간 보스 1마리\\s*</h4>\\s*<p class=\"secondary\">윌 · 1 / 12 처치<", text);
        Assert.Contains("주간 보스 결정석: 1 / 12", Assert.Single(Values(text, "data-summary=\"([^\"]*)\"")));
        var (response, broken) = await Post("overview", Responses(("stat", Fixture("stat")), ("scheduler", "[]")));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.DoesNotContain("결정석", broken);
    }
}
