using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using MapleDock.App.Shared;
using MapleDock.Core.Models;
using MapleDock.Core.Storage;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace MapleDock.Web.Tests;

public sealed class HistoryTests(WebApplicationFactory<Program> factory) : FragmentTests(factory)
{
    private static GameDate Latest => GameDate.LatestRecorded(DateTimeOffset.UtcNow);

    /// <summary>브라우저에 저장된 하루. daysAgo 는 마지막 날에서 며칠 앞인지다. 장비는 부위와 별이고 프리셋 1 에 낀다.</summary>
    private static JsonObject Day(int daysAgo, int? level = 270, long? power = 1000, int? preset = 1, int star = 17, int hunt = 5, int? symbol = null) => new()
    {
        ["date"] = Latest.AddDays(-daysAgo).ToString(),
        ["character_level"] = level,
        ["character_exp_rate"] = "12.500",
        ["final_stat"] = new JsonArray(new JsonObject { ["stat_name"] = "전투력", ["stat_value"] = power?.ToString() }),
        ["preset_no"] = preset,
        ["item_equipment_preset_1"] = new JsonArray(Weapon("시험 지팡이", star)),
        ["item_equipment_preset_2"] = new JsonArray(Weapon("사냥 지팡이", hunt)),
        ["item_equipment_preset_3"] = null,
        ["symbol"] = symbol is null ? null : new JsonArray(new JsonObject { ["symbol_name"] = "아케인심볼 : 시험 지역", ["symbol_level"] = symbol }),
        ["character_hexa_core_equipment"] = null,
        ["character_hexa_stat_core"] = null,
    };

    private static JsonObject Weapon(string name, int star) => new() { ["item_equipment_slot"] = "무기", ["item_name"] = name, ["starforce"] = $"{star}" };

    private static JsonArray Stats(params (string Name, string Value)[] stats) =>
        new([.. stats.Select(stat => new JsonObject { ["stat_name"] = stat.Name, ["stat_value"] = stat.Value })]);

    private static JsonObject Without(JsonObject day, params string[] names)
    {
        foreach (var name in names) day.Remove(name);
        return day;
    }

    /// <summary>심볼·HEXA 를 받지 않은 날.</summary>
    private static JsonObject Partly(JsonObject day) => Without(day, "symbol", "character_hexa_core_equipment", "character_hexa_stat_core");

    /// <summary>records.js 의 pack 처럼 묶는다. 브라우저의 것은 records.test.mjs 가 본다.</summary>
    private static string Pack(IEnumerable<JsonObject> days, bool isCut = false)
    {
        List<string> items = [];
        var rows = new JsonArray([.. days.Select(day => new JsonObject(day.Select(field => KeyValuePair.Create(field.Key, field.Value is JsonArray list
            ? new JsonArray([.. list.Select(item =>
            {
                var text = item!.ToJsonString();
                if (!items.Contains(text)) items.Add(text);
                return (JsonNode)items.IndexOf(text);
            })])
            : field.Value?.DeepClone()))))]);
        return $$"""{"isCut":{{(isCut ? "true" : "false")}},"items":[{{string.Join(',', items)}}],"days":{{rows.ToJsonString()}}}""";
    }

    private static HistoryModel? Read(string records) => HistoryModel.Read(Encoding.UTF8.GetBytes($$"""{"records":{{records}}}"""), Latest);

    private Task<(HttpResponseMessage Response, string Text)> PostDays(params JsonObject[] days) => Post("history", Responses(("records", Pack(days))));

    /// <summary>묶은 줄에서 만든 기록이 응답을 그대로 읽은 것과 같다. 그것이 저장소를 거친 것과 같은지는 windows 의 DayLogTests 가 본다.</summary>
    [Fact]
    public void 묶어_보내도_응답에서_바로_만든_기록과_같다()
    {
        JsonObject saved = JsonNode.Parse(Fixture("day"))!["row"]!.AsObject();
        JsonObject Saved(int daysAgo, Action<JsonObject> change)
        {
            var day = saved.DeepClone().AsObject();
            day["date"] = Latest.AddDays(-daysAgo).ToString();
            change(day);
            return day;
        }
        JsonObject[] days =
        [
            Saved(0, day => day["character_hexa_stat_core_4"]![0]!["main_stat_level"] = 9),
            Saved(1, day => { day["final_stat"]![0]!["stat_value"] = "125000000"; day["symbol"]![0]!["symbol_level"] = 19; day["stats"]![2]!["stat_value"] = "45000"; }),
            Saved(2, day => { day["item_equipment_preset_2"]![0]!["additional_potential_option_3"] = "공격력 +99"; day["item_equipment_preset_1"]![0]!["item_add_option"]!["str"] = "45"; }),
            // 풀리지 않는 장비, 비어 온 날, 받지 않은 심볼·HEXA.
            Saved(4, day => day["item_equipment_preset_1"] = new JsonArray(new JsonObject { ["item_name"] = "자리가 없는 장비" })),
            new JsonObject { ["date"] = Latest.AddDays(-5).ToString(), ["character_level"] = null, ["final_stat"] = null, ["preset_no"] = null, ["item_equipment_preset_1"] = null },
            Partly(Saved(6, _ => { })),
            Saved(8, _ => { }),
        ];
        var received = new HashSet<(string, GameDate)>();
        var states = days.Reverse().Select(day =>
        {
            var date = GameDate.Parse(day["date"]!.GetValue<string>())!.Value;
            foreach (var (name, field) in new[] { ("symbol-equipment", "symbol"), ("hexamatrix", "character_hexa_core_equipment"), ("hexamatrix-stat", "character_hexa_stat_core") })
            {
                if (day.ContainsKey(field)) received.Add((name, date));
            }
            T? Value<T>(Func<JsonElement, T> read) => JsonReading.ParseOrDefault(Encoding.UTF8.GetBytes(day.ToJsonString()), read);
            var (level, rate) = Value(DaySummary.Level);
            var (preset, gear) = Value(DaySummary.Gear);
            return new DayState(new DailyRecord(date, level, rate, Value(DaySummary.CombatPower), preset), gear, Value(LevelText.Symbols), Value(LevelText.Cores), Value(LevelText.Stats), Value(json => StatText.Read(json, "stats")));
        }).ToList();

        var logs = Read(Pack(days))!.Logs;
        Assert.Equal(JsonSerializer.Serialize(DayLog.From(states, received)), JsonSerializer.Serialize(logs));
        Assert.Equal([1, 1, 0, 0, 0, 0, 0], logs.Select(log => log.Symbols.Count));
        Assert.Contains(logs, log => log.Gear.Count > 0);
        Assert.Contains(logs, log => log.Hexa.Count > 0);
        Assert.Contains(logs, log => log.Gain?.Stats is [{ Name: "INT", Before: 45360, After: 45000 }]);
        Assert.Contains(logs, log => log.Gear.Any(change => change is { Before.Additional: "STR +45, 올스탯 +3%", After.Additional: "STR +30, 올스탯 +3%" }));
        // 차례는 상관없다.
        Assert.Equal(JsonSerializer.Serialize(logs), JsonSerializer.Serialize(Read(Pack(days.Reverse()))!.Logs));
    }

    /// <summary>windows 의 HistoryModelTests 와 같은 자료다.</summary>
    [Fact]
    public async Task 요약과_줄이_데스크톱과_같다()
    {
        (int Preset, int Power)[] days = [(1, 1000), (1, 1100), (1, 1150), (2, 5000), (2, 5200), (1, 1300)];
        var (response, text) = await PostDays([.. days.Index().Reverse().Select(day => Partly(Day(5 - day.Index, 260, day.Item.Power, day.Item.Preset, hunt: day.Index < 2 ? 5 : 6)))]);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.DoesNotMatch(InlineCode, text);
        Assert.Equal(["전체", "프리셋 1", "프리셋 2"], Values(text, "data-preset[^>]*>([^<]*)<"));
        Assert.Equal(["기록 6일 중 달라진 날 5일", "기록 4일 중 달라진 날 3일", "기록 3일 중 달라진 날 3일"], Values(text, "<p[^>]* data-view=\"\\d?\"[^>]*>([^<]*)<"));

        var summary = Shown(text, "section", null);
        Assert.Contains("프리셋 1 합계 +300 그 밖 3일 +300 프리셋 2 합계 +200 그 밖 1일 +200", summary);
        Assert.Contains("+200 (+4.0%) 프리셋 2 · 그 밖의 변화", summary);
        Assert.Contains("바로 앞이 아닌 기록과 견준 1일은 심볼·HEXA 기록을 받지 않아", summary);
        Assert.Contains(" 5일은 심볼·HEXA 기록을 받지 않아", summary);
        Assert.Contains(" 2일은 심볼·HEXA 기록을 받지 않아", Shown(text, "section", 2));

        var rows = Shown(text, "ol", null);
        Assert.Contains($"Lv. 260 12.5% 1300 +150 (+13.0%) 그 밖의 변화 전투력은 {Latest.AddDays(-3).ShortText()} 기록과 비교 적용 프리셋 2 → 1", rows);
        Assert.Contains("5000 프리셋 2의 첫 기록 적용 프리셋 1 → 2", rows);
        // 적용하지 않은 날은 그 프리셋의 장비가 바뀐 것만 보이고 전투력은 비운다.
        Assert.EndsWith("- 프리셋 1 적용 중 무기 사냥 지팡이 ★5 → ★6 스타포스 5 → 6 프리셋 2", Shown(text, "ol", 2));
    }

    /// <summary>windows 의 HistoryModelTests 와 같은 자료다.</summary>
    /// <summary>기간의 첫날도 기간 앞의 기록과 견준 그대로 센다. 줄은 기간마다 다시 그리지 않는다.</summary>
    [Fact]
    public async Task 기간마다_요약과_날수만_따로_그린다()
    {
        // 30일의 첫날은 29일 전이다.
        var (_, text) = await PostDays(Day(0, power: 1700), Day(5, power: 1700), Day(29, power: 1600), Day(30, power: 1100), Day(100), Day(400, power: 900, preset: 2));
        Assert.Equal(["30일", "90일", "1년", "전체"], Values(text, "data-range=\"\\d+\"[^>]*>([^<]*)<"));
        Assert.Equal(6 * 2, Values(text, "(<li data-changed|<li>\\s*<div class=\"day-top\")").Count);

        (string Title, string Period, string Total) Of(string preset, int within)
        {
            var section = Assert.Single(Values(text, $"(?s)<section[^>]* data-view-of=\"{preset}\" data-within=\"{within}\" hidden>(.*?)</section>"));
            var count = Assert.Single(Values(text, $"<p[^>]* data-view-of=\"{preset}\" data-within=\"{within}\" data-rows=\"\\d+\" hidden>([^<]*)<"));
            return (count, Values(section, "<span class=\"muted number\">([^<]*)<").Single(), Values(section, "total-value number [a-z]+\">([^<]*)<").Single());
        }
        Assert.Equal(("기록 3일 중 달라진 날 2일", $"{Latest.AddDays(-29).ShortText()} ~ {Latest.ShortText()}", "+600"), Of("", 30));
        Assert.Equal(("기록 4일 중 달라진 날 3일", $"{Latest.AddDays(-30).ShortText()} ~ {Latest.ShortText()}", "+700"), Of("", 90));
        Assert.Equal("+700", Of("", 365).Total);
        // 프리셋을 둘 쓰는 캐릭터면, 기간에 하나만 들어도 어느 것의 합계인지 적는다.
        Assert.Contains(">프리셋 1 합계<", text[text.IndexOf("data-within=\"30\"", StringComparison.Ordinal)..]);
        // 1년 안이 프리셋 1 의 모든 날이라 따로 그리지 않는다.
        Assert.DoesNotContain("data-view-of=\"1\" data-within=\"365\"", text);
        // 프리셋 2 는 그 전에만 썼다.
        Assert.Contains("data-view-of=\"2\" data-within=\"365\" data-rows=\"0\" hidden>기록 0일 중 달라진 날 0일<", text);
        Assert.Contains("<p class=\"no-days secondary\" hidden>이 기간에는 기록이 없습니다.</p>", text);
        Assert.DoesNotContain("이 기간에는 같은 프리셋에서", text);
    }

    [Fact]
    public async Task 기간에_기록은_있는데_견준_변화가_없으면_알린다()
    {
        var (_, text) = await PostDays(Day(0, power: 1100), Day(10, power: 1100), Day(50, power: 1100), Day(60));
        Assert.Contains("data-view-of=\"\" data-within=\"30\" hidden>이 기간에는 같은 프리셋에서 달라진 전투력이 없습니다.<", text);
        Assert.Single(Values(text, "(<section)"));
    }

    [Fact]
    public async Task 달라진_스탯과_추가옵션을_데스크톱과_같게_적는다()
    {
        static JsonObject Saved(int daysAgo, int? preset, int power, string options, int ring, params (string Name, string Value)[] stats)
        {
            var day = Day(daysAgo, power: power, preset: preset);
            day["stats"] = Stats(stats);
            day["item_equipment_preset_1"] = new JsonArray(new JsonObject { ["item_equipment_slot"] = "반지1", ["item_name"] = "반지", ["item_add_option"] = JsonNode.Parse(options), ["special_ring_level"] = ring });
            return day;
        }
        const string bonus = """{"str":"30","all_stat":"3"}""";
        var (response, text) = await PostDays(
            Saved(0, 1, 1150, bonus, 4, ("STR", "40500")),
            Saved(1, null, 500, bonus, 4, ("STR", "9")),
            Saved(2, 2, 400, bonus, 4, ("STR", "9")),
            Saved(3, 1, 1100, bonus, 4, ("데미지", "47.50"), ("재사용 대기시간 감소 (초)", "3"), ("HP", "1244567"), ("STR", "40500")),
            Saved(4, 1, 1000, "{}", 3, ("STR", "40000"), ("HP", "1234567"), ("데미지", "50.00"), ("재사용 대기시간 감소 (초)", "1")));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.DoesNotMatch(InlineCode, text);
        var rows = Shown(text, "ol", null);
        Assert.Contains("반지1 반지 추가옵션 없음 → STR +30, 올스탯 +3% 특수 반지 레벨 3 → 4 전투력 +100 프리셋 1 달라진 스탯 4개", rows);
        // 펼칠 때 history.js 가 그린다.
        Assert.Contains("STR;40,000 → 40,500;+500|HP;123만 4567 → 124만 4567;+10,000|데미지;50% → 47.5%;-2.5%p|재사용 대기시간 감소;1초 → 3초;+2초", Values(text, "data-stats=\"([^\"]*)\""));
        Assert.Contains("<template><p class=\"muted\">조회할 때 걸려 있던 버프가 섞일 수 있어, 모두 성장한 값은 아닐 수 있습니다.</p></template>", text);
        Assert.Contains($"전투력과 스탯은 {Latest.AddDays(-3).ShortText()} 기록과 비교 견준 스탯은 그대로입니다.", rows);
        Assert.Contains("프리셋을 몰라 스탯을 견주지 않았습니다.", rows);
        Assert.Contains("앞 기록과 프리셋이 달라 스탯을 견주지 않았습니다.", rows);
        Assert.Contains("Text=\"{x:Static history:DayRowModel.StatsNote}\"", Fixture("HistoryView.axaml"));
    }

    [Fact]
    public async Task 스탯과_추가옵션이_없는_옛_줄은_가진_것만_견주고_다시_받는_법을_알린다()
    {
        static JsonObject Outdated(JsonObject day)
        {
            day["outdated"] = true;
            return day;
        }
        static JsonObject Fresh(JsonObject day)
        {
            day["stats"] = Stats(("STR", $"{day["date"]}".Replace("-", "")));
            day["item_equipment_preset_1"]![0]!["item_add_option"] = new JsonObject { ["str"] = "30" };
            return day;
        }
        var (response, text) = await PostDays(Fresh(Day(0, power: 1300)), Fresh(Day(1, power: 1200)), Outdated(Day(2, power: 1100, star: 18)), Outdated(Day(3)), Outdated(Day(4)));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        // 전투력이 그대로인 가장 앞 날은 다시 받지 않는다.
        Assert.Contains("2일은 예전에 받은 기록이라 스탯과 추가옵션을 견주지 못했고, 추가옵션은 원인에서 빠졌을 수 있습니다. 추이의 기록 채우기로 다시 받으면 보입니다.", Shown(text, "section", null));
        Assert.Contains("data-action=\"open-growth\">추이 열기<", text);
        var rows = Shown(text, "ol", null);
        Assert.Equal(1, Regex.Count(rows, "달라진 스탯 1개"));
        Assert.DoesNotContain("추가옵션", rows);
        // 전투력, 레벨, 스타포스는 그대로 보인다.
        Assert.Contains("Lv. 270 12.5% 1100 +100 (+10.0%) 무기 시험 지팡이 ★17 → ★18 스타포스 17 → 18 전투력 +100", rows);
        Assert.DoesNotContain("예전에 받은", (await PostDays(Fresh(Day(0, power: 1300)), Fresh(Day(1)))).Text);
        // 프리셋을 바꿨다 돌아온 날과 견준 앞 기록도 센다.
        (_, text) = await PostDays(Outdated(Day(0, power: 1300)), Fresh(Day(1, power: 5000, preset: 2)), Outdated(Day(2)));
        Assert.Contains(" 2일은 예전에 받은 기록이라", Shown(text, "section", null));
    }

    /// <summary>한 프리셋(전체면 null)의 요약이나 날짜 줄에 보이는 글. 가장 크게 오른 날이 아닌 버튼은 뺀다.</summary>
    private static string Shown(string html, string element, int? preset)
    {
        var part = Assert.Single(Regex.Matches(html, $"<{element}[^>]* data-view=\"{preset}\".*?</{element}>", RegexOptions.Singleline)).Value;
        return Regex.Replace(Regex.Replace(part, "<button(?![^>]*data-gain).*?</button>|<[^>]*>", " "), "\\s+", " ").Trim();
    }

    [Fact]
    public async Task 달라진_날에만_표시를_달고_증감을_색으로_가른다()
    {
        var (_, text) = await PostDays(Day(0, power: 900), Day(1, power: 1200, star: 18), Day(2), Day(3));
        Assert.Equal([true, true, false, false], Regex.Matches(text, "<li( data-changed)?>\\s*<div class=\"day-top\"").Select(row => row.Groups[1].Success));
        Assert.Contains("<span class=\"number loss\">-300 (-25.0%)</span>", text);
        // 바뀐 것이 하나뿐이면 전투력을 그 줄에 붙이고 머리줄의 까닭은 뺀다.
        Assert.Contains("1200 +200 (+20.0%) 무기 시험 지팡이 ★17 → ★18 스타포스 17 → 18 전투력 +200 프리셋 1", Shown(text, "ol", null));
        // 모두 받아 까닭을 알고, 쓴 프리셋이 하나뿐이다.
        Assert.DoesNotContain("원인에서 빠졌을 수", text);
        Assert.DoesNotContain("data-preset", text);
    }

    [Fact]
    public async Task 견줄_것이_없으면_요약이_없고_기록이_없으면_안내만_보인다()
    {
        var (_, one) = await PostDays(Day(0));
        Assert.DoesNotContain("<section", one);
        Assert.EndsWith("1000 첫 기록", Shown(one, "ol", null));
        // 서버에 기록이 없는 날은 기록이 아니다.
        var (_, none) = await PostDays(new JsonObject { ["date"] = Latest.ToString(), ["absent"] = true });
        Assert.Contains("저장된 과거 기록이 없습니다", none);
        Assert.DoesNotContain("<input", none);
    }

    [Fact]
    public async Task 가장_최근_날이_빠졌으면_그날만_받는_버튼을_둔다()
    {
        var name = Latest.AddDays(1) == GameDate.Containing(DateTimeOffset.UtcNow) ? "어제" : Latest.LongText();
        var (_, lacking) = await PostDays(Day(1), Day(2));
        Assert.Contains($">{name} 기록이 없습니다<", lacking);
        Assert.Contains($"data-date=\"{Latest}\" data-calls=\"3\">{name} 기록 받기 · 호출 3건 이상<", lacking);
        // 받았거나, 서버에 기록이 없다고 적어 두었거나, 앞의 날만 비었으면 알리지 않는다.
        var absent = new JsonObject { ["date"] = Latest.ToString(), ["absent"] = true };
        foreach (var days in new JsonObject[][] { [Day(0), Day(2)], [absent, Day(1)], [] })
        {
            var (_, text) = await PostDays(days);
            Assert.DoesNotContain("data-part=\"receive\"", text);
        }
    }

    [Fact]
    public async Task 앞의_날을_뺐으면_알린다()
    {
        const string cut = "기록이 많아 최근 3일만 보입니다.";
        JsonObject[] days = [Day(0, preset: 2), Day(1), Day(2)];
        var (_, whole) = await PostDays(days);
        Assert.DoesNotContain(cut, whole);
        Assert.Contains("프리셋 2의 첫 기록", whole);
        Assert.EndsWith(" 첫 기록", Shown(whole, "ol", null));
        // 앞의 기록이 브라우저에 있으므로 첫 기록이라고 적지 않는다.
        var (_, text) = await Post("history", Responses(("records", Pack(days, isCut: true))));
        Assert.Contains(cut, text);
        Assert.DoesNotContain("첫 기록", text);
    }

    private async Task<(HttpStatusCode Status, string Text, string Line)> Between(params JsonObject[] days)
    {
        var (response, text) = await Post("history-between", $$"""{"records":{{Pack(days)}} }""");
        return (response.StatusCode, text, Regex.Replace(Regex.Replace(text, "<[^>]*>", " "), "\\s+", " ").Trim());
    }

    /// <summary>견주기와 글은 데스크톱의 것이다(windows 의 DayComparisonTests). 여기서는 묶은 두 날을 읽는 것과 모양을 본다.</summary>
    [Fact]
    public async Task 고른_두_날을_견준다()
    {
        JsonObject old = Day(20, symbol: 12), current = Day(0, power: 1200, star: 19, symbol: 14);
        (old["stats"], current["stats"]) = (Stats(("STR", "100"), ("최종 데미지", "10.00")), Stats(("STR", "150"), ("최종 데미지", "8.00")));
        foreach (var days in new[] { new[] { old, current }, [current, old] })
        {
            var (status, text, line) = await Between(days);
            Assert.Equal(HttpStatusCode.OK, status);
            Assert.DoesNotMatch(InlineCode, text);
            Assert.StartsWith($"{Latest.AddDays(-20).ShortText()} → {Latest.ShortText()} 전투력 1000 → 1200 +200 (+20.0%) 무기 시험 지팡이 ★17 → ★19 스타포스 17 → 19 프리셋 1 심볼 시험 지역 12 → 14 달라진 스탯 2개 STR 100 → 150 +50 최종 데미지 10% → 8% -2%p", line);
            Assert.Contains("<span class=\"number loss\">-2%p</span>", text);
        }
    }

    [Fact]
    public async Task 두_날의_프리셋이_다르거나_받지_않은_것이_있으면_적는다()
    {
        var (_, _, line) = await Between(Partly(Day(0, preset: 2)), Day(9, symbol: 12));
        Assert.Contains("프리셋이 달라(1 → 2) 전투력과 스탯은 견주지 않았습니다.", line);
        Assert.Contains($"심볼·HEXA 기록이 {Latest.ShortText()}에 없어 견주지 않았습니다.", line);
        Assert.DoesNotContain("전투력 1000", line);
        // 스탯을 남기기 전에 받은 줄이다.
        Assert.Contains("스탯 기록이 두 날 모두 없어 견주지 않았습니다.", (await Between(Day(0), Day(9))).Line);
    }

    [Fact]
    public async Task 두_날이_아니거나_너무_크면_견주지_않는다()
    {
        Assert.Equal(HttpStatusCode.BadRequest, (await Between(Day(0))).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await Between(Day(0), Day(1), Day(2))).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await Between()).Status);
        // 긴 이름 하나를 자리마다 되풀이해 가리킨다.
        var items = string.Join(',', Enumerable.Range(0, 40).SelectMany(slot => new[] { 0, 1 }.Select(at => $$"""{"item_equipment_slot":"자리{{slot}}","item_name":"{{at}}{{new string('a', 12_000)}}"}""")));
        string Gear(int day) => string.Join(',', Enumerable.Range(1, 3).Select(preset => $"\"item_equipment_preset_{preset}\":[{string.Join(',', Enumerable.Range(0, 40).Select(slot => slot * 2 + day))}]"));
        string Row(int day) => $$"""{{{Gear(day)}},"date":"{{Latest.AddDays(-day)}}","character_level":270,"preset_no":1}""";
        var (response, text) = await Post("history-between", $$"""{"records":{"items":[{{items}}],"days":[{{Row(0)}},{{Row(1)}}]} }""");
        Assert.True(response.StatusCode == HttpStatusCode.RequestEntityTooLarge || text.Length < 3 * HistoryModel.MaxText, $"{response.StatusCode} {text.Length}");
    }

    /// <summary>처음 고를 날만 적고, 고를 날은 history.js 가 줄에서 채운다.</summary>
    [Fact]
    public async Task 두_날이_있어야_두_날_비교를_둔다()
    {
        var (_, text) = await PostDays(Day(0), Day(12), Day(30), Day(31));
        Assert.Contains($"data-start=\"{Latest.AddDays(-30)}\" data-end=\"{Latest}\" hidden", text);
        Assert.Contains("<summary>두 날 비교</summary>", text);
        Assert.Contains("<select></select>", text);
        Assert.DoesNotContain("day-compare", (await PostDays(Day(0))).Text);
    }

    /// <summary>연결해 쓰지 못하는 것은 옮겨 적었다. 날수가 든 문구 가운데 history.js 의 것은 e2e.mjs 가 본다.</summary>
    [Fact]
    public async Task 옮겨_적은_문구가_데스크톱에_있다()
    {
        var desktop = Fixture("HistoryModel.cs") + Fixture("HistoryView.axaml");
        var (_, text) = await PostDays(Day(0, power: 1100), Day(1));
        var (_, empty) = await PostDays();
        foreach (var expected in new[] { "전투력 변화", "가장 크게 오른 날", "달라진 날만 보기", "달라진 날이 없습니다.", "적용 프리셋" })
        {
            Assert.Contains($"\"{expected}\"", desktop);
            if (expected != "적용 프리셋") Assert.Contains($">{expected}<", text);
        }
        // 데스크톱은 기록을 지우지 않아, 지워진다는 글은 웹에만 있다.
        Assert.Contains("\"저장된 과거 기록이 없습니다\"", desktop);
        Assert.Contains(">저장된 과거 기록이 없습니다<", empty);
        Assert.Contains(">추이에서 기록 채우기를 누르면 날짜별 변화가 나옵니다.\n받은 지 30일이 지난 기록은 지워집니다.<", empty);
        Assert.Contains("data-action=\"open-growth\">추이 열기<", empty);
        Assert.Contains("$\"기록 {all.Count}일 중 달라진 날 {changed}일\"", desktop);
        Assert.Contains(">기록 2일 중 달라진 날 1일<", text);
    }

    [Fact]
    public async Task 묶음이_어긋나면_400_이다()
    {
        var date = Latest.ToString();
        async Task<HttpStatusCode> Status(string records) => (await Post("history", Responses(("records", records)))).Response.StatusCode;
        string Row(string preset) => $$"""{"items":[{}],"days":[{"date":"{{date}}","character_level":1,"item_equipment_preset_1":{{preset}}}]}""";
        Assert.Equal(HttpStatusCode.OK, await Status(Row("[0]")));
        Assert.Equal(HttpStatusCode.OK, await Status(Row($"[{string.Join(',', Enumerable.Repeat(0, PackedDays.MaxList))}]")));
        foreach (var records in new[]
                 {
                     Row("[1]"), Row("[-1]"), Row("[0.5]"), Row("[null]"), Row("[{}]"), Row($"[{string.Join(',', Enumerable.Repeat(0, PackedDays.MaxList + 1))}]"),
                     "null", "[]", "{}", """{"items":{},"days":[]}""", """{"items":[]}""", Pack([Day(0), Day(0)]),
                 })
        {
            Assert.Equal(HttpStatusCode.BadRequest, await Status(records));
        }
        Assert.Equal(HttpStatusCode.BadRequest, (await Post("history", Responses())).Response.StatusCode);
    }

    /// <summary>브라우저의 JSON.stringify 는 짝 없는 서로게이트를 이렇게 적는다.</summary>
    [Fact]
    public void 풀리지_않는_글자는_그_값만_비운다()
    {
        var logs = Read(Pack([Day(0), Day(1)]).Replace("\"12.500\"", "\"\\ud800\""))!.Logs;
        Assert.Equal([(null, 1000), (null, 1000)], logs.Select(log => (log.Record.Level, log.Record.CombatPower)));
    }

    [Theory]
    [InlineData("\"starforce\":\"18\"", "\"starforce\":\"\\ud800\"")]
    [InlineData("\"item_name\":\"시험 지팡이\",\"starforce\":\"18\"", "\"starforce\":\"18\"")]
    [InlineData("\"preset_no\":2", "\"preset_no\":\"\\ud800\"")]
    [InlineData("\"preset_no\":2", "\"preset_no\":{}")]
    public void 풀리지_않는_장비가_있으면_그날의_장비만_모르는_것으로_둔다(string from, string to)
    {
        var packed = Pack([Day(0, star: 19), Day(1, star: 18, preset: 2), Day(2)]).Replace("\\uC2DC\\uD5D8 \\uC9C0\\uD321\\uC774", "시험 지팡이");
        Assert.Contains(from, packed);
        var logs = Read(packed.Replace(from, to))!.Logs;
        Assert.Equal([1, null, 1], logs.Select(log => log.Record.Preset));
        Assert.Equal([1000, 1000, 1000], logs.Select(log => log.Record.CombatPower));
        // 가운데 날을 건너뛰고 그 앞날과 견준다.
        Assert.Equal([1, 0, 0], logs.Select(log => log.Gear.Count));
        Assert.Equal(("17", "19"), ($"{logs[0].Gear[0].Before!.Starforce}", $"{logs[0].Gear[0].After!.Starforce}"));
    }

    [Fact]
    public async Task 이_조각만_큰_본문을_받는다()
    {
        async Task<HttpStatusCode> Status(string fragment, string padding) => (await Post(fragment, Responses(("records", Pack([Day(0)])), ("padding", padding), ("days", "[]")))).Response.StatusCode;
        var long_ = $"\"{new string('a', Fragments.MaxBody)}\"";
        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.RequestEntityTooLarge), (await Status("history", long_), await Status("growth", long_)));
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, await Status("history", $"\"{new string('a', Fragments.MaxRecordsBody)}\""));
        string Objects(int count) => $"[{string.Join(',', Enumerable.Repeat("{}", count))}]";
        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.RequestEntityTooLarge), (await Status("history", Objects(Fragments.MaxObjects)), await Status("history", Objects(Fragments.MaxRecordsObjects))));
        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.RequestEntityTooLarge), (await Status("history", $"\"{new string('+', Fragments.MaxEscapes)}\""), await Status("history", $"\"{new string('+', Fragments.MaxRecordsEscapes + 1)}\"")));
    }

    [Fact]
    public async Task 앞의_것을_다_그린_뒤에_풀고_보내는_동안은_막지_않는다()
    {
        using var gate = new SemaphoreSlim(1);
        var isRead = false;
        var context = new DefaultHttpContext { RequestServices = new ServiceCollection().AddLogging().BuildServiceProvider() };
        context.Request.ContentType = "application/json";
        context.Request.Body = new MemoryStream("{}"u8.ToArray());
        var sent = context.Response.Body = new MemoryStream();

        await gate.WaitAsync(Cancellation);
        var drawing = Fragments.RenderAsync(context.Request, _ =>
        {
            isRead = true;
            return Results.Text("<p>기록</p>", "text/html", statusCode: 413);
        }, gate: gate);
        Assert.False(isRead);
        gate.Release();
        var result = await drawing;
        // 다 그렸지만 아직 보내지 않았고, 다음 사람이 그릴 수 있다.
        Assert.Equal((true, 0, 1), (isRead, sent.Length, gate.CurrentCount));

        await result.ExecuteAsync(context);
        Assert.Equal("<p>기록</p>", Encoding.UTF8.GetString(((MemoryStream)sent).ToArray()));
        Assert.Equal((413, "text/html"), (context.Response.StatusCode, context.Response.ContentType));
    }

    [Fact]
    public async Task 그리다_실패해도_다음_사람을_막지_않는다()
    {
        using var gate = new SemaphoreSlim(1);
        var context = new DefaultHttpContext { RequestServices = new ServiceCollection().AddLogging().BuildServiceProvider() };
        context.Request.ContentType = "application/json";
        var sent = context.Response.Body;
        await Assert.ThrowsAsync<InvalidOperationException>(() => Fragments.RenderAsync(context.Request, _ => throw new InvalidOperationException(), gate: gate));
        Assert.Equal(1, gate.CurrentCount);
        Assert.Same(sent, context.Response.Body);
    }

    [Fact]
    public async Task 기록은_하나씩_그린다()
    {
        await Fragments.LargeGate.WaitAsync(Cancellation);
        var drawing = Post("history", Responses(("records", Pack([Day(0)]))));
        try
        {
            // 다른 조각은 기다리지 않는다.
            Assert.Equal(HttpStatusCode.OK, (await Post("growth", Responses(("days", "[]")))).Response.StatusCode);
            await Task.Delay(200, Cancellation);
            Assert.False(drawing.IsCompleted);
        }
        finally
        {
            Fragments.LargeGate.Release();
        }
        Assert.Equal(HttpStatusCode.OK, (await drawing).Response.StatusCode);
    }

    [Fact]
    public async Task 바뀐_것이_너무_많으면_그릴_수_있는_최근_날만_보인다()
    {
        // 하루걸러 서로 다른 장비 100개로 바뀐다.
        string Swapping(int count) => $$"""{"items":[{{string.Join(',', Enumerable.Range(0, 200).Select(at => $$"""{"item_equipment_slot":"{{at % 100}}","item_name":"{{at}}"}"""))}}],"days":[{{string.Join(',', Enumerable.Range(0, count).Select(day =>
            $$"""{"date":"{{Latest.AddDays(-day)}}","character_level":1,"item_equipment_preset_1":[{{string.Join(',', Enumerable.Range(day % 2 * 100, 100))}}]}"""))}}]}""";
        Assert.Equal((51, false), (Read(Swapping(51))!.Logs.Count, Read(Swapping(51))!.IsCut));
        var cut = Read(Swapping(300))!;
        Assert.Equal((50, Latest, true), (cut.Logs.Count, cut.Logs[0].Record.Date, cut.IsCut));
        Assert.Equal(HistoryModel.MaxChanges, cut.Logs.Sum(log => log.Gear.Count));
        Assert.Contains("기록이 많아 최근 50일만 보입니다.", (await Post("history", Responses(("records", Swapping(300))))).Text);
    }

    [Fact]
    public void 뺀_날과_견준_가장_앞_날도_받지_않은_것을_센다()
    {
        // 50일만 보이고, 그 가운데 가장 앞 날에만 전투력이 달라진다. 심볼과 HEXA 는 어느 날도 받지 않았다.
        string Gear(int from) => $"[{string.Join(',', Enumerable.Range(from, 100))}]";
        var items = Enumerable.Range(0, 200).Select(at => $$"""{"item_equipment_slot":"{{at % 100}}","item_name":"{{at}}"}""")
            .Concat(new[] { 1000, 2000 }.Select(power => $$"""{"stat_name":"전투력","stat_value":"{{power}}"}"""));
        var days = Enumerable.Range(0, 80).Select(day =>
            $$"""{"date":"{{Latest.AddDays(-day)}}","character_level":270,"final_stat":[{{(day < 50 ? 201 : 200)}}],"preset_no":1,"item_equipment_preset_1":{{Gear(day % 2 * 100)}}}""");
        var model = Read($$"""{"items":[{{string.Join(',', items)}}],"days":[{{string.Join(',', days)}}]}""")!;
        Assert.Equal((50, true), (model.Logs.Count, model.IsCut));
        Assert.Contains(model.Logs[^1].Record.Date, model.Missing);
    }

    [Theory]
    [InlineData('a', 100_000, 200), InlineData('<', 29_000, 300), InlineData('a', 900_000, 20)]
    public async Task 긴_이름을_날마다_되풀이해_가리켜도_HTML_이_커지지_않는다(char letter, int length, int count)
    {
        // 하루걸러 이름이 긴 두 장비를 오가고 프리셋 셋을 돌아가며 쓴다.
        var items = Enumerable.Range(0, 2).Select(at => $$"""{"item_equipment_slot":"무기","item_name":"{{at}}{{new string(letter, length)}}"}""");
        var days = Enumerable.Range(0, count).Select(day => $$"""
            {"date":"{{Latest.AddDays(-day)}}","character_level":270,"final_stat":[{{2 + day}}],"preset_no":{{day % 3 + 1}},"item_equipment_preset_1":[{{day % 2}}],"item_equipment_preset_2":[{{day % 2}}],"item_equipment_preset_3":[{{day % 2}}]}
            """);
        var powers = Enumerable.Range(0, count).Select(day => $$"""{"stat_name":"전투력","stat_value":"{{1000 + day * day}}"}""");
        var (response, _) = await Post("history", Responses(("records", $$"""{"items":[{{string.Join(',', items.Concat(powers))}}],"days":[{{string.Join(',', days)}}]}""")));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.InRange((await response.Content.ReadAsStringAsync(Cancellation)).Length, 0, 25 * HistoryModel.MaxText);
    }

    [Fact]
    public void 긴_항목을_되풀이해_가리키면_풀다가_멈춘다()
    {
        // 풀리지 않는 장비라 바뀐 것은 없다.
        var repeated = $$"""{"items":["{{new string('a', 100_000)}}"],"days":[{{string.Join(',', Enumerable.Range(1, 90).Select(day =>
            $$"""{"date":"{{Latest.AddDays(-day)}}","character_level":1,"symbol":[{{string.Join(',', Enumerable.Repeat(0, day))}}]}"""))}}]}""";
        Assert.Null(Read(repeated));
    }

    /// <summary>장비가 그대로인 날이 대부분이다. 날마다 다시 풀면 3년치가 몇 초 걸린다.</summary>
    [Fact]
    public void 번호가_같은_날은_장비를_다시_풀지_않는다()
    {
        using var json = JsonDocument.Parse(Pack([Day(0), Day(1), Day(2, star: 18)]));
        var packed = new PackedDays(json.RootElement);
        var gear = json.RootElement.GetProperty("days").EnumerateArray().Select(day => packed.Read(Latest, day).Gear).ToList();
        Assert.Same(gear[0], gear[1]);
        Assert.NotSame(gear[1], gear[2]);
        // 다른 곳이 바뀐 날에도 그대로인 장비는 앞서 푼 것이다.
        GearState Hunt(int at) => gear[at]!.Single(item => item.State.Name == "사냥 지팡이").State;
        Assert.Same(Hunt(1), Hunt(2));
    }

    [Fact]
    public async Task 날마다_이날_보기에_날짜를_적는다()
    {
        var (_, text) = await PostDays(Day(0), Day(1), Day(4));
        GameDate[] dates = [Latest, Latest.AddDays(-1), Latest.AddDays(-4)];
        Assert.Equal(dates.Select(date => date.ToString()), Values(text, "<button[^>]* data-day=\"([^\"]*)\">이날 보기<"));
        Assert.Equal(dates.Select(date => $"{date.LongText()} 이날 보기"), Values(text, "<button[^>]* aria-label=\"([^\"]*)\" data-day"));
        Assert.Contains("Content=\"이날 보기\"", Fixture("HistoryView.axaml"));
    }

    private Task<(HttpResponseMessage Response, string Text)> PostPast(string fragment, params (string, string)[] responses) => Post(fragment, Responses([("is-past", "true"), .. responses]));

    /// <summary>최신 값에만 두는 것은 함께 보내도 그리지 않는다.</summary>
    [Fact]
    public async Task 지난_하루의_개요에는_그날의_값만_있다()
    {
        var (_, latest) = await Post("overview", Responses(("stat", Fixture("stat")), ("item-equipment", Fixture("item-equipment"))));
        var (response, past) = await PostPast("overview", ("stat", Fixture("stat")), ("item-equipment", Fixture("item-equipment")));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.DoesNotMatch(InlineCode, past);
        foreach (var part in new[] { "data-urgent", "캐릭터 점검", "data-summary", "class=\"fetched", "실전 예상 DPS", "dps-tip", "허수딜" })
        {
            Assert.Contains(part, latest);
            Assert.DoesNotContain(part, past);
        }
        const string power = "<p class=\"power maple\">([^<]*)<";
        Assert.Equal(Values(latest, power), Values(past, power));
    }

    [Fact]
    public async Task 지난_하루의_장비는_최신_값과_같게_그린다()
    {
        var gear = ("item-equipment", Fixture("item-equipment"));
        Assert.Equal((await Post("equipment", Responses(gear))).Text, (await PostPast("equipment", gear)).Text);
    }

    [Theory]
    [InlineData("overview", "stat", "{\"final_stat\":null}"), InlineData("equipment", "item-equipment", "{\"item_equipment\":null}")]
    public async Task 지난_하루의_값이_비어_왔으면_안내한다(string fragment, string name, string body)
    {
        const string empty = "이날의 값은 서버가 비워 보냈습니다";
        var (response, text) = await PostPast(fragment, (name, body));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.DoesNotMatch(InlineCode, text);
        Assert.Contains($"data-page=\"{fragment}\"", text);
        Assert.Contains($">{empty}<", text);
        Assert.Contains("class=\"banner thin\"", text);
        Assert.Contains($"\"{empty}\"", Fixture("CharacterModel.cs"));
        // 서버에 그 자료만 없으면 day.js 가 null 로 보낸다.
        Assert.Equal(text, (await PostPast(fragment, (name, "null"))).Text);
        // 그날의 기본 정보도 비었으면 배너와 경험치 바를 비워 둔다.
        foreach (var basic in new[] { "{\"character_name\":null}", "null" })
        {
            var (_, blank) = await Post(fragment, $$"""{"is-past":true,"basic":{{basic}}}""");
            Assert.Contains($">{empty}<", blank);
            Assert.DoesNotContain("banner", blank);
        }
        // 최신 값이면 풀리지 않는 것으로 알린다. 개요는 스탯이 없어도 그린다.
        var (latest, unread) = await Post(fragment, Responses((name, body)));
        Assert.Equal(fragment == "overview" ? HttpStatusCode.OK : HttpStatusCode.BadRequest, latest.StatusCode);
        Assert.Equal(fragment == "overview", unread.Contains("data-unreadable=\"stat\""));
    }
}
