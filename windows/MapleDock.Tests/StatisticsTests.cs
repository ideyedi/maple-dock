using MapleDock.App.Growth;
using MapleDock.App.Shared;
using MapleDock.Core.Models;
using MapleDock.Core.OpenApi;
using MapleDock.Core.Storage;

namespace MapleDock.Tests;

public class StatisticsTests
{
    private static readonly GameDate First = Stub.Day("2026-12-01");

    private static DailyRecord Record(int offset, double? height) => new(
        First.AddDays(offset), (int?)height, (height - Math.Floor(height ?? 0)) * 100, null, null);

    [Fact]
    public void 레벨이_오른_날도_이어서_센다() => Assert.Equal(
        [new DailyGrowth(First.AddDays(1), 0.5, null)], DailyGrowth.From([Record(0, 270.75), Record(1, 271.25)]));

    [Fact]
    public void 빈_날과_빈_값은_뺀다() => Assert.Equal(
        [First.AddDays(5)],
        DailyGrowth.From([Record(0, 248), Record(2, 249), Record(3, null), Record(4, 250), Record(5, 250.5)]).Select(day => day.Date));

    [Fact]
    public void 기간_합계에는_빠진_날의_몫도_들어간다()
    {
        List<DailyRecord> records = [Record(0, 265.125), Record(1, 265.25), Record(5, 266.5), Record(6, 266.75)];
        Assert.Equal("Lv.265 12.5% → Lv.266 75.0%", GrowthText.Level(records));
        Assert.Equal("하루 평균 +18.8%, 최고 +25.0% (기간 합계 +162.5%)", GrowthText.Daily(records, DailyGrowth.From(records)));
        // 첫날의 성장량은 기간 밖의 전날부터 센 것이라 합계에도 넣는다.
        Assert.Equal("하루 평균 +18.8%, 최고 +25.0% (기간 합계 +162.5%)", GrowthText.Daily(records[1..], DailyGrowth.From(records)));
        Assert.Equal("", GrowthText.Daily(records[..1], []));
    }

    [Fact]
    public void 경험치가_줄면_빼기로_적고_레벨이_오르기_전에는_100으로_적지_않는다()
    {
        List<DailyRecord> records = [Record(0, 259.5), Record(1, 259.375), Record(2, 259.375)];
        Assert.Equal("하루 평균 -6.3%, 최고 +0.0% (기간 합계 -12.5%)", GrowthText.Daily(records, DailyGrowth.From(records)));
        Assert.Equal("Lv.259 99.9% → Lv.259 99.9%", GrowthText.Level([new(First, 259, 99.96, null, null)]));
        Assert.Equal(("100.0", "43.8", "0.0"), (GameDateText.ExperienceRate(100), GameDateText.ExperienceRate(43.75), GameDateText.ExperienceRate(0)));
    }

    [Fact]
    public void 평균은_최근_7일만_본다()
    {
        // 첫날에 10, 그 뒤로 하루 1씩 오른다.
        var growth = DailyGrowth.From([Record(0, 200), .. Enumerable.Range(1, 9).Select(day => Record(day, 209 + day))]);
        Assert.Null(growth[2].WeeklyAverage);
        Assert.Equal(13.0 / 4, growth[3].WeeklyAverage);
        Assert.Equal(16.0 / 7, growth[6].WeeklyAverage);
        Assert.Equal(1, growth[7].WeeklyAverage);
    }

    [Fact]
    public void 장비를_구간과_등급으로_센다()
    {
        static string Text(string? grade) => grade is null ? "null" : $"\"{grade}\"";
        static EquippedItem Item(int star, string? potential, string? additional) => JsonReading.Parse(Stub.Utf8($$"""
            {"item_equipment_slot":"무기","item_equipment_part":"검","item_name":"검","starforce":"{{star}}",
             "potential_option_grade":{{Text(potential)}},"additional_potential_option_grade":{{Text(additional)}}}
            """), EquippedItem.Read);
        var statistics = EquipmentStatistics.From(
            [Item(22, "레전드리", "에픽"), Item(17, "레전드리", null), Item(18, "유니크", "에픽"), Item(0, null, null)]);
        Assert.Equal(57, statistics.TotalStarforce);
        Assert.Equal([1, 1, 1, 0, 0], statistics.Starforce.Select(range => range.Count));
        Assert.Equal([2, 1, 0, 0], statistics.Grades.Select(grade => grade.Potential));
        Assert.Equal([0, 0, 2, 0], statistics.Grades.Select(grade => grade.AdditionalPotential));
    }

    /// <summary>합계에 드는 줄. 순서대로 잠재능력 셋, 에디셔널 셋, 소울.</summary>
    [Theory]
    [InlineData("나이트로드", "LUK +12%|올스탯 +9%|DEX +9%|LUK +5%|공격력 +4%|마력 +3%|공격력 +3%", "LUK +17% 올스탯 +9% 공격력 +7%")]
    [InlineData("아크메이지(불, 독)", "INT +12%|마력 +9%|공격력 +9%||||", "INT +12% 마력 +9%")]
    [InlineData("제논", "STR +12%|DEX +9%|INT +9%|LUK +4%||마력 +3%|", "STR +12% DEX +9% LUK +4%")]
    [InlineData("데몬 어벤져", "최대 HP +12%|STR +9%|최대 MP +9%||||", "최대 HP +12%")]
    [InlineData(null, "STR +12%|INT +9%|마력 +9%|공격력 +3%|||", "STR +12% INT +9% 공격력 +3% 마력 +9%")]
    [InlineData("비숍", "보스 몬스터 데미지 +40%|몬스터 방어율 무시 +30%|몬스터 방어율 무시 +40%|데미지 +12%|||보스 몬스터 공격 시 데미지 +7%", "보스 데미지 +47% 데미지 +12% 방어율 무시 +58%")]
    [InlineData("비숍", "크리티컬 데미지 +8%|아이템 드롭률 +20%|메소 획득량 +20%|모든 스킬의 재사용 대기시간 -2초(10초 이하는 10%감소, 5초 미만으로 감소 불가)|스킬 재사용 대기시간 -1초||", "크리티컬 데미지 +8% 재사용 대기시간 -3초 드롭률 +20% 메소 획득량 +20%")]
    // 세지 않는 줄은 읽지 못한 줄이 아니다.
    [InlineData("비숍", "INT +18|캐릭터 기준 9레벨 당 INT +1|이동속도 +8|피격 시 5% 확률로 데미지의 20% 무시|최대 MP +12%|크리티컬 확률 +12%|공격 시 15% 확률로 120의 HP 회복", "")]
    [InlineData("비숍", "INT +12% 증가|보스 몬스터 데미지 : +40%|모든 스킬의 재사용 대기시간 2초 감소||||", "!읽지 못한 줄 3개는 빠졌습니다.")]
    public void 잠재능력의_합계는_줄_전체를_읽은_것만_더한다(string? job, string lines, string expected)
    {
        var totals = PotentialTotals.From(Gear(job, 1, Item("무기", lines)), 1);
        Assert.Equal(expected, string.Join(" ", totals.Rows.Select(total => $"{total.Label} {total.ValueText}{total.DeltaText}")) + (totals.MissedText is { } missed ? $"!{missed}" : ""));
        Assert.Equal(expected.Length > 0, totals.HasAny);
    }

    [Fact]
    public void 잠재능력의_합계는_적용_중인_프리셋과_견주고_봉인된_것을_뺀다()
    {
        var gear = Gear("비숍", 1,
            Item("무기", "INT +12%|마력 +9%|몬스터 방어율 무시 +30%|스킬 재사용 대기시간 -1초|||"),
            Item("무기", "INT +9%|INT +9%|몬스터 방어율 무시 +30%|스킬 재사용 대기시간 -2초|||") + "," + Item("모자", "INT +50%|||INT +7%|||", ",\"potential_option_flag\":\"true\""));
        Assert.Equal(["INT +12%", "마력 +9%", "방어율 무시 +30%", "재사용 대기시간 -1초"], Shown(gear, 1));
        // 적용 중인 것에만 있는 것은 0 이라도 차이를 적는다. 재사용 대기시간은 줄어야 좋다.
        Assert.Equal(["INT +25%(+13%) 좋음", "마력 +0%(-9%)", "방어율 무시 +30%", "재사용 대기시간 -2초(-1초) 좋음"], Shown(gear, 2));
        // 적용 중인 프리셋을 모르면 견주지 않는다.
        Assert.Equal(["INT +25%", "방어율 무시 +30%", "재사용 대기시간 -2초"], Shown(Gear("비숍", null, "", Item("무기", "INT +9%|INT +9%|몬스터 방어율 무시 +30%|스킬 재사용 대기시간 -2초|INT +7%||")), 2));

        static IEnumerable<string> Shown(ItemEquipment gear, int preset) =>
            PotentialTotals.From(gear, preset).Rows.Select(total => $"{total.Label} {total.ValueText}{total.DeltaText}{(total.IsGain ? " 좋음" : "")}");
    }

    private static ItemEquipment Gear(string? job, int? active, params string[] presets) => Endpoint.Character(CharacterResource.ItemEquipment, "x").Decode(Stub.Utf8(
        $$"""{"preset_no":{{active?.ToString() ?? "null"}},"character_class":{{(job is null ? "null" : $"\"{job}\"")}},"item_equipment":[],{{string.Join(",", presets.Select((items, n) => $"\"item_equipment_preset_{n + 1}\":[{items}]"))}}}"""));

    private static string Item(string slot, string lines, string fields = "")
    {
        var texts = lines.Split('|').Select(line => line.Length > 0 ? $"\"{line}\"" : "null").ToArray();
        return $$"""
            {"item_equipment_slot":"{{slot}}","item_name":"{{slot}}","potential_option_grade":"레전드리","potential_option_1":{{texts[0]}},"potential_option_2":{{texts[1]}},"potential_option_3":{{texts[2]}},
             "additional_potential_option_grade":"유니크","additional_potential_option_1":{{texts[3]}},"additional_potential_option_2":{{texts[4]}},"additional_potential_option_3":{{texts[5]}},"soul_option":{{texts[6]}}{{fields}} }
            """;
    }

    /// <summary>게임은 남은 방어율에 차례로 곱한다.</summary>
    [Fact]
    public void 방어율_무시는_더하지_않고_곱해서_견준다()
    {
        static EquippedItem Item(int ignore) => JsonReading.Parse(Stub.Utf8($$"""
            {"item_equipment_slot":"무기","item_equipment_part":"검","item_name":"검","item_total_option":{"ignore_monster_armor":"{{ignore}}","boss_damage":"30"} }
            """), EquippedItem.Read);
        static string Shown(int[] items, int[]? comparingWith = null) => string.Join(" ", EquipmentStatistics
            .From([.. items.Select(Item)], comparingWith is null ? null : [.. comparingWith.Select(Item)])
            .OptionTotals.Select(total => $"{total.Label} {total.ValueText}{total.DeltaText}"));
        Assert.Equal("보스 데미지 +120% 방어율 무시 +38.6%", Shown([20, 15, 5, 5]));
        Assert.Equal("보스 데미지 +60%(-60%) 방어율 무시 +32%(-6.6%)", Shown([20, 15], [20, 15, 5, 5]));
        Assert.Equal("보스 데미지 +60%(+30%) 방어율 무시 +32%(+12%)", Shown([20, 15], [20]));
        Assert.Equal("방어율 무시 +100%", Shown([150, 10]).Split("% ", 2)[1]);
        Assert.Equal("보스 데미지 +0%(-30%) 방어율 무시 +0%(-20%)", Shown([], [20]));
    }

    [Fact]
    public void 전투력은_프리셋마다_나눈다()
    {
        (int? Preset, long? Power)[] days = [(2, 500), (1, 1000), (null, 9999), (1, null), (2, 450), (1, 1200), (1, 1100)];
        List<DailyRecord> records = [.. days.Select((day, index) => new DailyRecord(First.AddDays(index), 260, 0, day.Power, day.Preset))];

        var powers = PresetPower.From(records);
        Assert.Equal([1, 2], powers.Select(power => power.Preset));
        Assert.Equal((1000, 1100, 1200), (powers[0].First, powers[0].Last, powers[0].Highest));
        Assert.Equal([First, First.AddDays(4)], powers[1].Records.Select(record => record.Date));
        Assert.Equal([records[2]], PresetPower.Unknown(records));
        Assert.Equal([1, 2], PresetPower.Choices(records));
        // 전투력을 모르는 날과 번호를 모르는 날만 더 있으면 고를 것이 없다.
        Assert.Empty(PresetPower.Choices(records.Where(record => record.Preset != 2)));
        Assert.Empty(PresetPower.From([]));
    }
}
