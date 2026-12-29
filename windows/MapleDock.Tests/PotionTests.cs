using MapleDock.Core.Bosses;
using MapleDock.Core.Models;
using MapleDock.Core.OpenApi;

namespace MapleDock.Tests;

public class PotionTests
{
    private static readonly DamageStats Stats = new(8000, 440, 100);
    private static readonly CombatState Strong = new(285, 95, 1450, 500, 100_000_000) { Damage = Stats };

    [Fact]
    public void 이름은_겹치지_않고_흙도핑은_표에_있다()
    {
        Assert.Equal(Potion.All.Count, Potion.All.Select(potion => potion.Id).Distinct().Count());
        Assert.Equal(3, Potion.Of(Potion.Cheap).Count);
        // 다음 버전에서 없어진 물약이나 두 번 적힌 것은 버린다.
        Assert.Equal(["honor"], Potion.Of(["없는 물약", "honor", "honor"]).Select(potion => potion.Id));
    }

    [Theory]
    // 겹치는 줄 모르던 때에 저장한 것. 나중에 켠 것이 남는다.
    [InlineData("boss-killer,penetration", "penetration")]
    [InlineData("boss-killer,honor,penetration,great-hero", "honor,great-hero")]
    // 없어진 길드의 축복.
    [InlineData("guild,seiram,extreme,red-star", "seiram,extreme,red-star")]
    // 손으로 고친 저장소처럼 자리가 넘친 것.
    [InlineData("red-star,legend,whetstone,vip", "legend,whetstone,vip")]
    public void 저장한_것이_지금_규칙에_맞지_않으면_맞는_것만_남는다(string saved, string expected)
    {
        var ids = saved.Split(',');
        Assert.Equal(expected, string.Join(",", Potion.Of(ids).Select(potion => potion.Id)));
        // 아무거나 한 번 누르면 저장한 것도 맞는 것으로 바뀐다.
        Assert.Equal($"{expected},mvp", string.Join(",", Potion.Toggle(ids, "mvp")));
        Assert.Equal(expected, string.Join(",", Potion.Toggle([.. ids, "mvp"], "mvp")));
    }

    [Theory]
    [InlineData("", "honor", "honor")]
    [InlineData("honor,union", "honor", "union")]
    // 별 물약끼리, 그리고 효과가 같은 별 물약과 비약은 함께 쓸 수 없다.
    [InlineData("red-star", "blue-star", "blue-star")]
    [InlineData("red-star", "boss-killer", "boss-killer")]
    [InlineData("blue-star", "penetration", "penetration")]
    [InlineData("gold-star", "legend", "legend")]
    [InlineData("blue-star", "boss-killer", "blue-star,boss-killer")]
    // 고급 비약은 셋 가운데 하나만 쓴다.
    [InlineData("boss-killer", "penetration", "penetration")]
    [InlineData("penetration", "great-hero", "great-hero")]
    [InlineData("great-hero", "boss-killer", "boss-killer")]
    [InlineData("legend,great-hero", "penetration", "legend,penetration")]
    // VIP 버프와 콜렉터의 영약은 자리를 쓰지 않고 겹치지도 않는다.
    [InlineData("seiram,red-star,great-hero,vip", "collector", "seiram,red-star,great-hero,vip,collector")]
    // 셋째를 켜면 먼저 켠 것이 꺼진다. 자리를 쓰지 않는 것은 남는다.
    [InlineData("red-star,honor,legend", "great-hero", "honor,legend,great-hero")]
    [InlineData("legend,red-star", "whetstone", "red-star,whetstone")]
    // 겹치는 것이 꺼지면 자리가 나므로 더 끄지 않는다.
    [InlineData("legend,red-star", "boss-killer", "legend,boss-killer")]
    public void 켜면_함께_쓸_수_없는_것이_꺼진다(string picked, string id, string expected) =>
        Assert.Equal(expected, string.Join(",", Potion.Toggle(picked.Split(',', StringSplitOptions.RemoveEmptyEntries), id)));

    [Theory]
    // 20 ÷ (100 + 440)
    [InlineData("red-star", 1 + 20 / 540d), InlineData("great-hero", 1 + 10 / 540d), InlineData("whetstone", 1 + 5 / 235d)]
    [InlineData("honor", 1 + 60 * 1.8 / 8000)]
    // 15분만 이어지므로 20분 평균은 늘어난 몫의 4분의 3 이다.
    [InlineData("seiram", 1 + 0.75 * ((1 + 30 * 1.8 / 8000) * (1 + 10 / 180d) * (1 + 10 / 540d) * (1 + 8 / 235d) - 1))]
    // 콜렉터의 영약은 8분, VIP 버프는 한 시간이다.
    [InlineData("collector", 1 + 8 / 20d * (100 * 1.8 / 8000))]
    [InlineData("vip", (1 + 15 * 1.8 / 8000) * (1 + 15 / 540d))]
    // 방어율 무시는 데미지가 아니라 보스마다 따로 셈한다.
    [InlineData("blue-star", 1)]
    [InlineData("", 1)]
    public void 물약_하나의_효과(string id, double expected) => Assert.Equal(expected, Potion.Gain(Potion.Of([id]), Stats, 20), 9);

    [Theory]
    [InlineData("honor", 25d, 1 + 60 * 1.25 / 8000), InlineData("honor", 0d, 1 + 60 / 8000d)]
    [InlineData("seiram", 25d, 1 + 0.75 * ((1 + 30 * 1.25 / 8000) * (1 + 10 / 125d) * (1 + 10 / 540d) * (1 + 8 / 235d) - 1))]
    // 공격력% 는 공마에만 걸린다.
    [InlineData("red-star", 25d, 1 + 20 / 540d)]
    public void 장비에서_읽은_공격력_퍼센트로_셈한다(string id, double percent, double expected) =>
        Assert.Equal(expected, Potion.Gain(Potion.Of([id]), Stats with { AttackPercent = new(percent, false) }, 20), 9);

    [Fact]
    public void 짧은_물약이_끝난_뒤에는_나머지만_남는다()
    {
        var red = Potion.Gain(Potion.Of(["red-star"]), Stats, 15);
        var both = Potion.Gain(Potion.Of(["red-star", "seiram"]), Stats, 15);
        Assert.Equal((15 * both + 5 * red) / 20, Potion.Gain(Potion.Of(["red-star", "seiram"]), Stats, 20), 9);
    }

    [Fact]
    public void 방어율_무시는_남은_방어율에_곱한다()
    {
        Assert.Equal(96, Potion.IgnoreWith(Potion.Of(["blue-star"]), 95), 9);
        Assert.Equal(95, Potion.IgnoreWith(Potion.Of(["honor"]), 95), 9);
    }

    [Fact]
    public void 흙도핑만_켜면_흙도핑과_같고_모두_끄면_노도핑과_같다()
    {
        foreach (var boss in BossTable.Current.Bosses)
        {
            Assert.Equal(BossCut.Make(boss, Strong, DopingKind.Cheap, 20), BossCut.Make(boss, Strong, Potion.Of(Potion.Cheap), 20));
            Assert.Equal(BossCut.Make(boss, Strong, DopingKind.None, 20), BossCut.Make(boss, Strong, [], 20));
        }
    }

    [Fact]
    public void 어느_물약이든_켜면_필요한_전투력이_줄고_다_켜도_풀도핑보다_많다()
    {
        var boss = BossTable.Current.Find("진 힐라", "hard")!;
        var none = BossCut.Make(boss, Strong, [], 20)!;
        Assert.All(Potion.All, potion => Assert.True(BossCut.Make(boss, Strong, [potion], 20)!.Low < none.Low, potion.Name));

        IReadOnlyList<string> most = [.. Potion.All.Where(potion => !potion.TakesSlot).Select(potion => potion.Id), "boss-killer", "blue-star"];
        Assert.True(BossCut.Make(boss, Strong, Potion.Of(most), 20)!.Low > BossCut.Make(boss, Strong, DopingKind.Full, 20)!.Low);
    }

    [Fact]
    public void 직업이_쓰는_공격력이나_마력을_고르고_하나라도_없으면_물약을_고를_수_없다()
    {
        CharacterStat.Stat[] stats =
        [
            new("전투력", "100000000"), new("방어율 무시", "95"), new("아케인포스", "1450"), new("어센틱포스", "500"),
            new("공격력", "1200"), new("마력", "8000"), new("데미지", "60.00"), new("보스 몬스터 데미지", "380.00"), new("크리티컬 데미지", "100.00"),
        ];
        var basic = new CharacterBasic("-", "-", "-", 285, null, null, null, null);
        Assert.Equal(Stats, CombatState.From(basic, new(stats))!.Damage);
        Assert.All(stats[4..], missing => Assert.Null(CombatState.From(basic, new([.. stats.Where(stat => stat != missing)]))!.Damage));
    }

    [Fact]
    public void 장비의_잠재능력과_에디셔널과_소울에서_직업이_쓰는_쪽의_퍼센트만_더한다()
    {
        const string gear = """
            {"item_equipment":[
                {"item_equipment_slot":"무기","item_name":"가","potential_option_grade":"유니크","potential_option_1":"공격력 +5%","potential_option_2":"마력 +7%","potential_option_3":"몬스터 방어율 무시 +30%",
                 "additional_potential_option_grade":"유니크","additional_potential_option_1":"공격력 +4%","additional_potential_option_2":"공격력 +11","additional_potential_option_3":"캐릭터 기준 9레벨 당 공격력 +1",
                 "soul_name":"소울","soul_option":"공격력 +3%","soul_potential_grade":"레어","soul_potential_option_1":"공격력 +2%","soul_potential_option_2":"마력 +1%"},
                {"item_equipment_slot":"모자","item_name":"나","potential_option_grade":"레어","potential_option_1":"보스 몬스터 데미지 +40%","potential_option_2":"공격력 +1%",
                 "additional_potential_option_grade":"레어","additional_potential_option_1":"데미지 +12%","additional_potential_option_2":"올스탯 +6%"},
                {"item_equipment_slot":"상의","item_name":"봉인","potential_option_flag":"true","potential_option_grade":"레어","potential_option_1":"공격력 +50%",
                 "additional_potential_option_flag":"true","additional_potential_option_grade":"레어","additional_potential_option_1":"마력 +50%"}],
             "item_equipment_preset_2":[{"item_equipment_slot":"무기","item_name":"다","potential_option_grade":"레어","potential_option_1":"공격력 +90%"}]}
            """;
        Assert.Equal(new GearAttackPercent(15, false), Read(gear, attack: 5000, magic: 1000));
        Assert.Equal(new GearAttackPercent(8, true), Read(gear, attack: 1000, magic: 5000));

        // 붙은 것이 없으면 0% 이고, 장비가 없거나 비어 왔으면 모르는 것이다.
        Assert.Equal(new GearAttackPercent(0, false), Read("""{"item_equipment":[{"item_equipment_slot":"모자","item_name":"가"}]}""", 5000, 1000));
        Assert.Null(Read("""{"item_equipment":[]}""", 5000, 1000));
        Assert.Null(Read(null, 5000, 1000));

        static GearAttackPercent? Read(string? gear, int attack, int magic)
        {
            var stat = new CharacterStat([new("공격력", $"{attack}"), new("마력", $"{magic}"), new("데미지", "0"), new("보스 몬스터 데미지", "0"), new("크리티컬 데미지", "0")]);
            return DummyState.From(stat, gear is null ? null : Endpoint.Character(CharacterResource.ItemEquipment, "a").Decode(Stub.Utf8(gear))).Damage!.AttackPercent;
        }
    }

    [Fact]
    public void 물약_하나의_숫자는_그것만_켰을_때의_합계와_같다()
    {
        var model = new BossCutModel(BossTable.Current, Strong, "비숍", default, default);
        Assert.All(Potion.All.Where(potion => !potion.OnlyIgnoresDefence), potion =>
        {
            var gain = model.With(Potion.Of(Potion.Cheap)).GainOf(potion)!;
            Assert.True(gain.IsCounted);
            Assert.StartsWith($"내 도핑: 데미지 약 {gain.Text} (20분 평균)", model.With([potion]).PotionText);
        });
        Assert.All(Potion.Of(["blue-star"]).Concat(Potion.Of(["penetration"])), potion => Assert.Equal(new PotionGain("보스마다 다름", false), model.GainOf(potion)));
        Assert.Equal("숫자는 그 물약 하나만 먹었을 때 늘어나는 데미지의 20분 평균입니다. 방무는 보스마다 효과가 달라 보스 칸에만 반영합니다.", model.GainNote);
    }

    /// <summary>출처는 docs/design.md 의 "보스컷"에 물약마다 적어 두었다.</summary>
    [Fact]
    public void 넥슨_공식_글에서_수치를_찾지_못한_물약만_따로_밝힌다()
    {
        var line = Assert.Single(BossCutText.PotionSource.Split(". "), line => line.Contains("넥슨 공식 글에서 수치를 찾지 못해"));
        Assert.Equal(["VIP 버프", "고급 무기 제련"], Potion.All.Select(potion => potion.Name).Where(line.Contains));
        Assert.Contains(line, DummyDoping.PotionSource);
    }

    [Fact]
    public void 보스컷에_쓴_공격력_퍼센트가_어디서_났는지_적는다()
    {
        Assert.Equal("공격력% 80%로 가정", Text(Stats));
        Assert.Equal("장비에서 읽은 공격력% 0%", Text(Stats with { AttackPercent = new(0, false) }));
        Assert.Equal("장비에서 읽은 마력% 45%", Text(Stats with { AttackPercent = new(45, true) }));
        Assert.Null(Text(null));
        Assert.Null(Model(null).GainOf(Potion.All[0]));
        // 가정했을 때만 어떻게 하면 읽는지 알린다.
        Assert.Equal(("장비 탭을 열면 장비에서 읽어 다시 계산합니다.", null, null), (Model(Stats).GearHint, Model(Stats with { AttackPercent = new(0, false) }).GearHint, Model(null).GearHint));

        static BossCutModel Model(DamageStats? stats) => new(BossTable.Current, Strong with { Damage = stats }, "비숍", default, default);
        static string? Text(DamageStats? stats) => Model(stats).AttackPercentText;
    }

    [Fact]
    public void 물약을_고르면_내_도핑으로_적고_스탯을_읽지_못했으면_흙도핑으로_남는다()
    {
        var entry = new SchedulerEntry("진 힐라", null, "hard", "bossWeekly", null, true, null, null, null, false);
        Assert.Equal(["노도핑", "흙도핑"], Rows(Model(Strong)));
        Assert.Equal(["노도핑", "내 도핑"], Rows(Model(Strong).With(Potion.Of(["honor"]))));
        Assert.Equal(["노도핑"], Rows(Model(Strong).With([])));
        Assert.Equal(["노도핑", "흙도핑"], Rows(Model(Strong with { Damage = null }).With(Potion.Of(["honor"]))));
        Assert.Contains("(내 도핑)", Model(Strong).With(Potion.Of(["honor"])).Cell(entry)!.Tip);
        Assert.Equal("내 도핑: 데미지 약 +11.9% (20분 평균)", Model(Strong).With(Potion.Of(Potion.Cheap)).PotionText);

        // 방무만 올리는 물약뿐이면 합계가 없다. VIP 버프는 보공과 공마도 올린다.
        const string ignored = "방무는 보스마다 효과가 달라 보스 칸에만 반영합니다";
        Assert.Equal($"내 도핑: {ignored}", Model(Strong).With(Potion.Of(["blue-star"])).PotionText);
        Assert.Matches($@"^내 도핑: 데미지 약 \+\d\.\d% \(20분 평균\) · {ignored}$", Model(Strong).With(Potion.Of(["vip", "penetration"])).PotionText);

        IEnumerable<string> Rows(BossCutModel model) => model.Cell(entry)!.Rows.Select(row => row.Doping);
        static BossCutModel Model(CombatState state) => new(BossTable.Current, state, "비숍", default, default);
    }
}
