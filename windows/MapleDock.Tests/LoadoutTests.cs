using System.Text.Json;
using MapleDock.Core.Models;
using MapleDock.Core.OpenApi;
using MapleDock.Core.Storage;

namespace MapleDock.Tests;

public class LoadoutTests : StoreTests
{
    private const string NoHyperStat = """{"hyper_stat_preset_1":[],"hyper_stat_preset_2":null,"hyper_stat_preset_3":[]}""";
    private const string NoAbility = """{"ability_info":null,"ability_preset_1":null,"ability_preset_2":null,"ability_preset_3":{"ability_info":[]}}""";
    private const string NoSets = """{"set_effect":[]}""";

    private static T Read<T>(CharacterResource<T> resource, string body) => Endpoint.Character(resource, "a").Decode(Stub.Utf8(body));

    private static string Lines(params string[] values) =>
        $"[{string.Join(',', values.Select(value => $$"""{"ability_no":"1","ability_grade":"레전드리","ability_value":"{{value}}"}"""))}]";

    private static Ability AbilityWith(params string[] values) =>
        Read(CharacterResource.Ability, $$"""{"preset_no":1,"ability_info":{{Lines(values)}},"ability_preset_1":{"ability_info":{{Lines(values)}}},"ability_preset_2":null,"ability_preset_3":null}""");

    [Fact]
    public void 하이퍼스탯_프리셋_셋을_스탯마다_한_줄로_견준다()
    {
        var stat = Read(CharacterResource.HyperStat, """
            {"use_preset_no":"2","use_available_hyper_stat":1200,
             "hyper_stat_preset_1":[{"stat_type":"STR","stat_point":0,"stat_level":0,"stat_increase":null},{"stat_type":"보스 몬스터 데미지","stat_level":"10","stat_increase":"보스 데미지 35% 증가"},{"stat_type":"DEX","stat_level":0},null],
             "hyper_stat_preset_1_remain_point":1234,
             "hyper_stat_preset_2":[{"stat_type":"STR","stat_level":3,"stat_increase":90.5},{"stat_type":"보스 몬스터 데미지","stat_level":null,"stat_increase":null},{"stat_type":null,"stat_level":5}],
             "hyper_stat_preset_2_remain_point":"0",
             "hyper_stat_preset_3":null,"hyper_stat_preset_3_remain_point":null}
            """);
        Assert.Equal(2, stat.ActivePreset);
        Assert.Equal(
            ["STR 0:,3:90.5,0:", "보스 몬스터 데미지 10:보스 데미지 35% 증가,0:,0:"],
            stat.Rows.Select(row => $"{row.Name} {string.Join(',', row.Cells.Select(cell => $"{cell.Level}:{cell.Increase}"))}"));
        Assert.Equal((2, "프리셋 2 상승량"), (stat.FirstShown, HyperStat.IncreaseTitle(2)));
        Assert.Equal([true, false, true], stat.Rows[0].Cells.Select(cell => cell.IsZero));
        Assert.Equal(["프리셋 1", "프리셋 2 적용 중", "프리셋 3"], stat.Presets.Select(preset => preset.Title));
        Assert.Equal([("남은 포인트 1,234", true), ("남은 포인트 0", false), ("", false)], stat.Presets.Select(preset => (preset.RemainingText, preset.HasRemaining)));
    }

    [Fact]
    public void 올린_스탯의_상승량이_비어_오면_줄표로_적는다()
    {
        var stat = Read(CharacterResource.HyperStat, """{"use_preset_no":null,"hyper_stat_preset_1":[{"stat_type":"STR","stat_level":1,"stat_increase":"30"}],"hyper_stat_preset_2":[{"stat_type":"STR","stat_level":2,"stat_increase":null}],"hyper_stat_preset_3":[{"stat_type":"STR","stat_level":0,"stat_increase":""}]}""");
        Assert.Equal(["30", "-", ""], stat.Rows[0].Cells.Select(cell => cell.Increase));
        Assert.Equal(1, stat.FirstShown);
    }

    [Theory]
    [InlineData("\"3\"", 3), InlineData("3", 3), InlineData("null", null), InlineData("\"\"", null), InlineData("0", null), InlineData("\"4\"", null), InlineData("\"없음\"", null)]
    public void 모르는_프리셋_번호는_적지_않는다(string number, int? expected)
    {
        var stat = Read(CharacterResource.HyperStat, $$"""{"use_preset_no":{{number}},"hyper_stat_preset_1":[{"stat_type":"STR","stat_level":1,"stat_increase":"30"}],"hyper_stat_preset_2":[],"hyper_stat_preset_3":[]}""");
        var ability = Read(CharacterResource.Ability, $$"""{"preset_no":{{number}},"ability_info":[],"ability_preset_1":null,"ability_preset_2":null,"ability_preset_3":null}""");
        Assert.Equal((expected, expected), (stat.ActivePreset, ability.ActivePreset));
        Assert.Equal(expected is null ? null : "하이퍼스탯 3번 · 어빌리티 3번 적용 중", new Loadout(stat, ability, null).ActiveText);
        Assert.Equal(expected is null ? null : "어빌리티 3번 적용 중", new Loadout(null, ability, null).ActiveText);
    }

    [Fact]
    public void 어빌리티_프리셋_세_벌과_적용_중인_것을_읽는다()
    {
        var ability = Read(CharacterResource.Ability, $$"""
            {"ability_grade":"레전드리","ability_info":{{Lines("보스 몬스터 공격 시 데미지 20% 증가")}},"remain_fame":"1234567","preset_no":"1",
             "ability_preset_1":{"ability_preset_grade":"레전드리","ability_info":[{"ability_no":1,"ability_grade":"레전드리","ability_value":"보스 몬스터 공격 시 데미지 20% 증가"},{"ability_no":"2","ability_grade":null,"ability_value":null}]},
             "ability_preset_2":{"ability_preset_grade":"에픽","ability_info":[{"ability_no":"1","ability_grade":"에픽","ability_value":"메소 획득량 10% 증가"}]},
             "ability_preset_3":null}
            """);
        Assert.Equal(["프리셋 1 적용 중", "프리셋 2", "프리셋 3"], ability.Presets.Select(preset => preset.Title));
        Assert.Equal(["레전드리", "에픽", ""], ability.Presets.Select(preset => preset.Grade));
        Assert.Equal([new AbilityLine("레전드리", "보스 몬스터 공격 시 데미지 20% 증가")], ability.Presets[0].Lines);
        Assert.Empty(ability.Presets[2].Lines);
        Assert.Equal("남은 명성치 1,234,567", ability.FameText);
        // 적용하지 않은 프리셋의 사냥 옵션은 세지 않는다.
        Assert.Null(ability.HuntingText);
    }

    [Theory]
    [InlineData("null"), InlineData("""{"ability_info":[]}""")]
    public void 몇_번이_적용_중인지_몰라도_적용_중인_어빌리티는_보인다(string second)
    {
        var ability = Read(CharacterResource.Ability, $$"""{"preset_no":null,"ability_grade":"유니크","ability_info":{{Lines("메소 획득량 20% 증가")}},"ability_preset_1":null,"ability_preset_2":{{second}},"ability_preset_3":null}""");
        Assert.Equal(["적용 중", "프리셋 1", "프리셋 2", "프리셋 3"], ability.Presets.Select(preset => preset.Title));
        Assert.Equal(("유니크", 1), (ability.Presets[0].Grade, ability.Presets[0].Lines.Count));
        Assert.Equal("", ability.FameText);
        Assert.NotNull(ability.HuntingText);
    }

    [Theory]
    [InlineData("null"), InlineData("""{"ability_info":[]}""")]
    public void 적용_중인_프리셋이_비어_오면_적용_중인_어빌리티로_채운다(string second)
    {
        var ability = Read(CharacterResource.Ability, $$"""{"preset_no":2,"ability_grade":"유니크","ability_info":{{Lines("메소 획득량 20% 증가")}},"ability_preset_1":null,"ability_preset_2":{{second}},"ability_preset_3":null}""");
        Assert.Equal(["프리셋 1", "프리셋 2 적용 중", "프리셋 3"], ability.Presets.Select(preset => preset.Title));
        Assert.Equal(("유니크", 1), (ability.Presets[1].Grade, ability.Presets[1].Lines.Count));
        Assert.Equal("어빌리티 2번 적용 중", new Loadout(null, ability, null).ActiveText);
        Assert.NotNull(ability.HuntingText);
    }

    [Theory]
    [InlineData("공격력 30 증가", "버프 스킬의 지속 시간 50% 증가", null)]
    [InlineData("공격력 30 증가", "메소 획득량 20% 증가", "어빌리티에 메소 획득량이 있어 사냥 세팅일 수 있습니다")]
    [InlineData("아이템 드롭률 20% 증가", "공격력 30 증가", "어빌리티에 아이템 드롭률이 있어 사냥 세팅일 수 있습니다")]
    [InlineData("아이템 드롭률 20% 증가", "메소 획득량 15% 증가", "어빌리티에 메소 획득량과 아이템 드롭률이 있어 사냥 세팅일 수 있습니다")]
    public void 적용_중인_어빌리티에_사냥_옵션이_있으면_알린다(string first, string second, string? expected) =>
        Assert.Equal(expected, AbilityWith(first, second).HuntingText);

    [Fact]
    public void 세트마다_적용_중인_효과와_다음_단계를_읽는다()
    {
        const string Full = """[{"set_count":7,"set_option":"공격력 30"},{"set_count":"5","set_option":"보스 데미지 10%"},{"set_count":3,"set_option":"올스탯 10"}]""";
        var sets = Read(CharacterResource.SetEffect, $$"""
            {"set_effect":[
              {"set_name":"시작 세트","total_set_count":1,"set_effect_info":[],"set_option_full":{{Full}}},
              {"set_name":"가운데 세트","total_set_count":"3","set_effect_info":[{"set_count":3,"set_option":"올스탯 10"}],"set_option_full":{{Full}}},
              {"set_name":"끝난 세트","total_set_count":7,"set_effect_info":[{"set_count":3,"set_option":"올스탯 10"},{"set_count":7,"set_option":null}],"set_option_full":{{Full}}},
              {"set_name":"모르는 세트","total_set_count":null,"set_effect_info":null,"set_option_full":{{Full}}},
              {"set_name":null,"total_set_count":1,"set_effect_info":null,"set_option_full":null}]}
            """).Sets;
        Assert.Equal(
            ["가운데 세트|3개|5세트까지 2개 더|보스 데미지 10%", "끝난 세트|7개||", "시작 세트|1개|3세트까지 2개 더|올스탯 10", "모르는 세트|||"],
            sets.Select(set => $"{set.Name}|{set.CountText}|{set.NextText}|{set.Next?.Option}"));
        Assert.Equal([1, 1, 0, 0], sets.Select(set => set.Active.Count));
        Assert.Equal(("3세트", "올스탯 10"), (sets[0].Active[0].Title, sets[0].Active[0].Option));
    }

    [Theory]
    [InlineData("null"), InlineData("\"\"")]
    public void 효과가_비어_온_단계는_다음_단계로_치지_않는다(string option)
    {
        string Next(string full) => Read(CharacterResource.SetEffect, $$"""{"set_effect":[{"set_name":"가 세트","total_set_count":3,"set_effect_info":[],"set_option_full":[{{full}}]}]}""").Sets[0] is var set ? $"{set.NextText}|{set.Next?.Option}" : "";
        var blank = $$"""{"set_count":4,"set_option":{{option}}}""";
        Assert.Equal("5세트까지 2개 더|공격력 30", Next($$"""{{blank}},{"set_count":5,"set_option":"공격력 30"}"""));
        Assert.Equal("|", Next(blank));
    }

    [Fact]
    public void 목록이_비어_오면_비었다고_본다()
    {
        var loadout = new Loadout(Read(CharacterResource.HyperStat, NoHyperStat), Read(CharacterResource.Ability, NoAbility), Read(CharacterResource.SetEffect, NoSets));
        Assert.False(loadout.HasContent);
        Assert.Empty(loadout.HyperStat!.Rows);
        Assert.Equal((null, null), (loadout.ActiveText, loadout.MissingText));
        Assert.True((loadout with { Ability = AbilityWith("공격력 30 증가") }).HasContent);
        Assert.Empty(Read(CharacterResource.SetEffect, """{"set_effect":null}""").Sets);
    }

    [Fact]
    public void 이름이_아예_없으면_비었다고_하지_않고_형식이_다르다고_본다()
    {
        Fails(CharacterResource.HyperStat, "{}", """{"hyper_stat_preset_1":[],"hyper_stat_preset_2":[]}""", """{"hyper_stat_preset_1":[{"stat_level":1}],"hyper_stat_preset_2":[],"hyper_stat_preset_3":[]}""", """{"hyper_stat_preset_1":[{"stat_type":"STR","stat_increase":"30"}],"hyper_stat_preset_2":[],"hyper_stat_preset_3":[]}""", """{"hyper_stat_preset_1":"-","hyper_stat_preset_2":[],"hyper_stat_preset_3":[]}""");
        Fails(CharacterResource.Ability, "{}", """{"ability_info":[]}""", """{"ability_info":[],"ability_preset_1":{},"ability_preset_2":null,"ability_preset_3":null}""", """{"ability_info":[{"ability_value":true}],"ability_preset_1":null,"ability_preset_2":null,"ability_preset_3":null}""");
        Fails(CharacterResource.SetEffect, "{}", "[]", """{"set_effect":[{"set_name":"가","total_set_count":1,"set_effect_info":[]}]}""", """{"set_effect":[{"total_set_count":1,"set_effect_info":[],"set_option_full":[]}]}""");

        static void Fails<T>(CharacterResource<T> resource, params string[] bodies) =>
            Assert.All(bodies, body => Assert.ThrowsAny<JsonException>(() => Read(resource, body)));
    }

    private static string Body(string resource) => resource switch { "hyper-stat" => NoHyperStat, "ability" => NoAbility, _ => NoSets };

    [Fact]
    public async Task 세팅은_세_건이고_15분_안에는_부르지_않는다()
    {
        var server = new StubTransport(address => (200, Body(address.Resource())));
        var loader = Loader(server, Open());
        Assert.True(await loader.RefreshStaleLoadoutAsync("a", cancellation: Cancellation));
        Assert.False(await loader.RefreshStaleLoadoutAsync("a", DateTimeOffset.UtcNow.AddMinutes(14), Cancellation));
        Assert.Equal(["hyper-stat", "ability", "set-effect"], server.Requests.Select(request => request.Address.Resource()));
        Assert.All(server.Requests, request => Assert.Null(request.Address.Query("date")));
        Assert.True(await loader.RefreshStaleLoadoutAsync("a", DateTimeOffset.UtcNow.AddMinutes(16), Cancellation));
        Assert.Equal(6, server.Requests.Count);
    }

    [Fact]
    public async Task 하나만_실패하면_나머지를_받고_실패한_것의_이름을_안다()
    {
        var store = Open();
        var server = new StubTransport(address => address.Resource() == "ability" ? (400, Stub.Error("OPENAPI00009")) : (200, Body(address.Resource())));
        await Assert.ThrowsAsync<OpenApiException>(() => Loader(server, store).RefreshStaleLoadoutAsync("a", cancellation: Cancellation));
        var loadout = new Loadout(
            (await store.LatestAsync(CharacterResource.HyperStat, "a"))?.Value,
            (await store.LatestAsync(CharacterResource.Ability, "a"))?.Value,
            (await store.LatestAsync(CharacterResource.SetEffect, "a"))?.Value);
        Assert.False(loadout.IsComplete);
        Assert.Equal("받지 못한 자료: 어빌리티", loadout.MissingText);
        Assert.Equal("받지 못한 자료: 하이퍼스탯, 어빌리티, 세트 효과", new Loadout(null, null, null).MissingText);
    }
}
