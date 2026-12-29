using System.Diagnostics;
using System.Text.Json;
using MapleDock.Core.Models;
using MapleDock.Core.OpenApi;
using MapleDock.Core.Storage;

namespace MapleDock.Tests;

public class UnionTests : StoreTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 25, 5, 3, 0, TimeSpan.Zero);
    private static readonly GameDate Today = GameDate.Containing(DateTimeOffset.UtcNow);

    private static T Read<T>(CharacterResource<T> resource, string body) => Endpoint.Character(resource, "a").Decode(Stub.Utf8(body));

    private static UnionPart<T> Part<T>(CharacterResource<T> resource, string body, int minutes = 0) => new(Read(resource, body), At.AddMinutes(minutes));

    /// <summary>"프리셋 1 적용 중: STR 증가=75, 공격력 증가=-"처럼.</summary>
    private static IEnumerable<string> Lines(UnionPresets presets) =>
        presets.Shown.Select(preset => $"{preset.Title}: {string.Join(", ", preset.Effects.Select(effect => $"{effect.Name}={effect.Value}"))}");

    [Theory]
    [InlineData("""{"union_level":8500,"union_grade":"그랜드 마스터 유니온 2"}""", "레벨 8,500 · 그랜드 마스터 유니온 2")]
    [InlineData("""{"union_level":"500","union_grade":null}""", "레벨 500")]
    [InlineData("""{"union_level":null,"union_grade":"시험 등급"}""", "시험 등급")]
    // 비어 온 것을 레벨 0 으로 적지 않는다.
    [InlineData("""{"union_level":null,"union_grade":null,"union_artifact_point":null}""", "응답에 유니온 레벨과 등급이 없습니다")]
    public void 레벨과_등급은_아는_것만_적는다(string body, string expected) => Assert.Equal(expected, Read(CharacterResource.Union, body).Text);

    [Fact]
    public void 유니온_스탯은_모든_프리셋이_같은_이름을_같은_차례로_둔다()
    {
        var raider = Read(CharacterResource.UnionRaider, """
            {"use_preset_no":"2","union_state_stat":["공격력 20 증가","STR 75 증가"],"union_raider_stat":["STR 100 증가",null,"","적 공격마다 70%의 확률로 순수 HP의 8% 회복"],
             "union_state_stat_preset":[
               {"preset_no":1,"union_state_stat":["STR 80 증가","크리티컬 데미지 20.00% 증가"]},
               {"preset_no":2,"union_state_stat":["STR 75 증가","공격력 20 증가"]},
               {"preset_no":3,"union_state_stat":[]},{"preset_no":10,"union_state_stat":null},null],
             "union_occupied_stat":["옛 점령 효과 5% 증가"],"union_raider_preset_1":{"union_occupied_stat":["옛 점령 효과 5% 증가"]},"모르는 키":{"가":[1]} }
            """);
        Assert.Equal(
            ["프리셋 1: STR 증가=80, 크리티컬 데미지 증가=20.00%, 공격력 증가=-", "프리셋 2 적용 중: STR 증가=75, 크리티컬 데미지 증가=-, 공격력 증가=20"],
            Lines(raider.Stats));
        Assert.Equal([false, false, true], raider.Stats.Shown[0].Effects.Select(effect => effect.IsMissing));
        Assert.Equal("비어 온 프리셋: 3번, 10번", raider.Stats.EmptyText);
        Assert.Equal(["STR 100 증가", "적 공격마다 70%의 확률로 순수 HP의 8% 회복"], raider.Members);
    }

    [Theory]
    // 번호를 모르거나, 그 번호의 프리셋과 적용 중인 효과가 다르면 번호를 믿지 않는다.
    [InlineData("null", "STR 5 증가"), InlineData("7", "STR 5 증가"), InlineData("\"없음\"", "STR 5 증가"), InlineData("1", "STR 6 증가")]
    public void 몇_번이_적용_중인지_모르면_적용_중인_것을_앞에_따로_둔다(string number, string applied)
    {
        var raider = Read(CharacterResource.UnionRaider, $$"""
            {"use_preset_no":{{number}},"union_state_stat":["{{applied}}"],"union_raider_stat":[],"union_state_stat_preset":[{"preset_no":1,"union_state_stat":["STR 5 증가"]},{"union_state_stat":["DEX 1 증가"]}]}
            """);
        Assert.Equal(["적용 중", "프리셋 1", "번호를 모르는 프리셋"], raider.Stats.Shown.Select(preset => preset.Title));
        Assert.Equal([true, false, false], raider.Stats.Shown.Select(preset => preset.IsActive));
    }

    [Theory]
    [InlineData("보스 몬스터 공격 시 데미지 40% 증가", "보스 몬스터 공격 시 데미지 증가", "40%")]
    [InlineData("최대 HP +10,000", "최대 HP", "+10,000")]
    // 수치가 여럿이면 온 차례대로 적는다.
    [InlineData("올스탯 20, 최대 HP/MP 1,000 증가", "올스탯, 최대 HP/MP 증가", "20, 1,000")]
    [InlineData("올스탯 20, 최대 HP 증가", "올스탯, 최대 HP 증가", "20")]
    // 수치가 없거나 글자에 붙어 있으면 온 그대로 둔다.
    [InlineData("시험 효과", "시험 효과", "있음")]
    [InlineData("5초마다 회복", "5초마다 회복", "있음")]
    [InlineData("5초마다 HP 100 회복", "5초마다 HP 100 회복", "있음")]
    [InlineData("시험 1,00 증가", "시험 1,00 증가", "있음")]
    [InlineData("75", "75", "있음")]
    [InlineData("75, 80", "75, 80", "있음")]
    public void 읽지_못한_효과는_버리지_않고_온_그대로_보인다(string text, string name, string value)
    {
        var raider = Read(CharacterResource.UnionRaider, $$"""{"union_state_stat":["{{text}}"],"union_raider_stat":[]}""");
        Assert.Equal(new UnionEffect(name, value), Assert.Single(Assert.Single(raider.Stats.Shown).Effects));
    }

    [Fact]
    public void 공백이_길어도_금방_읽는다()
    {
        var body = JsonSerializer.Serialize(new { union_state_stat = new[] { $"STR{new string(' ', 300_000)}증가" }, union_raider_stat = Array.Empty<string>() });
        var clock = Stopwatch.StartNew();
        Assert.Single(Read(CharacterResource.UnionRaider, body).Stats.Shown);
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(5), $"{clock.Elapsed}");
    }

    [Fact]
    public void 한_프리셋에_같은_효과가_둘이면_더하지_않고_나란히_적는다()
    {
        var raider = Read(CharacterResource.UnionRaider, """{"union_state_stat":["방어율 무시 20% 증가","방어율 무시 10% 증가"],"union_raider_stat":[]}""");
        Assert.Equal(["적용 중: 방어율 무시 증가=20% · 10%"], Lines(raider.Stats));
    }

    [Fact]
    public void 아티팩트_효과는_레벨과_함께_견준다()
    {
        var artifact = Read(CharacterResource.UnionArtifact, """
            {"use_preset_no":1,"union_artifact_remain_ap":9,"union_artifact_crystal":[{"name":"시험 크리스탈","validity_flag":null,"date_expire":null}],
             "union_artifact_effect":[{"name":"올스탯 150 증가","level":10},{"name":"시험 효과","level":null}],
             "union_artifact_preset_1":{"union_artifact_effect":[{"name":"올스탯 150 증가","level":"10"},{"name":"시험 효과"}],"union_artifact_remain_ap":3},
             "union_artifact_preset_2":{"union_artifact_effect":[{"name":"올스탯 75 증가","level":5},{"name":null,"level":1}],"union_artifact_remain_ap":7},
             "union_artifact_preset_3":null}
            """);
        Assert.Equal(["프리셋 1 적용 중: 올스탯 증가=150 · Lv.10, 시험 효과=있음", "프리셋 2: 올스탯 증가=75 · Lv.5, 시험 효과=-"], Lines(artifact.Effects));
        // 바깥의 값이 아니라 적용 중인 프리셋의 것이다.
        Assert.Equal((3, "아티팩트 AP 3 남음", true), (artifact.RemainingAp, artifact.RemainingText, artifact.HasRemaining));
    }

    [Fact]
    public void 수치가_둘인_효과도_레벨이_다르면_같은_줄에서_견준다()
    {
        var artifact = Read(CharacterResource.UnionArtifact, """
            {"use_preset_no":1,"union_artifact_effect":[],
             "union_artifact_preset_1":{"union_artifact_effect":[{"name":"올스탯 150, 최대 HP/MP 7500 증가","level":10},{"name":"공격력 30, 마력 30 증가","level":10}]},
             "union_artifact_preset_2":{"union_artifact_effect":[{"name":"공격력 15, 마력 15 증가","level":5},{"name":"올스탯 75, 최대 HP/MP 3750 증가","level":5}]} }
            """);
        Assert.Equal(
            ["프리셋 1 적용 중: 올스탯, 최대 HP/MP 증가=150, 7500 · Lv.10, 공격력, 마력 증가=30, 30 · Lv.10", "프리셋 2: 올스탯, 최대 HP/MP 증가=75, 3750 · Lv.5, 공격력, 마력 증가=15, 15 · Lv.5"],
            Lines(artifact.Effects));
    }

    [Fact]
    public void 적용_중인_프리셋이_비어_와도_몇_번인지_적는다()
    {
        var artifact = Read(CharacterResource.UnionArtifact, """
            {"use_preset_no":3,"union_artifact_effect":[],"union_artifact_preset_1":{"union_artifact_effect":[{"name":"올스탯 15 증가","level":1}]},
             "union_artifact_preset_2":{"union_artifact_effect":[]},"union_artifact_preset_3":{"union_artifact_effect":[],"union_artifact_remain_ap":12} }
            """);
        Assert.Equal(["프리셋 1"], artifact.Effects.Shown.Select(preset => preset.Title));
        Assert.Equal(("비어 온 프리셋: 2번, 3번(적용 중)", 12), (artifact.Effects.EmptyText, artifact.RemainingAp));
    }

    [Theory]
    // 적용 중인 효과가 그 번호의 프리셋과 다르면 AP 도 바깥의 것을 쓴다.
    [InlineData(5, 0), InlineData(1, 7)]
    public void 효과에서_믿지_않은_번호는_AP_에서도_믿지_않는다(int applied, int expected)
    {
        var artifact = Read(CharacterResource.UnionArtifact, $$"""
            {"use_preset_no":1,"union_artifact_effect":[{"name":"데미지 {{applied}}.00% 증가","level":{{applied}}}],"union_artifact_remain_ap":0,
             "union_artifact_preset_1":{"union_artifact_effect":[{"name":"데미지 1.00% 증가","level":1}],"union_artifact_remain_ap":7} }
            """);
        Assert.Equal(expected, artifact.RemainingAp);
    }

    [Theory]
    [InlineData(""","union_artifact_remain_ap":1""", "아티팩트 AP 1 남음", true)]
    [InlineData(""","union_artifact_remain_ap":"1200" """, "아티팩트 AP 1,200 남음", true)]
    [InlineData(""","union_artifact_remain_ap":0""", null, false)]
    [InlineData(""","union_artifact_remain_ap":null""", "남은 아티팩트 AP는 응답에 없습니다", false)]
    [InlineData("", "남은 아티팩트 AP는 응답에 없습니다", false)]
    public void 남은_AP_는_0_과_모르는_것을_가린다(string field, string? expected, bool hasRemaining)
    {
        // 적용 중인 프리셋에 값이 없으면 바깥의 값을 쓰고, 다른 프리셋의 것은 쓰지 않는다.
        var artifact = Read(CharacterResource.UnionArtifact, $$"""
            {"use_preset_no":1,"union_artifact_effect":[]{{field}},"union_artifact_preset_1":{"union_artifact_effect":[],"union_artifact_remain_ap":null},
             "union_artifact_preset_2":{"union_artifact_effect":[],"union_artifact_remain_ap":5} }
            """);
        Assert.Equal((expected, hasRemaining), (artifact.RemainingText, artifact.HasRemaining));
    }

    [Fact]
    public void 챔피언_휘장은_합계만_온_그대로_보인다()
    {
        var champion = Read(CharacterResource.UnionChampion, """
            {"union_champion":[{"champion_name":"시험","champion_badge_info":[{"stat":"올스탯 20 증가"}]}],"champion_badge_total_info":[{"stat":"올스탯 40, 최대 HP/MP 2000 증가"},{"stat":null},null]}
            """);
        Assert.Equal(["올스탯 40, 최대 HP/MP 2000 증가"], champion.Badges);
    }

    [Fact]
    public void 비어_오면_없다고_적고_이름이_아예_없으면_형식이_다른_것으로_본다()
    {
        Assert.True(CharacterResource.UnionRaider.IsEmpty(Read(CharacterResource.UnionRaider, """{"union_state_stat":null,"union_raider_stat":null,"union_state_stat_preset":null}""")));
        Assert.True(CharacterResource.UnionArtifact.IsEmpty(Read(CharacterResource.UnionArtifact, """{"union_artifact_effect":null}""")));
        Assert.True(CharacterResource.UnionChampion.IsEmpty(Read(CharacterResource.UnionChampion, """{"champion_badge_total_info":[]}""")));
        Assert.Throws<JsonException>(() => Read(CharacterResource.Union, "{}"));
        Assert.Throws<JsonException>(() => Read(CharacterResource.UnionRaider, "{}"));
        Assert.Throws<JsonException>(() => Read(CharacterResource.UnionRaider, """{"union_state_stat":[{"stat":"가"}],"union_raider_stat":[]}"""));
        Assert.Throws<JsonException>(() => Read(CharacterResource.UnionArtifact, "[]"));
        Assert.Throws<JsonException>(() => Read(CharacterResource.UnionChampion, """{"champion_badge_total_info":"-"}"""));
    }

    [Fact]
    public void 받지_못한_것과_전에_받은_것을_적는다()
    {
        Assert.Equal((false, null, null, null), Texts(new UnionCheck(null, null, null, null)));
        var level = Part(CharacterResource.Union, """{"union_level":1,"union_grade":null}""");
        Assert.Equal((true, "12월 25일 14:03 조회", "받지 못한 자료: 유니온 공격대, 유니온 아티팩트, 유니온 챔피언", null), Texts(new UnionCheck(level, null, null, null)));

        // 15분이 안 된 것은 다시 부르지 않으므로 함께 받은 것으로 본다.
        var check = new UnionCheck(
            level,
            Part(CharacterResource.UnionRaider, """{"union_state_stat":[],"union_raider_stat":[]}""", -14),
            Part(CharacterResource.UnionArtifact, """{"union_artifact_effect":[]}""", -60 * 24),
            Part(CharacterResource.UnionChampion, """{"champion_badge_total_info":[]}"""));
        Assert.Equal((true, "12월 25일 14:03 조회", null, "전에 받은 자료: 유니온 아티팩트(12월 24일 14:03)"), Texts(check));

        static (bool, string?, string?, string?) Texts(UnionCheck check) => (check.HasContent, check.FetchedText, check.MissingText, check.OlderText);
    }

    [Fact]
    public async Task 하루_한_번_갱신은_유니온을_부르지_않고_30일이_지나면_지운다()
    {
        var store = Open();
        await store.SaveCharacterAsync(new SavedCharacter("a", "a", "-", "-", 1, CharacterOrigin.Manual));
        await Save(CharacterResource.Union, """{"union_level":1,"union_grade":null}""", 29);
        await Save(CharacterResource.UnionRaider, """{"union_state_stat":[],"union_raider_stat":[]}""", 30);
        await Save(CharacterResource.UnionArtifact, """{"union_artifact_effect":[]}""", 1);
        await Save(CharacterResource.UnionChampion, """{"champion_badge_total_info":[]}""", 40);
        await Save(CharacterResource.SymbolEquipment, "{}", 40);
        // 읽어 둔 것도 함께 지워진다.
        Assert.NotNull(await store.LatestAsync(CharacterResource.UnionChampion, "a"));

        var server = new StubTransport(200, """{"symbol":[]}""");
        await Loader(server, store).RefreshOutdatedAsync(today: Today, cancellation: Cancellation);
        Assert.Equal(["symbol-equipment"], server.Requests.Select(request => request.Address.Resource()));
        Assert.NotNull(await store.LatestAsync(CharacterResource.Union, "a"));
        Assert.Null(await store.LatestAsync(CharacterResource.UnionRaider, "a"));
        Assert.NotNull(await store.LatestAsync(CharacterResource.UnionArtifact, "a"));
        Assert.Null(await store.LatestAsync(CharacterResource.UnionChampion, "a"));

        Task Save<T>(CharacterResource<T> resource, string body, int daysAgo) => store.SaveLatestAsync(Stub.Utf8(body), resource, "a", Today.AddDays(1 - daysAgo).Start.AddSeconds(-1));
    }
}
