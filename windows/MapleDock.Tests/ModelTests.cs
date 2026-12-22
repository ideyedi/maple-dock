using System.Text.Json;
using MapleDock.Core.Models;
using MapleDock.Core.OpenApi;

namespace MapleDock.Tests;

/// <summary>basic, stat, item-equipment 는 실제 응답에서 개인 정보를 지운 것이고, character-list 는 스펙을 보고 만든 것이다.</summary>
public class ModelTests
{
    private static ItemEquipment Equipment => Endpoint.Character(CharacterResource.ItemEquipment, "x").Decode(Stub.Fixture("item-equipment"));

    [Fact]
    public void 계정_캐릭터_목록()
    {
        var character = Endpoint.CharacterList.Decode(Stub.Fixture("character-list")).Accounts[0].Characters[0];
        Assert.Equal("ocid-1", character.Ocid);
        Assert.Equal(272, character.Level);
    }

    [Fact]
    public void 기본_정보()
    {
        var basic = Endpoint.Character(CharacterResource.Basic, "x").Decode(Stub.Fixture("basic"));
        Assert.Equal("시험캐릭터", basic.Name);
        Assert.Equal("챌린저스3", basic.World);
        Assert.Equal(272, basic.Level);
        Assert.Equal(4_932_334_471_545, basic.Experience);
        Assert.Equal("89.334", basic.ExperienceRate);
        Assert.Equal(Stub.Day("2026-12-17"), basic.CreatedOn);
    }

    [Fact]
    public void 스탯()
    {
        var stat = Endpoint.Character(CharacterResource.Stat, "x").Decode(Stub.Fixture("stat"));
        Assert.Equal(44, stat.Stats.Count);
        Assert.Equal(22_505_877, stat.CombatPower);
        Assert.Equal("328.00", stat["보스 몬스터 데미지"]);
        Assert.Null(stat["없는 스탯"]);
    }

    [Fact]
    public void 장비_슬롯과_프리셋()
    {
        Assert.Equal(1, Equipment.ActivePreset);
        Assert.Equal([25, 25, 25], Equipment.Presets.Select(items => items.Count));
        Assert.Equal(25, Equipment.Equipped.Select(item => item.Slot).Distinct().Count());
    }

    [Fact]
    public void 장비_옵션과_잠재능력()
    {
        var hat = Equipment.Equipped.Single(item => item.Slot == "모자");
        Assert.Equal(18, hat.Starforce);
        Assert.Equal(293, hat.Total[ItemOption.Int]);
        Assert.Equal(
            hat.Total[ItemOption.Int],
            hat.Base[ItemOption.Int] + hat.Additional[ItemOption.Int] + hat.Scroll[ItemOption.Int] + hat.StarforceBonus[ItemOption.Int]);
        Assert.Equal(new Potential("레전드리", ["스킬 재사용 대기시간 -2초", "INT +9%"]), hat.Potential);
        Assert.Equal(12, hat.ScrollUpgrades);
        Assert.Equal(DateTimeOffset.Parse("2027-05-26T23:59:00+09:00"), hat.Expiry?.At);
        Assert.Null(Equipment.Equipped.Single(item => item.Slot == "반지1").Potential);
    }

    [Fact]
    public void 유효_기간()
    {
        Assert.Equal(new ItemExpiry((DateTimeOffset?)null), ItemExpiry.Parse("expired"));
        Assert.Null(ItemExpiry.Parse(""));
    }

    [Theory]
    [InlineData(0, "0"), InlineData(9_999, "9999"), InlineData(22_505_877, "2250만 5877"), InlineData(100_000_000, "1억"), InlineData(-10_001, "-1만 1")]
    [InlineData(long.MinValue, "-922경 3372조 368억 5477만 5808")]
    public void 만_단위로_끊는다(long number, string expected) => Assert.Equal(expected, number.ToKoreanGrouped());

    [Fact]
    public void 숫자와_문자열_수치를_모두_받는다()
    {
        static ItemOptions Read(string json) => JsonReading.Parse(Stub.Utf8(json), element => ItemOptions.Read(element));
        var options = Read("""{"str":"12","dex":3,"int":null}""");
        Assert.Equal(12, options[ItemOption.Str]);
        Assert.Equal(3, options[ItemOption.Dex]);
        Assert.Equal(0, options[ItemOption.Int]);
        Assert.Throws<JsonException>(() => Read("""{"str":"높음"}"""));
    }
}
