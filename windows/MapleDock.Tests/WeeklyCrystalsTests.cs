using System.Text.Json;
using MapleDock.App.WeeklyBoss;
using MapleDock.Core.Bosses;
using MapleDock.Core.Models;
using MapleDock.Core.OpenApi;

namespace MapleDock.Tests;

/// <summary>자료와 기대값은 웹과 함께 쓰는 Fixtures/weekly-crystals.json 에 있다.</summary>
public class WeeklyCrystalsTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 25, 15, 0, 0, GameDate.Korea);
    private static readonly JsonElement Samples = JsonDocument.Parse(Stub.Fixture("weekly-crystals")).RootElement;

    public static TheoryData<string> Characters => [.. Samples.GetProperty("characters").EnumerateObject().Select(character => character.Name)];

    [Theory]
    [MemberData(nameof(Characters))]
    public void 캐릭터마다_이번_주의_결정을_센다(string name)
    {
        var expected = Samples.GetProperty("characters").GetProperty(name).GetProperty("row").GetString()?.Split(' ').Select(long.Parse).ToArray();
        Assert.Equal(
            expected is null ? null : new WeeklyCrystals((int)expected[0], expected[1], (int)expected[2], expected.Length > 3 ? expected[3] : null, expected.Length > 3 ? (int)expected[4] : 0),
            Count(name));
    }

    [Fact]
    public void 여러_캐릭터의_것을_더해_숫자_셋으로_적는다()
    {
        foreach (var sum in Samples.GetProperty("sums").EnumerateArray())
        {
            var crystals = sum.GetProperty("of").EnumerateArray().Select(name => Count(name.GetString()!)!).Aggregate((one, other) => one + other);
            var tiles = sum.GetProperty("tiles").EnumerateArray().Select(tile => (tile[0].GetString()!, tile[1].GetString()!));
            Assert.Equal(tiles, WeeklyBossModel.TilesOf(crystals).Select(tile => (tile.Value, tile.Caption)));
        }
    }

    [Fact]
    public void 지난주에_받은_일정은_세지_않는다()
    {
        var scheduler = Read("셋을 잡고 둘이 남음");
        Assert.NotNull(WeeklyBossStatus.From(scheduler, Now.AddDays(-1), Now).Crystals);
        Assert.Null(WeeklyBossStatus.From(scheduler, Now.AddDays(-7), Now).Crystals);
        Assert.Null(WeeklyBossStatus.From(null, default, Now).Crystals);
    }

    /// <summary>값을 하나도 모르거나 남은 것이 없으면 0 이라고 하지 않는다.</summary>
    [Theory]
    [InlineData(320_000_000L, 0, "남은 값 3억 2000만"), InlineData(59_700_000L, 2, "남은 값 5970만, 2마리 빠짐"), InlineData(0L, 1, null), InlineData(0L, 0, null), InlineData(null, 0, null)]
    public void 줄에는_남은_값을_적는다(long? left, int unknown, string? text) =>
        Assert.Equal(text, (WeeklyBossStatus.From(null, default, Now) with { Crystals = new(1, 1, 0, left, unknown) }).LeftText);

    [Fact]
    public void 보스_칸에는_아는_값만_적고_무슨_값인지는_한_번_적는다()
    {
        var price = CrystalPrice.Current;
        SchedulerEntry known = Boss("스우", "hard"), unknown = Boss("림보", "extreme");
        Assert.Equal(("결정 4890만", null), (price.TextOf(known), price.TextOf(unknown)));
        Assert.Equal("결정은 혼자 잡았을 때의 값입니다", price.NoteFor([unknown, known]));
        Assert.Null(price.NoteFor([unknown]));

        static SchedulerEntry Boss(string name, string difficulty) => BossTable.Schedule.Boss.Single(entry => entry.Name == name && entry.Difficulty == difficulty);
    }

    [Fact]
    public void 결정의_값은_보스_표와_같은_이름으로_적혀_있다()
    {
        var price = CrystalPrice.Current;
        Assert.Equal((60, 90), (price.Crystals.Count, price.WeeklyLimit));
        Assert.Equal(60, price.Crystals.Select(crystal => (crystal.Name, crystal.Difficulty)).Distinct().Count());
        Assert.All(price.Crystals, crystal => Assert.InRange(crystal.Meso, 1, 10_000_000_000));
        Assert.Equal(
            ["림보 extreme", "발드릭스 extreme", "벨로나 hard"],
            BossTable.Current.Bosses.Where(boss => price.Find(boss.Name, boss.Difficulty) is null).Select(boss => $"{boss.Name} {boss.Difficulty}").Order(StringComparer.Ordinal));
    }

    private static CharacterScheduler Read(string name) =>
        Endpoint.Character(CharacterResource.Scheduler, "test").Decode(Stub.Utf8(Samples.GetProperty("characters").GetProperty(name).GetProperty("scheduler").GetRawText()));

    private static WeeklyCrystals? Count(string name) => WeeklyBossStatus.From(Read(name), Now, Now).Crystals;
}
