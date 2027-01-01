using MapleDock.Core.Models;
using MapleDock.Core.OpenApi;

namespace MapleDock.Tests;

public class GearComparisonTests
{
    private static string Item(string slot, string name, int star = 0, string? potential = null, string? additional = null, string added = "", int ring = 0, string part = "") => $$"""
        {"item_equipment_slot":"{{slot}}","item_equipment_part":"{{part}}","item_name":"{{name}}","starforce":"{{star}}","special_ring_level":{{ring}},
         "potential_option_grade":{{Text(potential)}},"additional_potential_option_grade":{{Text(additional)}},"item_add_option":{ {{added}} } }
        """;

    private static string Text(string? value) => value is null ? "null" : $"\"{value}\"";

    private static ComparedCharacter Character(string name, string job, params string[] items) => new(
        new CharacterBasic(name, "-", job, 280, null, null, null, null), null,
        Endpoint.Character(CharacterResource.ItemEquipment, "x").Decode(Stub.Utf8($$"""{"preset_no":1,"item_equipment":[{{string.Join(',', items)}}]}""")), null);

    private static GearComparison? Compare(string[] left, string[] right, string leftJob = "비숍", string rightJob = "비숍") =>
        CharacterComparison.Of(Character("가람", leftJob, left), Character("나래", rightJob, right)).Gear;

    private static string Piece(ComparedPiece piece) => $"{piece.Name}({string.Join(", ", piece.Parts.Select(part => part.Text + (part.IsHigher ? "↑" : "")))})";

    private static string Line(ComparedSlot slot) => $"{slot.Slot}: {Piece(slot.Left)} / {Piece(slot.Right)} {slot.Lead}";

    [Fact]
    public void 부위마다_높은_것을_가리고_낮은_부위를_모은다()
    {
        var gear = Compare(
            [Item("모자", "가", 22, "레전드리", "유니크", "\"int\":\"100\""), Item("장갑", "나", 17, "유니크"), Item("신발", "다", 22, "에픽")],
            [Item("모자", "가", 17, "유니크", "유니크", "\"int\":\"130\""), Item("장갑", "나", 22, "유니크", "에픽"), Item("신발", "다", 21, "에픽")])!;
        Assert.Equal(
            [
                "모자: 가(★22↑, 잠재 레전드리↑, 에디 유니크, 추옵 100급) / 가(★17, 잠재 유니크, 에디 유니크, 추옵 130급↑) None",
                "신발: 다(★22↑, 잠재 에픽) / 다(★21, 잠재 에픽) Left",
                "장갑: 나(★17, 잠재 유니크, 에디 없음) / 나(★22↑, 잠재 유니크, 에디 에픽↑) Right",
            ],
            gear.Slots.Select(Line));
        Assert.Equal(["가람 쪽이 낮은 부위 1곳: 장갑", "나래 쪽이 낮은 부위 1곳: 신발"], gear.Summaries);
    }

    [Fact]
    public void 반지와_펜던트는_같은_것끼리_짝을_짓는다()
    {
        var gear = Compare(
            [Item("반지1", "리스트레인트 링", ring: 4), Item("반지2", "가", 22, "유니크"), Item("반지3", "나", 10, "레어"), Item("펜던트", "다", 20), Item("펜던트2", "라", 22)],
            [Item("반지1", "나", 17, "레어"), Item("반지4", "웨폰퍼프 링", ring: 3), Item("반지3", "마", 22, "레전드리"), Item("펜던트", "라", 22), Item("펜던트2", "다", 21)])!;
        Assert.Equal(
            [
                "펜던트: 라(★22) / 라(★22) None", "펜던트: 다(★20) / 다(★21↑) Right",
                "반지: 나(★10, 잠재 레어) / 나(★17↑, 잠재 레어) Right",
                "반지: 가(★22, 잠재 유니크) / 마(★22, 잠재 레전드리↑) Right",
                "반지: 리스트레인트 링(4레벨↑) / 웨폰퍼프 링(3레벨) Left",
            ],
            gear.Slots.Select(Line));
        Assert.Equal("가람 쪽이 낮은 부위 3곳: 펜던트, 반지 2개", gear.Summaries[0]);
    }

    [Fact]
    public void 빈_자리는_낮고_한벌옷이_덮은_하의는_낮지_않다()
    {
        var gear = Compare([Item("상의", "가", 22, part: "한벌옷"), Item("벨트", "나", 5)], [Item("상의", "다", 22), Item("하의", "라", 22), Item("망토", "마", 12)])!;
        Assert.Equal(
            ["상의: 가(★22) / 다(★22) None", "하의: 한벌옷() / 라(★22) None", "망토: 비어 있음() / 마(★12) Right", "벨트: 나(★5) / 비어 있음() Left"],
            gear.Slots.Select(Line));
    }

    [Fact]
    public void 견줄_수_없는_것은_높다고_하지_않는다()
    {
        // 제논은 급을 세는 기준이 없고, 보조무기는 직업에 따라 별이 붙지 않으며, 특수 반지에는 별과 잠재능력이 없다.
        var gear = Compare(
            [Item("모자", "가", 22, added: "\"str\":\"50\""), Item("보조무기", "나", 0, "유니크"), Item("반지1", "다", ring: 4)],
            [Item("모자", "가", 22, added: "\"int\":\"90\""), Item("보조무기", "라", 22, "유니크"), Item("반지1", "마", 22, "유니크")],
            leftJob: "제논")!;
        Assert.Equal(
            [
                "보조무기: 나(잠재 유니크) / 라(★22, 잠재 유니크) None",
                "모자: 가(★22) / 가(★22, 추옵 90급) None",
                "반지: 다(4레벨) / 마(★22, 잠재 유니크) None",
            ],
            gear.Slots.Select(Line));
        Assert.Empty(gear.Summaries);
    }

    [Fact]
    public void 무기의_추옵은_수가_작을수록_좋다()
    {
        const string based = "\"magic_power\":\"283\"";
        string Weapon(string added) => Item("무기", "가", 22, added: added).Replace("\"item_add_option\"", $"\"item_base_option\":{{{based},\"base_equipment_level\":200}},\"item_add_option\"");
        var slot = Assert.Single(Compare([Weapon("\"magic_power\":\"136\"")], [Weapon("\"magic_power\":\"175\"")])!.Slots);
        Assert.Equal("무기: 가(★22, 추옵 2추) / 가(★22, 추옵 1추↑) Right", Line(slot));
    }

    [Fact]
    public void 받지_못했거나_낀_것이_없으면_내지_않는다()
    {
        Assert.Null(Compare([], []));
        Assert.Null(CharacterComparison.Of(Character("가람", "비숍", Item("모자", "가")), Character("나래", "비숍") with { Gear = null }).Gear);
        // 예비 특수 반지는 빼고, 모르는 자리는 뒤에 붙인다.
        Assert.Equal(["모자", "새 자리"], Compare([Item("새 자리", "가"), Item("예비 특수 반지", "나", ring: 4), Item("모자", "다")], [])!.Slots.Select(slot => slot.Slot));
    }

    [Fact]
    public void 시험_자료의_장비를_제_것과_견주면_모두_같다()
    {
        var gear = Endpoint.Character(CharacterResource.ItemEquipment, "x").Decode(Stub.Fixture("item-equipment"));
        var character = Character("가람", gear.Job ?? "비숍") with { Gear = gear };
        var compared = CharacterComparison.Of(character, character).Gear!;
        Assert.Empty(compared.Summaries);
        Assert.Equal(gear.Equipped.Count(item => item.Slot != "예비 특수 반지"), compared.Slots.Count);
        Assert.All(compared.Slots, slot => Assert.Equal(Piece(slot.Left), Piece(slot.Right)));
    }
}
