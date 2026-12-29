using MapleDock.Core.Bosses;
using MapleDock.Core.Models;
using MapleDock.Core.OpenApi;

namespace MapleDock.Tests;

public sealed class DpsLineTests
{
    private static readonly GameDate Day = Stub.Day("2026-12-28");
    private static readonly CharacterStat Stat = Endpoint.Character(CharacterResource.Stat, "x").Decode(Stub.Fixture("stat"));
    private static readonly CharacterStat NoPower = new([.. Stat.Stats.Where(stat => stat.Name != "전투력")]);

    /// <summary>공격력 +10% 잠재 하나뿐인 장비.</summary>
    private static readonly ItemEquipment Gear = Endpoint.Character(CharacterResource.ItemEquipment, "x").Decode(Stub.Utf8(
        """{"item_equipment":[{"item_equipment_slot":"모자","item_name":"가","potential_option_grade":"레어","potential_option_1":"공격력 +10%"}]}"""));

    private static DummyDamage Record(long? power, GearAttackPercent? percent = null) =>
        new(12_000_000_000_000, 120, new DummyState(power, 90, new DamageStats(1_500, 250, 40, percent)));

    private static DpsLine Measured(DummyDamage record, CharacterStat? stat = null, ItemEquipment? gear = null, GameDate? today = null) =>
        DpsLine.Measured(record, Day, stat ?? Stat, gear, Potion.Of(["great-hero"]), today ?? Day);

    [Fact]
    public void 기록이_없으면_실전_예상_DPS_다() =>
        Assert.Equal(new DpsLine("실전 예상 DPS 약 130억~170억", BossCutText.Dps, "허수딜 적기"), DpsLine.Expected(12_345_678));

    [Theory]
    [InlineData(null), InlineData(0L), InlineData(10L)]
    public void 전투력이_없거나_터무니없으면_줄이_없다(long? power) => Assert.Null(DpsLine.Expected(power));

    [Fact]
    public void 기록이_있으면_내_허수딜과_도핑한_값이다()
    {
        Assert.Equal(new DpsLine(
            "내 허수딜 1,000억 · 12월 28일 측정",
            $"{DummyDamageModel.Explanation}\n도핑 적용 1,029억 (노도핑보다 +2.9%)\n공격력% 80%로 가정\n실전 예상 DPS 약 130억~170억 (혼자 잡은 기록에 맞춘 어림값)",
            "허수딜 고치기"), Measured(Record(12_345_678)));
        Assert.Equal("내 허수딜 1,000억 · 2026년 12월 28일 측정", Measured(Record(12_345_678), today: Stub.Day("2027-01-01")).Text);
    }

    [Fact]
    public void 잰_뒤_전투력이_달라지면_지금에_맞추고_모르면_잰_값_그대로다()
    {
        var grown = Measured(Record(10_000_000));
        Assert.StartsWith("내 허수딜 1,278억 · ", grown.Text);
        Assert.Contains("\n잰 값은 1,000억이고, ", grown.Help);

        var unknown = Measured(Record(null));
        Assert.StartsWith("내 허수딜 1,000억 · ", unknown.Text);
        Assert.Contains("\n잴 때의 전투력을 몰라 ", unknown.Help);
    }

    [Fact]
    public void 공격력_퍼센트는_장비_기록_가정_차례로_쓴다()
    {
        var saved = Record(12_345_678, new GearAttackPercent(30, true));
        Assert.Contains("\n장비에서 읽은 공격력% 10%\n", Measured(saved, gear: Gear).Help);
        Assert.Contains("\n장비에서 읽은 마력% 30%\n", Measured(saved).Help);
        Assert.Contains("\n공격력% 80%로 가정\n", Measured(Record(12_345_678)).Help);
    }

    [Fact]
    public void 지금_전투력을_못_읽어도_잰_값은_나온다()
    {
        var line = Measured(Record(10_000_000), NoPower);
        Assert.StartsWith("내 허수딜 1,000억 · ", line.Text);
        Assert.DoesNotContain("전투력", line.Help);
        Assert.DoesNotContain("실전 예상 DPS", line.Help);
    }
}
