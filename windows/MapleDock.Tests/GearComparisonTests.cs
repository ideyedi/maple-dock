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

    private static string Weapon(string added, int level, int attack) =>
        Item("무기", "가", 22, added: added).Replace("\"item_add_option\"", $"\"item_base_option\":{{\"magic_power\":\"{attack}\",\"base_equipment_level\":{level}}},\"item_add_option\"");

    private static string Sealed(string item, bool additional = false) => item.Replace("\"item_name\"", $"\"{(additional ? "additional_" : "")}potential_option_flag\":\"true\",\"item_name\"");

    [Fact]
    public void 직업에_쓸모없는_추옵은_없는_것보다_높지_않다()
    {
        var slot = Assert.Single(Compare([Item("모자", "가", 22, added: "\"str\":\"60\"")], [Item("모자", "가", 22)])!.Slots);
        Assert.Equal("모자: 가(★22, 추옵 0급) / 가(★22, 추옵 없음) None", Line(slot));
    }

    [Fact]
    public void 레벨이_다른_무기의_추옵은_견주지_않는다()
    {
        // 160제 1추는 +79 이고 200제 2추는 +136 이다.
        var gear = Compare([Weapon("\"magic_power\":\"79\"", 160, 154)], [Weapon("\"magic_power\":\"136\"", 200, 283)])!;
        Assert.Equal(["무기: 가(160제, ★22, 추옵 1추) / 가(200제, ★22, 추옵 2추) None"], gear.Slots.Select(Line));
        // 아예 없는 쪽은 레벨이 달라도 낮다.
        Assert.Equal(ComparedLead.Right, Assert.Single(Compare([Weapon("", 160, 154)], [Weapon("\"magic_power\":\"51\"", 200, 283)])!.Slots).Lead);
    }

    [Fact]
    public void 장비_레벨이_더_높은_쪽은_낮은_부위가_아니다()
    {
        static string Leveled(string item, int level) => item.Replace("\"item_add_option\"", $"\"item_base_option\":{{\"base_equipment_level\":{level}}},\"item_add_option\"");
        var gear = Compare(
            [Leveled(Item("모자", "가", 22), 150), Leveled(Item("장갑", "나", 17), 150), Leveled(Item("신발", "다", 22), 200), Item("망토", "라", 22)],
            [Leveled(Item("모자", "마", 21), 250), Leveled(Item("장갑", "바", 22), 200), Leveled(Item("신발", "사", 17), 200), Leveled(Item("망토", "아", 17), 200)])!;
        Assert.Equal(
            [
                "모자: 가(150제, ★22↑) / 마(250제, ★21) None", "신발: 다(★22↑) / 사(★17) Left",
                "장갑: 나(150제, ★17) / 바(200제, ★22↑) Right", "망토: 라(★22↑) / 아(★17) Left",
            ],
            gear.Slots.Select(Line));
    }

    [Fact]
    public void 봉인된_잠재능력과_모르는_등급은_견주지_않는다()
    {
        var gear = Compare(
            [Sealed(Item("모자", "가", 22, "레전드리")), Sealed(Item("장갑", "나", 22, "유니크"), additional: true), Item("신발", "다", 22, "새 등급"), Item("망토", "라", 22, "")],
            [Item("모자", "가", 22, "유니크"), Item("장갑", "나", 22, "유니크", "레어"), Item("신발", "다", 22, "레전드리"), Item("망토", "라", 22, "레어")])!;
        Assert.Equal(
            [
                "모자: 가(★22, 잠재 레전드리 봉인) / 가(★22, 잠재 유니크) None",
                "신발: 다(★22, 잠재 새 등급) / 다(★22, 잠재 레전드리) None",
                "장갑: 나(★22, 잠재 유니크, 에디 봉인) / 나(★22, 잠재 유니크, 에디 레어) None",
                "망토: 라(★22, 잠재 없음) / 라(★22, 잠재 레어↑) Right",
            ],
            gear.Slots.Select(Line));
    }

    [Fact]
    public void 이름이_다른_반지와_펜던트도_강화가_같으면_낮은_부위가_없다()
    {
        // 낀 차례만 다르다. 에디셔널, 추가옵션, 특수 반지 레벨까지 보고 짝을 지어야 한다.
        var gear = Compare(
            [
                Item("반지1", "가", 22, "레전드리", "에픽"), Item("반지2", "나", 22, "레전드리", "유니크"), Item("반지3", "다", ring: 1), Item("반지4", "라", ring: 4),
                Item("펜던트", "마", 22, added: "\"int\":\"50\""), Item("펜던트2", "바", 22, added: "\"int\":\"120\""),
            ],
            [
                Item("반지1", "사", 22, "레전드리", "유니크"), Item("반지2", "아", 22, "레전드리", "에픽"), Item("반지3", "자", ring: 4), Item("반지4", "차", ring: 1),
                Item("펜던트", "카", 22, added: "\"int\":\"120\""), Item("펜던트2", "타", 22, added: "\"int\":\"50\""),
            ])!;
        Assert.Empty(gear.Summaries);
        Assert.Equal(6, gear.Slots.Count);
    }

    [Fact]
    public void 이름이_같은_반지_둘과_모자란_반지도_짝을_짓는다()
    {
        var gear = Compare(
            [Item("반지1", "가", 10), Item("반지2", "가", 22), Item("반지3", "나", ring: 4)],
            [Item("반지1", "가", 22), Item("반지2", "다", 5), Item("반지3", "가", 12), Item("반지4", "라", 17)])!;
        Assert.Equal(
            ["반지: 가(★22) / 가(★22) None", "반지: 가(★10) / 가(★12↑) Right", "반지: 나(4레벨) / 라(★17) None", "반지: 비어 있음() / 다(★5) Right"],
            gear.Slots.Select(Line));
        Assert.Equal(["가람 쪽이 낮은 부위 2곳: 반지 2개"], gear.Summaries);
    }

    [Theory]
    [InlineData("제로", "비숍"), InlineData("데몬어벤져", "비숍"), InlineData("제논", "데몬어벤져"), InlineData("모르는 직업", "비숍")]
    public void 셀_기준이_없는_직업의_무기_추옵은_견주지_않는다(string left, string right)
    {
        var weapon = Weapon("\"attack_power\":\"51\",\"magic_power\":\"51\"", 200, 283);
        var gear = Compare([weapon, weapon.Replace("무기", "보조무기")], [weapon, weapon.Replace("무기", "보조무기")], left, right)!;
        Assert.All(gear.Slots, slot => Assert.Equal(ComparedLead.None, slot.Lead));
    }

    /// <summary>아무렇게나 지은 장비로, 좌우를 바꾸면 결과도 뒤집히고 요약의 수가 목록과 맞는지 본다.</summary>
    [Fact]
    public void 좌우를_바꾸면_결과도_뒤집힌다()
    {
        string[] slots = ["무기", "보조무기", "모자", "상의", "하의", "펜던트", "펜던트2", "반지1", "반지2", "반지3", "반지4", "예비 특수 반지", "새 자리"];
        string?[] grades = [null, "", "레어", "에픽", "유니크", "레전드리", "새 등급"];
        string[] jobs = ["비숍", "히어로", "제논", "제로", "데몬어벤져"];
        var random = new Random(20270102);
        for (var round = 0; round < 500; round++)
        {
            var (left, right, leftJob, rightJob) = (Gear(), Gear(), Pick(jobs), Pick(jobs));
            var (gear, flipped) = (Compare(left, right, leftJob, rightJob), Compare(right, left, rightJob, leftJob));
            if (gear is null || flipped is null)
            {
                Assert.Equal(gear is null, flipped is null);
                continue;
            }
            // 반지끼리의 차례는 왼쪽을 따르므로 차례는 보지 않는다.
            Assert.Equal(gear.Slots.Select(Line).Order(StringComparer.Ordinal), flipped.Slots.Select(slot => Line(new(slot.Slot, slot.Right, slot.Left, Flip(slot.Lead)))).Order(StringComparer.Ordinal));
            foreach (var (name, lead) in new[] { ("가람", ComparedLead.Right), ("나래", ComparedLead.Left) })
            {
                var count = gear.Slots.Count(slot => slot.Lead == lead);
                Assert.Equal(count > 0, gear.Summaries.Any(summary => summary.StartsWith($"{name} 쪽이 낮은 부위 {count}곳: ", StringComparison.Ordinal)));
            }
            Assert.Empty(Compare(left, left, leftJob, leftJob)?.Summaries ?? []);
        }

        string[] Gear() => [.. slots.Where(_ => random.Next(4) > 0).Select(slot =>
        {
            var ring = slot.Contains("반지") && random.Next(3) == 0 ? random.Next(1, 5) : 0;
            return Item(slot, Pick(["가", "나", "다", "라"]), ring > 0 ? 0 : random.Next(4) * 7, ring > 0 ? null : Pick(grades), ring > 0 ? null : Pick(grades),
                Pick(["", "\"int\":\"40\"", "\"str\":\"90\"", "\"int\":\"-5\""]), ring, slot == "상의" && random.Next(2) == 0 ? "한벌옷" : "");
        })];

        T Pick<T>(T[] values) => values[random.Next(values.Length)];

        static ComparedLead Flip(ComparedLead lead) => lead switch { ComparedLead.Left => ComparedLead.Right, ComparedLead.Right => ComparedLead.Left, _ => lead };
    }
}
