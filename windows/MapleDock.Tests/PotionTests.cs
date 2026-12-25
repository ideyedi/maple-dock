using MapleDock.Core.Bosses;
using MapleDock.Core.Models;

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
    [InlineData("", "honor", "honor")]
    [InlineData("honor,union", "honor", "union")]
    // 별 물약끼리, 그리고 효과가 같은 별 물약과 비약은 함께 쓸 수 없다.
    [InlineData("red-star", "blue-star", "blue-star")]
    [InlineData("red-star", "boss-killer", "boss-killer")]
    [InlineData("blue-star", "penetration", "penetration")]
    [InlineData("gold-star", "legend", "legend")]
    [InlineData("blue-star", "boss-killer", "blue-star,boss-killer")]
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
    // 방어율 무시는 데미지가 아니라 보스마다 따로 셈한다.
    [InlineData("blue-star", 1)]
    [InlineData("", 1)]
    public void 물약_하나의_효과(string id, double expected) => Assert.Equal(expected, Potion.Gain(Potion.Of([id]), Stats, 20), 9);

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
    public void 물약을_고르면_내_도핑으로_적고_스탯을_읽지_못했으면_흙도핑으로_남는다()
    {
        var entry = new SchedulerEntry("진 힐라", null, "hard", "bossWeekly", null, true, null, null, null, false);
        Assert.Equal(["노도핑", "흙도핑"], Rows(Model(Strong)));
        Assert.Equal(["노도핑", "내 도핑"], Rows(Model(Strong).With(Potion.Of(["honor"]))));
        Assert.Equal(["노도핑"], Rows(Model(Strong).With([])));
        Assert.Equal(["노도핑", "흙도핑"], Rows(Model(Strong with { Damage = null }).With(Potion.Of(["honor"]))));
        Assert.Contains("(명예의 영약)", Model(Strong).With(Potion.Of(["honor"])).Cell(entry)!.Tip);
        Assert.Equal("내 도핑: 데미지 약 +11.9% (20분 평균)", Model(Strong).With(Potion.Of(Potion.Cheap)).PotionText);

        IEnumerable<string> Rows(BossCutModel model) => model.Cell(entry)!.Rows.Select(row => row.Doping);
        static BossCutModel Model(CombatState state) => new(BossTable.Current, state, "비숍", default, default);
    }
}
