using System.Net;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using MapleDock.App.Growth;
using MapleDock.Core.Models;
using MapleDock.Core.Storage;
using Microsoft.AspNetCore.Mvc.Testing;

namespace MapleDock.Web.Tests;

public sealed class GrowthTests(WebApplicationFactory<Program> factory) : FragmentTests(factory)
{
    private static readonly GameDate Last = GameDate.Parse("2026-12-21")!.Value;
    private static readonly string[] AllDetails = ["symbol-equipment", "hexamatrix", "hexamatrix-stat"];

    /// <summary>하루치. daysAgo 는 마지막 날에서 며칠 앞인지다.</summary>
    private static object Day(int daysAgo, int? level = 270, long? power = 1000, int? preset = 2, string rate = "12.500", string[]? details = null, GameDate? last = null) => new
    {
        date = (last ?? Last).AddDays(-daysAgo).ToString(),
        character_level = level,
        character_exp_rate = rate,
        final_stat = new[] { new { stat_name = "전투력", stat_value = power?.ToString() } },
        preset_no = preset,
        details = details ?? [],
    };

    /// <summary>스탯과 추가옵션을 남기기 전에 받은 하루.</summary>
    private static object Outdated(int daysAgo, long power, int level = 270, string[]? details = null, bool absent = false, int preset = 2) => new
    {
        date = Last.AddDays(-daysAgo).ToString(),
        character_level = level,
        final_stat = new[] { new { stat_name = "전투력", stat_value = $"{power}" } },
        preset_no = preset,
        details = details ?? [],
        outdated = true,
        absent,
    };

    private static object Absent(int daysAgo) => new { date = Last.AddDays(-daysAgo).ToString(), absent = true };

    private static GrowthModel Read(IEnumerable<object> days, GameDate? createdOn = null) =>
        GrowthModel.Read(Encoding.UTF8.GetBytes(Days(days)), createdOn, Last);

    private static string Days(IEnumerable<object> days) => JsonSerializer.Serialize(new { days });

    private static GrowthRange Range(GrowthModel model, HistoryRange range) => model.Ranges.Single(item => item.Range == range);

    private static string MonthStatus(IEnumerable<object> days) => Range(Read(days), HistoryRange.Month).Status;

    private static IEnumerable<object> Month(Func<int, object> day) => Enumerable.Range(0, 30).Select(day);

    [Fact]
    public void 빈_날은_최근_날부터이고_기간마다_앞에서_센다()
    {
        var model = Read([Day(1), Absent(3), Day(40)]);
        Assert.Equal(["2026-12-21", "2026-12-19", "2026-12-17"], model.Days.Take(3).Select(day => day.ToString()));
        Assert.Equal(GameDate.FirstRecorded, model.Days[^1]);
        Assert.Equal([28, 87, 362, 1094], model.Ranges.Select(range => range.Days));
        // BackfillPlan 처럼 빈 날마다 세 건이다.
        Assert.Equal("빈 날 28일, 호출 84건 이상", Range(model, HistoryRange.Month).Status);
        // 생성일 앞은 빈 날이 아니다.
        Assert.Equal(["2026-12-21", "2026-12-20"], Read([], Last.AddDays(-1)).Days.Select(day => day.ToString()));
        Assert.All(Read([], Last.AddDays(-1)).Ranges, range => Assert.Equal(2, range.Days));
    }

    [Fact]
    public void 값이_모두_비어_온_날도_받은_날이다()
    {
        var model = Read(Month(day => new { date = Last.AddDays(-day).ToString(), character_level = (int?)null }));
        var month = Range(model, HistoryRange.Month);
        Assert.Equal("이 기간의 기록이 모두 있습니다.", month.Status);
        Assert.Equal("기록 없음", month.LevelSummary);
        Assert.Equal(30, month.Records.Count);
        Assert.Empty(month.Growth);
        Assert.Null(Trend.Power(month.Records));
        Assert.Null(Trend.Level(month.Records));
        // 서버에 기록이 없던 날은 빈 날에서만 빠진다.
        Assert.Empty(Range(Read(Month(Absent)), HistoryRange.Month).Records);
        Assert.Equal("이 기간의 기록이 모두 있습니다.", MonthStatus(Month(Absent)));
    }

    /// <summary>windows/MapleDock.Tests/BackfillTests.cs 와 같은 자료다. 넷째 날에만 전투력이 오른다.</summary>
    [Theory]
    [InlineData(270, "2026-12-20 symbol-equipment hexamatrix hexamatrix-stat,2026-12-19 symbol-equipment hexamatrix hexamatrix-stat", "2일, 호출 6건")]
    [InlineData(260, "2026-12-20 symbol-equipment hexamatrix hexamatrix-stat,2026-12-19 symbol-equipment hexamatrix hexamatrix-stat", "2일, 호출 6건")]
    [InlineData(259, "2026-12-20 symbol-equipment,2026-12-19 symbol-equipment", "2일, 호출 2건")]
    [InlineData(200, "2026-12-20 symbol-equipment,2026-12-19 symbol-equipment", "2일, 호출 2건")]
    [InlineData(199, "", null)]
    [InlineData(null, "2026-12-20 symbol-equipment hexamatrix hexamatrix-stat,2026-12-19 symbol-equipment hexamatrix hexamatrix-stat", "2일, 호출 6건")]
    public void 전투력이_달라진_날과_그_앞날만_심볼과_HEXA_를_더_받는다(int? level, string details, string? status)
    {
        var model = Read(Month(day => Day(day, level, day <= 1 ? 1100 : 1000)));
        Assert.Equal(details, string.Join(',', model.Details));
        Assert.Equal(status is null ? "이 기간의 기록이 모두 있습니다." : $"심볼·HEXA 기록이 없는 날 {status}", Range(model, HistoryRange.Month).Status);
    }

    [Fact]
    public void 이미_받은_심볼과_HEXA_와_없는_날은_다시_받지_않는다()
    {
        Assert.Equal("이 기간의 기록이 모두 있습니다.", MonthStatus(Month(day => Day(day, power: day <= 1 ? 1100 : 1000, details: AllDetails))));
        var model = Read(Month(day => day == 1
            ? new { date = Last.AddDays(-1).ToString(), character_level = 270, final_stat = new[] { new { stat_name = "전투력", stat_value = "1100" } }, preset_no = 2, absent = true }
            : Day(day, power: day <= 1 ? 1100 : 1000, details: ["hexamatrix"])));
        Assert.Equal(["2026-12-19 symbol-equipment hexamatrix-stat"], model.Details);
        Assert.Equal("심볼·HEXA 기록이 없는 날 1일, 호출 2건", Range(model, HistoryRange.Month).Status);
        // 프리셋을 바꾼 날은 견주지 않는다.
        Assert.Empty(Read(Month(day => Day(day, power: day <= 1 ? 1100 : 1000, preset: day <= 1 ? 1 : 2))).Details);
    }

    [Fact]
    public void 스탯과_추가옵션이_없는_줄은_견줄_날만_다시_받는다()
    {
        // 넷째 날에만 전투력이 오른다. 레벨이 낮아 심볼·HEXA 는 없다.
        var model = Read(Month(day => Outdated(day, day <= 1 ? 1100 : 1000, 199)));
        Assert.Equal(["2026-12-20 stat item-equipment", "2026-12-19 stat item-equipment"], model.Details);
        Assert.Equal("스탯·추가옵션이 없는 날 2일, 호출 4건", Range(model, HistoryRange.Month).Status);
        // 가진 값은 그대로 보인다.
        Assert.Equal((30, 1100L), (Range(model, HistoryRange.Month).Records.Count, Range(model, HistoryRange.Month).Records[^1].CombatPower));

        // 하루는 다시 받았고, 심볼·HEXA 도 받지 않은 날이다. 날마다 한 줄로 모은다.
        model = Read(Month(day => day == 2 ? Day(day) : Outdated(day, day <= 1 ? 1100 : 1000, details: ["hexamatrix", "hexamatrix-stat"])));
        Assert.Equal(["2026-12-20 stat item-equipment symbol-equipment", "2026-12-19 symbol-equipment hexamatrix hexamatrix-stat"], model.Details);
        var month = Range(model, HistoryRange.Month);
        Assert.Equal((2, 6, "심볼·HEXA 기록이 없는 날 2일, 스탯·추가옵션이 없는 날 1일, 호출 6건"), (month.DetailDays, month.DetailCalls, month.Status));

        Assert.Equal("빈 날 27일, 스탯·추가옵션이 없는 날 2일, 호출 85건 이상", MonthStatus([Outdated(0, 1100, 199), Outdated(1, 1100, 199), Outdated(2, 1000, 199)]));
        // 서버에 없는 날은 다시 부르지 않는다.
        Assert.Equal("이 기간의 기록이 모두 있습니다.", MonthStatus(Month(day => Outdated(day, day <= 1 ? 1100 : 1000, 199, absent: true))));
    }

    [Fact]
    public void 프리셋을_바꿨다_돌아온_날도_견준_기록과_함께_다시_받는다()
    {
        // 프리셋 1 은 40일 앞과 5일 앞, 0일 앞에 썼고, 그사이의 프리셋 2 는 전투력이 그대로다.
        object Swapped(int day) => Outdated(day, day switch { 0 => 1300, 5 => 1200, 40 => 1000, _ => 5000 }, 199, preset: day is 0 or 5 or 40 ? 1 : 2);
        var model = Read(Enumerable.Range(0, 60).Select(Swapped));
        Assert.Equal(["2026-12-21 stat item-equipment", "2026-12-16 stat item-equipment", "2026-11-11 stat item-equipment"], model.Details);
        // 짧은 기간에서 받을 날도 전체의 앞부분이다. 기간 밖의 먼 기록은 긴 기간에서 받는다.
        Assert.Equal([2, 3, 3, 3], model.Ranges.Select(range => range.DetailDays));
        Assert.Equal("스탯·추가옵션이 없는 날 2일, 호출 4건", Range(model, HistoryRange.Month).Status);
        // 심볼·HEXA 는 이런 날에 받지 않는다.
        Assert.Empty(Read(Enumerable.Range(0, 60).Select(day => Day(day, power: day is 0 or 5 or 40 ? 1000 + day : 5000, preset: day is 0 or 5 or 40 ? 1 : 2))).Details);
    }

    [Fact]
    public void 빈_날의_호출과_심볼_HEXA_의_호출을_따로_센다()
    {
        // 앞의 열흘만 받았고, 그 가운데 하루에 전투력이 올랐다.
        var month = Range(Read(Enumerable.Range(0, 10).Select(day => Day(day, power: day <= 1 ? 1100 : 1000))), HistoryRange.Month);
        Assert.Equal((20, 60, 2, 6), (month.Days, month.DayCalls, month.DetailDays, month.DetailCalls));
        Assert.Equal("빈 날 20일, 호출 66건 이상", month.Status);
    }

    [Fact]
    public void 기간의_첫날은_기간_밖의_앞_기록과_견준다()
    {
        // 30일의 첫날(29일 앞)에 전투력과 레벨이 오른다.
        var model = Read(Enumerable.Range(0, 40).Select(day => Day(day, day <= 29 ? 271 : 270, day <= 29 ? 1100 : 1000)));
        var month = Range(model, HistoryRange.Month);
        Assert.Equal((2, 6), (month.DetailDays, month.DetailCalls));
        Assert.StartsWith(Last.AddDays(-30).ToString(), model.Details[1]);
        Assert.Equal(30, month.Growth.Count);
        Assert.Equal((Last.AddDays(-29), 1.0), (month.Growth[0].Date, month.Growth[0].Levels));
        Assert.Equal("하루 평균 +3.3%, 최고 +100.0% (기간 합계 +100.0%)", month.GrowthSummary);
        Assert.Equal("Lv.271 12.5% → Lv.271 12.5%", month.LevelSummary);
    }

    [Fact]
    public void 조회할_수_없는_날의_줄은_버린다()
    {
        var model = Read([Day(-1), Day(1), .. new[] { "2023-12-20", "2024-02-30", "2026-13-41", "" }.Select(date => new { date, character_level = 1 })]);
        Assert.Equal(Last.AddDays(-1), Assert.Single(Range(model, HistoryRange.All).Records).Date);
        Assert.Equal(29, Range(model, HistoryRange.Month).Days);
    }

    [Fact]
    public void 읽지_못한_값만_비운다()
    {
        var record = Assert.Single(Range(Read([new { date = Last.ToString(), character_level = "가", character_exp_rate = "1", final_stat = new[] { new { stat_name = "전투력", stat_value = "1000000000000001" } }, preset_no = 3 }]), HistoryRange.Month).Records);
        Assert.Equal(new DailyRecord(Last, null, null, null, 3), record);
    }

    /// <summary>자료와 기대하는 글은 데스크톱의 LevelForecastTests 와 같은 파일이다.</summary>
    [Fact]
    public void 다음_레벨_예상은_데스크톱과_같은_자료에서_같다()
    {
        using var file = JsonDocument.Parse(Fixture("level-forecast"));
        Assert.All(file.RootElement.EnumerateArray(), item =>
        {
            GameDate Date(string name) => GameDate.Parse(item.GetProperty(name).GetString()!)!.Value;
            var days = item.GetProperty("days").EnumerateArray().Index().Where(day => day.Item.ValueKind != JsonValueKind.Null).Select(day =>
            {
                var parts = day.Item.GetString()!.Split(' ');
                return new { date = Date("first").AddDays(day.Index).ToString(), character_level = int.Parse(parts[0]), character_exp_rate = parts.ElementAtOrDefault(1), character_exp = parts.Length > 2 ? long.Parse(parts[2]) : (long?)null };
            });
            Assert.Equal(item.GetProperty("text").GetString(), GrowthModel.Read(Encoding.UTF8.GetBytes(Days(days)), null, Date("last")).Forecast);
        });
    }

    /// <summary>필드 하나라도 덜 남기면 그날은 저장된 30일 동안 모르는 날이 된다. day.json 의 row 는 records.test.mjs 가 브라우저의 것과 같은지 본다.</summary>
    [Fact]
    public void 줄여_저장한_하루가_원래_응답과_같은_기록을_낸다()
    {
        using var file = JsonDocument.Parse(Fixture("day"));
        var row = file.RootElement.GetProperty("row");
        var read = file.RootElement.GetProperty("responses").EnumerateObject().ToDictionary(response => response.Name, response => (Original: Values(response.Name, response.Value), Saved: Values(response.Name, row)));
        Assert.All(read.Values, values => Assert.Equal(values.Original, values.Saved));
        Assert.Equal(StatText.Read(file.RootElement.GetProperty("responses").GetProperty("stat")), StatText.Read(row, "stats"));
        Assert.Equal("""[{"Item1":271,"Item2":45.678},1234567]""", read["basic"].Saved);
        Assert.Equal("123456789", read["stat"].Saved);
        Assert.Contains("스펙트럼 시험 스탯\\t2", read["symbol-equipment"].Saved);
        Assert.Contains("\"Additional\":\"STR +30, 올스탯 +3%\"", read["item-equipment"].Saved);
        // 남기는 스탯의 이름은 records.js 에 옮겨 적었다.
        Assert.Equal(StatText.Kept.Select(stat => stat.Name), row.GetProperty("stats").EnumerateArray().Select(stat => stat.GetProperty("stat_name").GetString()!));
        Assert.Contains("HEXA 스탯 4 마력 증가\\t5", read["hexamatrix-stat"].Saved);

        static string Values(string name, JsonElement json) => JsonSerializer.Serialize<object?>(name switch
        {
            "basic" => new object?[] { DaySummary.Level(json), DaySummary.Experience(json) },
            "stat" => DaySummary.CombatPower(json),
            "item-equipment" => DaySummary.Gear(json),
            "symbol-equipment" => LevelText.Symbols(json),
            "hexamatrix" => LevelText.Cores(json),
            _ => LevelText.Stats(json),
        }, Readable);
    }

    private static readonly JsonSerializerOptions Readable = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping, IncludeFields = true };

    [Fact]
    public void 차트의_자리는_날짜로_잡고_선은_프리셋마다_긋는다()
    {
        var records = Range(Read([Day(10, power: 100, preset: 1), Day(8, power: 200, preset: 2), Day(5, power: 150, preset: 1), Day(1, power: 300, preset: null), Day(0, power: 100, preset: 2)]), HistoryRange.Month).Records;
        var trend = Trend.Power(records)!;
        Assert.Equal((Last.AddDays(-10), Last, "최고 300", "최저 100"), (trend.First, trend.Last, trend.Top, trend.Bottom));
        Assert.Equal(
            [
                new("power-line preset1", "M0 100L500 75"), new("power-line preset2", "M200 50L1000 100"),
                new("dots preset1", "M0 100h0M500 75h0"), new("dots preset2", "M200 50h0M1000 100h0"), new("dots", "M900 0h0"),
            ],
            trend.Lines);
        // 하루뿐이면 가운데의 점이다.
        Assert.Equal([new("dots preset2", "M500 100h0")], Trend.Power([.. records.TakeLast(1)])!.Lines);
        Assert.Equal([new("level-line dots", "M500 100h0")], Trend.Level([.. records.TakeLast(1)])!.Lines);
    }

    /// <summary>growth.js 가 이 줄과 차트의 첫날, 마지막 날로 고를 날을 찾는다.</summary>
    [Fact]
    public async Task 차트에서_고를_날의_값은_한_번만_적는다()
    {
        Assert.Equal(
            "2026-12-19;1억\u00a02345만\u00a0·\u00a0프리셋\u00a02;2;Lv.270\u00a012.5%;".Replace("\u00a0·\u00a0", "\u00a0· ")
            + "|2026-12-20;;;Lv.270\u00a014.5%;+2.0%"
            + "|2026-12-21;1000;;;",
            Read([Day(0, level: null, preset: null), Day(1, power: null, preset: null, rate: "14.500"), Day(2, power: 1_2345_0000)]).Values);

        var (_, text) = await PostDays(day => Day(day, power: day < 3 ? null : 1000, preset: day == 5 ? 2 : 1, rate: $"{60 - day}.000", last: Latest));
        Assert.Single(Values(text, "data-values=\"([^\"]+)\""));
        var quarter = Regex.Match(text, "data-records=\"90\">.*?data-records=\"365\"", RegexOptions.Singleline).Value;
        Assert.Equal(["power", "power", "power", "level", "daily"], Values(quarter, "role=\"slider\"[^>]*data-chart=\"([a-z]+)\""));
        string[] first = [$"{Latest.AddDays(-29)}", $"{Latest.AddDays(-29)}", $"{Latest.AddDays(-5)}", $"{Latest.AddDays(-29)}", $"{Latest.AddDays(-28)}"];
        Assert.Equal(first, Values(quarter, "data-first=\"([^\"]+)\""));
        Assert.Equal([$"{Latest.AddDays(-3)}", $"{Latest.AddDays(-3)}", $"{Latest.AddDays(-5)}", $"{Latest}", $"{Latest}"], Values(quarter, "data-last=\"([^\"]+)\""));
        Assert.Equal(5, Values(quarter, "<button type=\"button\" data-day[^>]*>(이날 보기 · 호출 2건)</button>").Count());
    }

    [Fact]
    public void 점은_예순_개_안팎으로_솎되_마지막과_번호를_모르는_날은_남긴다()
    {
        var records = Range(Read(Enumerable.Range(0, 200).Select(day => Day(day, power: 1000 - day, preset: day is 7 or 8 ? null : 1))), HistoryRange.All).Records;
        var lines = Trend.Power(records)!.Lines;
        Assert.Equal([67, 2], lines.Skip(1).Select(line => line.Path.Count(letter => letter == 'M')));
        Assert.EndsWith("M1000 0h0", lines[1].Path);
    }

    [Fact]
    public void 오르지_않은_날의_막대도_보인다()
    {
        // 이틀에 한 번 50% 씩 오른다.
        var growth = Range(Read(Enumerable.Range(0, 9).Select(day => Day(8 - day, 250 + day / 4, rate: day % 4 < 2 ? "0" : "50"))), HistoryRange.Month).Growth;
        var trend = Trend.Daily(growth);
        Assert.Equal("clamp(2px, 8.13cqw, 16px)", trend.Lines[0].Width);
        Assert.StartsWith("M0 99.29V100M142.86 0V100", trend.Lines[0].Path);
        Assert.Equal("average-line", trend.Lines[1].Kind);
        Assert.Single(Trend.Daily([.. growth.Take(1)]).Lines);
    }

    /// <summary>조각은 지금을 기준으로 그려 마지막 날에 맞춘다.</summary>
    private Task<(HttpResponseMessage Response, string Text)> PostDays(Func<int, object> day, int count = 30) =>
        Post("growth", Responses(("days", JsonSerializer.Serialize(Enumerable.Range(0, count).Select(day)))));

    private static GameDate Latest => GameDate.LatestRecorded(DateTimeOffset.UtcNow);

    [Fact]
    public async Task 기간과_프리셋을_모두_그려_두고_90일과_전체를_보인다()
    {
        var (response, text) = await PostDays(day => Day(day, 250 + (30 - day) / 10, 1000 + (30 - day) * 10, day % 5 == 0 ? 2 : 1, last: Latest));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.DoesNotMatch(InlineCode, text);
        Assert.Equal(["30일", "90일", "1년", "전체"], Values(text, "data-range=\"\\d+\"[^>]*>([^<]*)<"));
        Assert.Equal(["90"], Values(text, "data-range=\"(\\d+)\"[^>]*aria-pressed=\"true\""));
        Assert.Equal(["30", "365", "0"], Values(text, "data-records=\"(\\d+)\" hidden"));
        var quarter = Regex.Match(text, "data-records=\"90\">.*?data-records=\"365\"", RegexOptions.Singleline).Value;
        Assert.Equal(["전체", "프리셋 1", "프리셋 2"], Values(quarter, "data-preset[^>]*>([^<]*)<"));
        Assert.Equal(["1", "2"], Values(quarter, "data-power=\"(\\d)\" hidden"));
        Assert.Contains("프리셋 1</span><span class=\"growth-summary secondary number\" title=\"1010 → 1290 (최고\u00a01290)\"", quarter);
        Assert.Equal(["전투력 추이", "레벨 · 경험치 추이", "하루 성장량"], Values(quarter, "<h3>([^<]*)</h3>"));
        Assert.Contains("aria-label=\"전투력 추이. 프리셋 1 1010 → 1290 (최고\u00a01290), 프리셋 2 1050 → 1300 (최고\u00a01300)\"", quarter);
    }

    [Fact]
    public async Task 다음_레벨_예상은_어느_기간에서나_같고_예상할_수_없으면_줄이_없다()
    {
        // 하루 2% 씩 올라 70% 다.
        var (_, text) = await PostDays(day => Day(day, 285, rate: $"{70 - day * 2}.000", last: Latest), count: 11);
        Assert.Equal(Enumerable.Repeat("최근 속도면 15일쯤 뒤 Lv.286", 4), Values(text, "<p class=\"muted number\">([^<]*)</p>"));
        (_, text) = await PostDays(day => Day(day, 285, rate: $"{70 - day * 2}.000", last: Latest), count: 7);
        Assert.DoesNotContain("최근 속도면", text);
        Assert.DoesNotContain("<p class=\"muted number\">", text);
    }

    [Fact]
    public async Task 프리셋이_하나면_고르는_칸이_없고_비면_안내만_보인다()
    {
        var (_, one) = await PostDays(day => Day(day, last: Latest));
        Assert.DoesNotContain("data-preset", one);
        var (_, none) = await PostDays(day => Day(day, power: null, last: Latest));
        Assert.Contains("기록 없음", none);
        var (_, empty) = await PostDays(day => Day(day, last: Latest), count: 0);
        Assert.Equal(4, Regex.Count(empty, "저장된 과거 기록이 없습니다"));
        Assert.Equal(4, Regex.Count(empty, "받은 지 30일이 지난 기록은 지워집니다\\."));
        Assert.DoesNotContain("<h3>", empty);
        Assert.Contains("빈 날 30일, 호출 90건 이상", empty);
        Assert.Contains($"data-days=\"{Latest},{Latest.AddDays(-1)},", empty);
    }

    [Fact]
    public async Task 날짜가_겹치거나_줄을_풀지_못하면_400_이다()
    {
        async Task<HttpStatusCode> Status(params string[] dates) =>
            (await Post("growth", Responses(("days", JsonSerializer.Serialize(dates.Select(date => new { date, character_level = 1 })))))).Response.StatusCode;
        Assert.Equal(HttpStatusCode.OK, await Status(Latest.ToString(), "2023-12-21"));
        Assert.Equal(HttpStatusCode.BadRequest, await Status(Latest.ToString(), Latest.ToString()));
        foreach (var days in new[] { "null", "{}", "[1]", "[{}]", $"[{{\"date\":\"{Latest}\",\"details\":[1]}}]" })
        {
            Assert.Equal(HttpStatusCode.BadRequest, (await Post("growth", Responses(("days", days)))).Response.StatusCode);
        }
        Assert.Equal(HttpStatusCode.BadRequest, (await Post("growth", """{"days":[]}""")).Response.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Post("growth", Responses())).Response.StatusCode);
    }

    [Fact]
    public async Task 전체_기간을_보내도_상한_안이다()
    {
        var count = Latest.Date.DayNumber - GameDate.FirstRecorded.Date.DayNumber + 1;
        var body = Responses(("days", JsonSerializer.Serialize(Enumerable.Range(0, count).Select(day => Day(day, power: 123_456_789 + day, details: AllDetails, last: Latest)))));
        var (response, text) = await Post("growth", body);
        TestContext.Current.TestOutputHelper?.WriteLine($"{count}일: 본문 {body.Length / 1024}KB, 조각 {text.Length / 1024}K자");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("이 기간의 기록이 모두 있습니다.", text);
    }
}
