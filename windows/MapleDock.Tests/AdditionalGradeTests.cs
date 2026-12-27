using MapleDock.App.Shared;
using MapleDock.Core.Models;
using MapleDock.Core.OpenApi;

namespace MapleDock.Tests;

public class AdditionalGradeTests
{
    private static AdditionalGrade? Grade(string? job, string slot, string added, string based = "")
    {
        var gear = Endpoint.Character(CharacterResource.ItemEquipment, "x").Decode(Stub.Utf8($$"""
            {"character_class":{{(job is null ? "null" : $"\"{job}\"")}},"item_equipment":[{"item_equipment_slot":"{{slot}}","item_name":"시험 장비","item_add_option":{ {{added}} },"item_base_option":{ {{based}} } }]}
            """));
        return ItemDetail.From(gear.Equipped[0], gear.Job).AdditionalGrade;
    }

    [Theory]
    [InlineData("메르세데스", "\"dex\":\"60\",\"attack_power\":\"5\",\"all_stat\":\"5\"", "추가옵션 130급", "DEX 1 = 1급, 공격력 1 = 4급, 올스탯 1% = 10급")]
    [InlineData("비숍", "\"int\":\"60\",\"attack_power\":\"9\",\"magic_power\":\"5\",\"luk\":\"30\"", "추가옵션 80급", "INT 1 = 1급, 마력 1 = 4급, 올스탯 1% = 10급")]
    [InlineData("아크메이지 (불,독)", "\"int\":\"7\"", "추가옵션 7급", "INT 1 = 1급, 마력 1 = 4급, 올스탯 1% = 10급")]
    [InlineData("나이트로드", "\"str\":\"60\"", "추가옵션 0급", "LUK 1 = 1급, 공격력 1 = 4급, 올스탯 1% = 10급")]
    public void 방어구는_직업의_주스탯으로_급을_센다(string job, string added, string title, string basis) =>
        Assert.Equal(new AdditionalGrade(title, basis, long.Parse(title[5..^1])), Grade(job, "모자", added));

    [Theory]
    [InlineData("나이트로드", "\"luk\":\"0\"")]
    [InlineData("제논", "\"luk\":\"60\""), InlineData("데몬어벤져", "\"max_hp\":\"2400\""), InlineData("모르는직업", "\"luk\":\"60\""), InlineData("", "\"luk\":\"60\""), InlineData(null, "\"luk\":\"60\"")]
    public void 추가옵션이_없거나_셀_기준이_없으면_적지_않는다(string? job, string added) => Assert.Null(Grade(job, "모자", added));

    [Fact]
    public void 아주_큰_값에도_넘치지_않는다() =>
        Assert.Equal("추가옵션 15000000000급", Grade("히어로", "모자", "\"str\":\"1000000000\",\"attack_power\":\"1000000000\",\"all_stat\":\"1000000000\"")!.Title);

    [Theory]
    [InlineData("히어로", "\"attack_power\":\"175\",\"str\":\"60\"", "추가옵션 1추", "공격력 +175 기준, 1추가 가장 높음")]
    [InlineData("비숍", "\"magic_power\":\"136\",\"attack_power\":\"3\"", "추가옵션 2추", "마력 +136 기준, 1추가 가장 높음")]
    public void 무기는_몇_추인지_적는다(string job, string added, string title, string basis) =>
        Assert.Equal(new AdditionalGrade(title, basis), Grade(job, "무기", added, "\"attack_power\":\"283\",\"magic_power\":\"283\",\"base_equipment_level\":200"));

    /// <summary>경매장의 매물은 숫자만 넘긴다. 값은 장비의 것과 같다.</summary>
    [Fact]
    public void 숫자만으로도_센다()
    {
        Assert.Equal(130, AdditionalGrade.OfGear("메르세데스", 60, 5, 5)?.Score);
        Assert.Equal("추가옵션 2추", AdditionalGrade.OfWeapon("비숍", 200, 283, 136)?.Title);
        Assert.Null(AdditionalGrade.OfGear("제논", 60, 5, 5));
        Assert.Null(AdditionalGrade.OfWeapon("제로", 200, 283, 136));
        Assert.Null(AdditionalGrade.OfWeapon("비숍", 150, 283, 136));
    }

    [Theory]
    [InlineData("히어로", "무기", 174, 200), InlineData("히어로", "무기", 0, 200), InlineData("히어로", "무기", 175, 250), InlineData("히어로", "무기", 175, 150)]
    [InlineData("제로", "무기", 175, 200), InlineData("제로", "보조무기", 175, 200)]
    public void 표와_맞지_않는_무기는_적지_않는다(string job, string slot, int added, int level) =>
        Assert.Null(Grade(job, slot, $"\"str\":\"60\",\"attack_power\":\"{added}\"", $"\"attack_power\":\"283\",\"base_equipment_level\":{level}"));

    /// <summary>공개된 표의 값. 1추부터 5추까지다.</summary>
    [Theory]
    [InlineData(200, 283, 175, 136, 103, 75, 51), InlineData(200, 295, 182, 142, 108, 78, 54), InlineData(200, 264, 163, 127, 96, 70, 48)]
    [InlineData(160, 154, 79, 62, 47, 34, 24), InlineData(160, 150, 77, 60, 46, 33, 23), InlineData(160, 210, 108, 84, 64, 47, 32)]
    public void 무기의_단계는_공개된_표와_같다(int level, int attack, params int[] added) =>
        Assert.Equal([1, 2, 3, 4, 5], added.Select(value => AdditionalGrade.WeaponRank(level, attack, value)));

    /// <summary>직업의 그림을 아는 직업은 주스탯도 안다. 새 직업을 더할 때 한쪽만 고치지 않게 한다.</summary>
    [Fact]
    public void 모든_직업의_주스탯이_계열과_맞는다()
    {
        foreach (var (job, _, _) in MapleImage.Jobs.Where(job => job.Name.Length > 0))
        {
            var stat = AdditionalGrade.MainStat(job);
            if (job is "제논" or "데몬어벤져") Assert.Null(stat);
            else
            {
                Assert.True(MapleImage.Branch(job) switch
                {
                    JobBranch.Warrior => stat == ItemOption.Str,
                    JobBranch.Magician => stat == ItemOption.Int,
                    JobBranch.Bowman => stat == ItemOption.Dex,
                    JobBranch.Thief => stat == ItemOption.Luk,
                    _ => stat is ItemOption.Str or ItemOption.Dex,
                }, job);
            }
        }
    }
}
