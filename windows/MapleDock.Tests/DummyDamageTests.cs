using System.Text.Json;
using MapleDock.Core.Bosses;
using MapleDock.Core.Models;
using MapleDock.Core.Storage;

namespace MapleDock.Tests;

public sealed class DummyDamageTests
{
    private static readonly DummyState State = new(100_000_000, 90, new DamageStats(5_000, 400, 100));
    private static readonly DummyDamage Record = new(12_000_000_000_000, 120, State);
    private static readonly GameDate Day = GameDate.Parse("2026-12-28")!.Value;

    [Theory]
    [InlineData("1조 2345억 6789만", 1_234_567_890_000), InlineData("1조 2,345억", 1_234_500_000_000), InlineData("1,234,567,890", 1_234_567_890), InlineData(" 1234567890 ", 1_234_567_890)]
    [InlineData("1.5조", 1_500_000_000_000), InlineData("12345억", 1_234_500_000_000), InlineData("1경 2조", 10_002_000_000_000_000), InlineData("3억 4567", 300_004_567)]
    public void 총_피해량을_읽는다(string text, long expected) => Assert.Equal(expected, DummyDamage.ReadTotal(text));

    [Theory]
    [InlineData(null), InlineData(""), InlineData(" "), InlineData("0"), InlineData("0억"), InlineData("많이"), InlineData("-1억"), InlineData("1억 2조"), InlineData("1조 23456억"), InlineData("1.5")]
    [InlineData("99999999경"), InlineData("99999999999999999999999"), InlineData("1조\n억"), InlineData("１조")]
    public void 못_읽는_총_피해량은_없다(string? text) => Assert.Null(DummyDamage.ReadTotal(text));

    [Theory]
    [InlineData("13.488조", 105_100_000L, "지난번(12월 28일)보다 +12.4%, 전투력은 +5.1%"), InlineData("11조", 90_000_000L, "지난번(12월 28일)보다 -8.3%, 전투력은 -10.0%")]
    [InlineData("120000억", 100_000_000L, "지난번(12월 28일)보다 0.0%, 전투력은 0.0%"), InlineData("11.9999조", null, "지난번(12월 28일)보다 0.0%"), InlineData("200조", null, "지난번(12월 28일)보다 +1,566.7%")]
    public void 지난번에_잰_것과_견준다(string damage, long? power, string expected)
    {
        var saved = new SavedDummy(new(damage, "120초"), Day.AddDays(1), State with { Power = power }) { Previous = Before };
        Assert.Equal(expected, saved.ChangeText(Day.AddDays(1)));
        Assert.Equal(expected.Replace("12월", "2026년 12월"), saved.ChangeText(Day.AddDays(10)));
        // 어느 한쪽에 전투력이 없으면 전투력은 적지 않는다.
        var withoutPower = expected.Split(", 전투력")[0];
        Assert.Equal(withoutPower, (saved with { Previous = Before with { State = null } }).ChangeText(Day));
        Assert.Equal(withoutPower, (saved with { State = null }).ChangeText(Day));
    }

    [Fact]
    public void 시간이_다르면_견주지_않고_앞의_것이_없으면_적지_않는다()
    {
        var saved = new SavedDummy(new("12조", "5:40"), Day.AddDays(1), State) { Previous = Before };
        Assert.Equal("지난번(12월 28일)과는 측정 시간이 달라 견줄 수 없습니다.", saved.ChangeText(Day));
        Assert.Null((saved with { Previous = null }).ChangeText(Day));
        Assert.Null((saved with { Previous = Before with { Entry = new("많이", "2분") } }).ChangeText(Day));
    }

    [Fact]
    public void 새로_재면_앞의_것을_남기고_같은_날_고쳐_적거나_같은_값이면_그대로_둔다()
    {
        var (first, next) = (Before with { Previous = new(new("1조", "2분"), Day.AddDays(-9), null) }, new DummyEntry("13조", "2분"));
        Assert.Equal(Before, first.PreviousFor(next, Day.AddDays(1)));
        Assert.Equal(Before, first.PreviousFor(new(first.Entry.Damage, "3분"), Day.AddDays(1)));
        Assert.Equal(first.Previous, first.PreviousFor(next, Day));
        Assert.Equal(first.Previous, first.PreviousFor(first.Entry, Day.AddDays(1)));
    }

    private static readonly SavedDummy Before = new(new("12조", "2분"), Day, State);

    [Theory]
    [InlineData("2분", 120), InlineData("1분 30초", 90), InlineData("1:30", 90), InlineData("02:05", 125), InlineData("90초", 90), InlineData("90", 90), InlineData("0:30", 30)]
    public void 시간을_읽는다(string text, int expected) => Assert.Equal(expected, DummyDamage.ReadSeconds(text));

    [Theory]
    [InlineData(null), InlineData(""), InlineData("0"), InlineData("0분"), InlineData("잠깐"), InlineData("1:75"), InlineData("1분 75초"), InlineData("1:5"), InlineData("-3"), InlineData("99999999999")]
    public void 못_읽는_시간은_없다(string? text) => Assert.Null(DummyDamage.ReadSeconds(text));

    [Theory]
    [InlineData("1조 2345억", "5:40", "1조 2345억 · 5분 40초"), InlineData("1조 2345억", "", "1조 2345억"), InlineData("많이", "90", "1분 30초"), InlineData("", "", null), InlineData("많이", "잠깐", null)]
    public void 읽은_값만_한_줄로_적는다(string damage, string time, string? expected) => Assert.Equal(expected, new DummyEntry(damage, time).ReadText);

    [Theory]
    [InlineData("", "", null), InlineData(" ", " ", null), InlineData("1조", "", null), InlineData("", "2분", null), InlineData("1조", "2분", null)]
    [InlineData("많이", "", DummyDamageModel.TotalHelp), InlineData("1조", "잠깐", DummyDamageModel.TimeHelp), InlineData("많이", "잠깐", $"{DummyDamageModel.TotalHelp}|{DummyDamageModel.TimeHelp}")]
    // 초당 1만부터 받는다.
    [InlineData("1199999", "2분", DummyDamageModel.TooSmall), InlineData("120만", "2분", null)]
    public void 비우지_않은_칸만_틀린_까닭을_적는다(string damage, string time, string? expected)
    {
        var entry = new DummyEntry(damage, time);
        Assert.Equal(expected?.Split('|') ?? [], entry.Problems);
        Assert.Equal(damage.Trim().Length > 0 && time.Trim().Length > 0 && expected is null, entry.Record(State) is not null);
        Assert.Equal(damage.Trim().Length == 0 && time.Trim().Length == 0, entry.IsBlank);
    }

    [Fact]
    public void 앞뒤_빈칸만_다르면_같은_측정이다()
    {
        Assert.Equal(new DummyEntry("12조", "2분"), new DummyEntry(" 12조 ", "2분\n"));
        Assert.NotEqual(new DummyEntry("12조", "2분"), new DummyEntry("12조", "120초"));
        Assert.Equal(Record, new DummyEntry("12조", "2분").Record(State));
    }

    /// <summary>켜져 있는 동안의 값이라, 15분짜리 세이람의 영약도 깎지 않는다.</summary>
    [Fact]
    public void 켠_물약을_노도핑에_곱한다()
    {
        // 데미지 10% 는 500 에 더해져 1.02 배, 공마 30 은 1.8 배로 늘어 5000 의 1.0108 배다.
        Assert.Equal("도핑 적용 1,020억 (노도핑보다 +2.0%)", Doping("great-hero").Text(1e11));
        Assert.Equal("도핑 적용 1,031억 (노도핑보다 +3.1%)", Doping("great-hero", "extreme").Text(1e11));
        Assert.Equal($"도핑 적용 {DummyDamageModel.Label(1e11 * Potion.Gain(Potion.Of(["seiram"]), State.Damage!, 15))}", Doping("seiram").Text(1e11)!.Split(" (")[0]);
        Assert.Null(Doping().Text(1e11));
        Assert.Equal(("+3.1%", null), (Doping("great-hero", "extreme").TotalText, Doping().TotalText));
    }

    /// <summary>공마 30 은 공격력% 가 100 이면 두 배로 늘어 5000 의 1.012 배다.</summary>
    [Fact]
    public void 장비에서_읽은_공격력_퍼센트로_셈하고_어디서_났는지_적는다()
    {
        var doping = new DummyDoping(Potion.Of(["extreme"]), State with { Damage = State.Damage! with { AttackPercent = new(100, true) } });
        Assert.Equal(("+1.2%", "장비에서 읽은 마력% 100%"), (doping.TotalText, doping.AttackPercentText));
        Assert.Equal(("+1.1%", "공격력% 80%로 가정"), (Doping("extreme").TotalText, Doping("extreme").AttackPercentText));
        Assert.Contains("\n장비에서 읽은 마력% 100%\n", new DummyDamageModel(Record).Help(100_000_000, doping));
    }

    /// <summary>예전에 저장한 기록에는 공격력% 가 없다.</summary>
    [Fact]
    public void 저장한_스탯을_그대로_읽는다()
    {
        const string old = """{"power":100000000,"ignoreDefence":90,"damage":{"attack":5000,"damage":400,"criticalDamage":100}}""";
        Assert.Equal(State, JsonSerializer.Deserialize<DummyState>(old, JsonSerializerOptions.Web));
        var read = State with { Damage = State.Damage! with { AttackPercent = new(0, true) } };
        Assert.Equal(read, JsonSerializer.Deserialize<DummyState>(JsonSerializer.Serialize(read, JsonSerializerOptions.Web), JsonSerializerOptions.Web));
    }

    [Fact]
    public void 물약_하나의_숫자는_켠_것과_상관없다()
    {
        Assert.Equal(["+4.0%", "+2.0%", "+1.1%", "+12.3%"], Gains(Doping()));
        Assert.Equal(Gains(Doping()), Gains(Doping("red-star", "great-hero", "honor")));
        Assert.Equal("숫자는 그 물약 하나만 먹었을 때 늘어나는 데미지입니다. 켜져 있는 동안의 값이고, 방무는 방어율 380%로 계산했습니다.", Doping().GainNote);

        static IEnumerable<string> Gains(DummyDoping doping) => new[] { "red-star", "great-hero", "extreme", "blue-star" }.Select(id => doping.GainOf(Potion.Of([id])[0])!.Text);
    }

    /// <summary>방어율 380% 에 방어율 무시가 90% 에서 92% 로 늘면 0.696 ÷ 0.62 = 1.1226 배다.</summary>
    [Fact]
    public void 방무_물약은_수련장의_방어율로_셈한다()
    {
        Assert.Equal("도핑 적용 1,123억 (노도핑보다 +12.3%)", Doping("blue-star").Text(1e11));
        Assert.Null(Doping("great-hero", "blue-star").ExcludedText);
        Assert.Contains("방어율\u00a0380%", DummyDoping.Settings);
    }

    /// <summary>방어율 380% 에 방어율 무시 86% 면 절반도 들어가지 않는다.</summary>
    [Theory]
    [InlineData(86d), InlineData(0d), InlineData(null)]
    public void 방어율_무시가_낮으면_방무_물약을_뺀다(double? ignored)
    {
        const string excluded = "스탯창의 방어율 무시가 낮아 계산에서 뺐음";
        var state = State with { IgnoreDefence = ignored };
        var mixed = new DummyDoping(Potion.Of(["great-hero", "blue-star"]), state);
        Assert.Equal(("도핑 적용 1,020억 (노도핑보다 +2.0%)", $"반짝이는 파란별: {excluded}"), (mixed.Text(1e11), mixed.ExcludedText));
        Assert.Equal(["vip", "blue-star", "penetration"], Potion.All.Where(potion => mixed.GainOf(potion) == new PotionGain("계산 제외", false)).Select(potion => potion.Id));
        Assert.EndsWith("켜져 있는 동안의 값입니다. 방무가 붙은 물약은 스탯창의 방어율 무시가 낮아 계산에서 뺐습니다.", mixed.GainNote);
        var only = new DummyDoping(Potion.Of(["penetration"]), state);
        Assert.Equal(($"켠 물약: {excluded}", null, null), (only.Text(1e11), only.ExcludedText, only.TotalText));
    }

    [Fact]
    public void 스탯을_모르면_도핑을_셈하지_않는다()
    {
        var potions = Potion.Of(["extreme"]);
        Assert.Equal("스탯이 없어 도핑을 계산하지 못했습니다. 저장하면 스탯을 받아 계산합니다.", new DummyDoping(potions, null).Text(1e11));
        Assert.Equal("스탯을 읽지 못해 도핑을 계산하지 못했습니다.", new DummyDoping(potions, new(null, null, null)).Text(1e11));
        Assert.Equal("스탯을 받으면 물약마다 얼마나 늘어나는지 나옵니다.", new DummyDoping(potions, null).GainNote);
        Assert.Equal("스탯을 읽지 못해 물약마다 얼마나 늘어나는지 계산하지 못했습니다.", new DummyDoping(potions, new(null, null, null)).GainNote);
        Assert.All([null, new DummyState(null, null, null)], state => Assert.Equal((null, null, null), (new DummyDoping(potions, state).TotalText, new DummyDoping(potions, state).GainOf(potions[0]), new DummyDoping(potions, state).AttackPercentText)));
    }

    private static DummyDoping Doping(params string[] ids) => new(Potion.Of(ids), State);

    [Fact]
    public void 시간과_초당_데미지를_적는다()
    {
        Assert.Equal(["1분 30초", "45초", "2분"], new[] { 90, 45, 120 }.Select(DummyDamageModel.TimeText));
        Assert.Equal("1,372억", new DummyDamageModel(Record with { Total = 12_345_678_900_000, Seconds = 90 }).PerSecondText);
    }

    [Fact]
    public void 전투력이_그대로면_잰_값을_적는다()
    {
        var model = new DummyDamageModel(Record);
        Assert.Equal("내 허수딜 1,000억 · 12월 28일 측정", model.LineText(Day, 100_000_000, Day));
        Assert.Equal("내 허수딜 1,000억 · 2026년 12월 28일 측정", model.LineText(Day, 100_000_000, Day.AddDays(10)));
        Assert.Equal($"{DummyDamageModel.Explanation}\n도핑 적용 1,145억 (노도핑보다 +14.5%)\n공격력% 80%로 가정\n실전 예상 DPS 약 1,500억~1,900억 (혼자 잡은 기록에 맞춘 어림값)", model.Help(100_000_000, Doping("great-hero", "blue-star")));
    }

    [Fact]
    public void 올해가_아니면_해를_적는다()
    {
        Assert.Equal("12월 28일", DummyDamageModel.DayText(Day, Day));
        Assert.Equal("2026년 12월 28일", DummyDamageModel.DayText(Day, Stub.Day("2027-01-01")));
    }

    /// <summary>1.1^1.1648 = 1.1174, 1.2^1.1648 = 1.2366</summary>
    [Theory]
    [InlineData(110_000_000, "1,117억", false), InlineData(120_000_000, "1,237억", true), InlineData(119_999_999, "1,237억", false), InlineData(80_000_000, "771.1억", true)]
    public void 전투력이_달라졌으면_고친_값과_까닭을_적는다(long power, string expected, bool isStale)
    {
        var model = new DummyDamageModel(Record);
        Assert.StartsWith($"내 허수딜 {expected} · ", model.LineText(Day, power, Day));
        Assert.Contains($"잰 값은 1,000억이고, 그 뒤 전투력이 달라져(1억 → {power.ToKoreanGrouped()}) 그만큼 고쳤습니다.", model.Help(power, Doping()));
        Assert.Contains($"도핑 적용 {DummyDamageModel.Label(Record.At(power) * 1.02)} ", model.Help(power, Doping("great-hero")));
        Assert.Equal(isStale, model.Help(power, Doping()).Contains("다시 재서 적어 주세요"));
    }

    [Fact]
    public void 전투력을_모르면_잰_값_그대로다()
    {
        var model = new DummyDamageModel(Record with { State = null });
        Assert.StartsWith("내 허수딜 1,000억 · ", model.LineText(Day, 110_000_000, Day));
        Assert.Contains("잴 때의 전투력을 몰라", model.Help(110_000_000, Doping()));
        Assert.StartsWith("내 허수딜 1,000억 · ", new DummyDamageModel(Record).LineText(Day, null, Day));
        Assert.Equal(DummyDamageModel.Explanation, new DummyDamageModel(Record).Help(null, Doping()));
    }
}
