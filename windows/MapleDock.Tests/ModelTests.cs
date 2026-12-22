using System.Text.Json;
using MapleDock.Core.Models;
using MapleDock.Core.OpenApi;

namespace MapleDock.Tests;

/// <summary>시험 자료는 응답 형식만 맞추고 값은 모두 지어냈다.</summary>
public class ModelTests
{
    private static ItemEquipment Equipment => Endpoint.Character(CharacterResource.ItemEquipment, "x").Decode(Stub.Fixture("item-equipment"));

    [Fact]
    public void 계정_캐릭터_목록()
    {
        var character = Endpoint.CharacterList.Decode(Stub.Fixture("character-list")).Accounts[0].Characters[0];
        Assert.Equal("ocid-1", character.Ocid);
        Assert.Equal(251, character.Level);
    }

    [Fact]
    public void 기본_정보()
    {
        var basic = Endpoint.Character(CharacterResource.Basic, "x").Decode(Stub.Fixture("basic"));
        Assert.Equal("시험캐릭터", basic.Name);
        Assert.Equal("스카니아", basic.World);
        Assert.Equal(251, basic.Level);
        Assert.Equal(1_234_567_890_123, basic.Experience);
        Assert.Equal("45.678", basic.ExperienceRate);
        Assert.Equal(Stub.Day("2024-02-03"), basic.CreatedOn);
    }

    [Fact]
    public void 스탯()
    {
        var stat = Endpoint.Character(CharacterResource.Stat, "x").Decode(Stub.Fixture("stat"));
        Assert.Equal(44, stat.Stats.Count);
        Assert.Equal(12_345_678, stat.CombatPower);
        Assert.Equal("200.00", stat["보스 몬스터 데미지"]);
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
        Assert.Equal(11, hat.Starforce);
        Assert.Equal(100, hat.Total[ItemOption.Luk]);
        Assert.Equal(
            hat.Total[ItemOption.Luk],
            hat.Base[ItemOption.Luk] + hat.Additional[ItemOption.Luk] + hat.Scroll[ItemOption.Luk] + hat.StarforceBonus[ItemOption.Luk]);
        Assert.Equal(new Potential("유니크", ["LUK +5%", "공격력 +7%"]), hat.Potential);
        Assert.Equal(4, hat.ScrollUpgrades);
        Assert.Equal(DateTimeOffset.Parse("2030-01-02T23:59:00+09:00"), hat.Expiry?.At);
        Assert.Null(Equipment.Equipped.Single(item => item.Slot == "반지1").Potential);
    }

    [Fact]
    public void 유효_기간()
    {
        Assert.Equal(new ItemExpiry((DateTimeOffset?)null), ItemExpiry.Parse("expired"));
        Assert.Null(ItemExpiry.Parse(""));
    }

    [Theory]
    [InlineData(0, "0"), InlineData(9_999, "9999"), InlineData(12_345_678, "1234만 5678"), InlineData(100_000_000, "1억"), InlineData(-10_001, "-1만 1")]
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

    [Theory]
    [InlineData("4294967297"), InlineData("2147483648"), InlineData("1.5"), InlineData("\"\\ud800\"")]
    public void 읽을_수_없는_값은_모두_같은_오류다(string value)
    {
        var body = Stub.Utf8($$"""{"preset_no":{{value}}}""");
        Assert.ThrowsAny<JsonException>(() => JsonReading.Parse(body, json => json.OptionalInteger("preset_no")));
        Assert.ThrowsAny<JsonException>(() => JsonReading.Parse(body, json => json.OptionalText("preset_no")));
    }
}
