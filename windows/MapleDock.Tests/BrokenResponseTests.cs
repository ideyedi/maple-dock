using System.Text.Json;
using MapleDock.App.Shared;
using MapleDock.Core.Models;
using MapleDock.Core.OpenApi;
using MapleDock.Core.Storage;

namespace MapleDock.Tests;

/// <summary>서버가 약속과 다른 응답을 보내도 저장소를 더럽히거나 앱이 죽지 않아야 한다.</summary>
public class BrokenResponseTests : StoreTests
{
    private static readonly GameDate Day = Stub.Day("2026-12-21");

    private static async Task<OpenApiFailure> Failure(Func<Task> action) => (await Assert.ThrowsAsync<OpenApiException>(action)).Failure;

    [Theory]
    [InlineData("<html>점검</html>"), InlineData(""), InlineData("[]"), InlineData("null"), InlineData("\"점검\""), InlineData("""{"character_level":""")]
    public async Task JSON_객체가_아니면_저장된_값을_덮지_않는다(string body)
    {
        var store = Open();
        await Loader(new StubTransport(200, Stub.FixtureText("stat")), store).RefreshAsync(CharacterResource.Stat, "a", Cancellation);
        var broken = Loader(new StubTransport(200, body), store);
        Assert.Equal(OpenApiFailure.MalformedResponse, await Failure(() => broken.RefreshAsync(CharacterResource.Stat, "a", Cancellation)));
        Assert.Equal(OpenApiFailure.MalformedResponse, await Failure(() => broken.LoadRecordAsync(CharacterResource.Stat, "a", Day, cancellation: Cancellation)));
        Assert.Equal(OpenApiFailure.MalformedResponse, await Failure(() => Stub.Client(new StubTransport(200, body)).GetAsync(Endpoint.CharacterList, cancellation: Cancellation)));
        Assert.NotNull(await store.LatestAsync(CharacterResource.Stat, "a"));
        Assert.Equal("응답을 해석하지 못했습니다.", ErrorMessage.For(new OpenApiException(OpenApiFailure.MalformedResponse)));
        Assert.False(await store.HasRecordAsync(CharacterResource.Stat, "a", Day));
    }

    [Fact]
    public async Task 직업에_없는_스탯이_null_로_와도_나머지는_저장하고_보인다()
    {
        const string body = """{"character_class":"데몬어벤져","final_stat":[{"stat_name":"HP","stat_value":"500000"},{"stat_name":"MP","stat_value":null},{"stat_name":"전투력","stat_value":"12345678"},null]}""";
        var store = Open();
        await Loader(new StubTransport(200, body), store).RefreshAsync(CharacterResource.Stat, "a", Cancellation);
        var stat = (await store.LatestAsync(CharacterResource.Stat, "a"))!.Value;
        Assert.Equal(["HP", "전투력"], stat.Stats.Select(item => item.Name));
        Assert.Equal(12_345_678, stat.CombatPower);
        Assert.Null(stat["MP"]);
    }

    [Fact]
    public void 항목_하나가_비어_와도_나머지는_읽는다()
    {
        const string hat = """{"item_equipment_slot":"모자","item_equipment_part":null,"item_name":"시험 모자","starforce":"","item_total_option":{"str":"","dex":"7"}}""";
        var gear = JsonReading.Parse(Stub.Utf8($$"""{"item_equipment":[{{hat}},{"item_equipment_slot":"무기","item_name":null},null],"item_equipment_preset_1":[{{hat}},{"item_equipment_slot":null,"item_name":"이름만"}]}"""), ItemEquipment.Read);
        var item = Assert.Single(gear.Equipped);
        Assert.Equal((0, 0, 7), (item.Starforce, item.Total[ItemOption.Str], item.Total[ItemOption.Dex]));
        Assert.Single(gear.Presets[0]);

        var list = JsonReading.Parse(Stub.Utf8("""
            {"account_list":[{"account_id":null,"character_list":[
                {"ocid":"a","character_name":"시험하나","world_name":"스카니아","character_class":null,"character_level":null},
                {"ocid":null,"character_name":"시험둘","world_name":"스카니아","character_class":"비숍","character_level":200}]},
                {"account_id":"b","character_list":null}]}
            """), CharacterList.Read);
        Assert.Equal(["a"], list.Accounts.SelectMany(account => account.Characters).Select(character => character.Ocid));

        var basic = JsonReading.Parse(Stub.Utf8("""{"character_name":"시험하나","world_name":"스카니아","character_class":"비숍","character_level":300,"character_exp":null,"character_exp_rate":null}"""), CharacterBasic.Read);
        Assert.Null(basic.ExperienceRate);
    }

    [Theory]
    [InlineData("00FF"), InlineData("FFFF"), InlineData("")]
    public async Task 깨진_기록이_있어도_나머지_요약은_다시_만든다(string stored)
    {
        await Loader(new StubTransport(200, """{"character_level":250}"""), Open()).LoadRecordAsync(CharacterResource.Basic, "a", Day, cancellation: Cancellation);
        using (var old = new SqliteDatabase(File))
        {
            old.Execute($"INSERT INTO record (ocid, resource, date, body) VALUES ('a', 'basic', '2026-12-20', x'{stored}')");
            old.Execute("PRAGMA user_version = 0");
        }
        Assert.Equal([250], (await Open().HistoryAsync("a", Day.AddDays(-1))).Select(record => record.Level));
    }

    [Theory]
    [InlineData("FFFF"), InlineData("")]
    public async Task 그날의_기록이_깨졌으면_없는_것으로_읽는다(string stored)
    {
        var store = Open();
        await Loader(new StubTransport(200, "{}"), store).LoadRecordAsync(CharacterResource.ItemEquipment, "a", Day, cancellation: Cancellation);
        using (var other = new SqliteDatabase(File)) other.Execute($"UPDATE record SET body = x'{stored}'");
        Assert.Null(await store.RecordIfCompleteAsync(CharacterResource.ItemEquipment, "a", Day));
    }

    [Fact]
    public void 지나치게_큰_수는_받지_않는다()
    {
        static EquippedItem Item(string star) => JsonReading.Parse(
            Stub.Utf8($$"""{"item_equipment_slot":"모자","item_equipment_part":"모자","item_name":"-","starforce":{{star}}}"""), EquippedItem.Read);
        Assert.Equal(25, Item("\"25\"").Starforce);
        Assert.Equal(1_000_000_000, Item("1000000000").Starforce);
        foreach (var star in new[] { "9223372036854775807", "\"9223372036854775807\"", "\"-9223372036854775808\"", "1e30", "1000000001", "\"-1000000001\"" })
        {
            Assert.ThrowsAny<JsonException>(() => Item(star));
        }
        // 받을 수 있는 가장 큰 값을 한 벌 가득 더해도 넘치지 않는다.
        Assert.Equal(60_000_000_000, EquipmentStatistics.From([.. Enumerable.Repeat(Item("1000000000"), 60)]).TotalStarforce);
        var strong = JsonReading.Parse(Stub.Utf8("""{"item_equipment_slot":"모자","item_equipment_part":"모자","item_name":"-","item_total_option":{"str":"1000000000"}}"""), EquippedItem.Read);
        Assert.Equal([new OptionTotal("STR", 60_000_000_000, "", 60_000_000_000)], EquipmentStatistics.From([.. Enumerable.Repeat(strong, 60)], []).OptionTotals);
        var basic = Endpoint.Character(CharacterResource.Basic, "a").Decode(Stub.Fixture("basic"));
        Assert.Contains("★60000000000", CharacterSummaryText.Make(basic, new CharacterStat([]), new ItemEquipment(1, [.. Enumerable.Repeat(Item("1000000000"), 60)], [], null), null));
    }

    /// <summary>그래프와 전날 비교에 쓰는 값은 셈이 넘치지 않는 것만 남긴다.</summary>
    [Theory]
    [InlineData("9223372036854775807", "inf"), InlineData("-9223372036854775808", "nan"), InlineData("1001", "1e300"), InlineData("-1", "-5")]
    [InlineData("1000000000000001", "100.001"), InlineData("2147483648", "Infinity")]
    public async Task 말이_안_되는_값은_요약에서_뺀다(string number, string rate)
    {
        var store = Open();
        var server = new StubTransport(address => (200, address.Resource() == "basic"
            ? $$"""{"character_level":{{number}},"character_exp_rate":"{{rate}}"}"""
            : $$"""{"final_stat":[{"stat_name":"전투력","stat_value":"{{number}}"}]}"""));
        await Loader(server, store).LoadRecordAsync(CharacterResource.Basic, "a", Day, cancellation: Cancellation);
        await Loader(server, store).LoadRecordAsync(CharacterResource.Stat, "a", Day, cancellation: Cancellation);
        var record = Assert.Single(await store.HistoryAsync("a", Day));
        Assert.Equal((null, null), (record.Level, record.ExperienceRate));
        // 전투력은 레벨보다 큰 값까지 나올 수 있다.
        Assert.Equal(number is "1001" or "2147483648" ? long.Parse(number) : null, record.CombatPower);
    }

    [Fact]
    public async Task 나올_수_있는_가장_큰_값은_요약에_남긴다()
    {
        var store = Open();
        var server = new StubTransport(address => (200, address.Resource() == "basic"
            ? """{"character_level":1000,"character_exp_rate":"100"}"""
            : """{"final_stat":[{"stat_name":"전투력","stat_value":"1000000000000000"}]}"""));
        await Loader(server, store).LoadRecordAsync(CharacterResource.Basic, "a", Day, cancellation: Cancellation);
        await Loader(server, store).LoadRecordAsync(CharacterResource.Stat, "a", Day, cancellation: Cancellation);
        Assert.Equal([new DailyRecord(Day, 1000, 100, 1_000_000_000_000_000, null)], await store.HistoryAsync("a", Day));
    }
}
