using MapleDock.Core.Models;

namespace MapleDock.Tests;

public class CharacterComparisonTests
{
    private static ComparedCharacter Character(string name, string job, (string, string)[]? stats = null, HexaMatrix? hexa = null) => new(
        new CharacterBasic(name, "-", job, 280, null, null, null, null), stats is null ? null : new CharacterStat([.. stats.Select(stat => new CharacterStat.Stat(stat.Item1, stat.Item2))]), null, hexa);

    private static ComparedRow Row(CharacterComparison comparison, string label) => comparison.Sections.SelectMany(section => section.Rows).Single(row => row.Label == label);

    [Fact]
    public void 높은_쪽을_가리고_같으면_가리지_않는다()
    {
        var comparison = CharacterComparison.Of(
            Character("가람", "비숍", [("전투력", "120000000"), ("INT", "50000"), ("공격력", "3000"), ("마력", "9000"), ("방어율 무시", "94.12")]),
            Character("나래", "비숍", [("전투력", "60000000"), ("INT", "52000"), ("공격력", "2000"), ("마력", "9000"), ("방어율 무시", "95")]));
        Assert.Equal("가람의 전투력이 2배 높습니다", comparison.Headline);
        Assert.Equal(new("전투력", "1억 2000만", "6000만", ComparedLead.Left), Row(comparison, "전투력"));
        Assert.Equal(new("주스탯", "INT 50,000", "INT 52,000", ComparedLead.Right), Row(comparison, "주스탯"));
        Assert.Equal(new("공격력·마력", "9,000", "9,000", ComparedLead.None), Row(comparison, "공격력·마력"));
        Assert.Equal(new("방어율 무시", "94.12%", "95%", ComparedLead.Right), Row(comparison, "방어율 무시"));
        Assert.Equal(new("레벨", "280", "280", ComparedLead.None), Row(comparison, "레벨"));
    }

    [Fact]
    public void 주스탯이_다르면_높고_낮음을_말하지_않는다()
    {
        var comparison = CharacterComparison.Of(
            Character("가람", "제논", [("STR", "20000"), ("DEX", "20000"), ("LUK", "20000")]), Character("나래", "데몬어벤져", [("HP", "500000")]));
        Assert.Equal(new("주스탯", "STR·DEX·LUK 60,000", "HP 500,000", ComparedLead.None), Row(comparison, "주스탯"));
        Assert.Null(comparison.Headline);
    }

    [Fact]
    public void 받지_못한_것은_없는_것과_다르게_적는다()
    {
        var comparison = CharacterComparison.Of(
            Character("가람", "비숍"),
            Character("나래", "비숍", hexa: new([new("가", 12, 0, "스킬 코어", []), new("나", 20, 0, "스킬 코어", [])])));
        Assert.Equal(new("스킬 코어", "-", "20 · 12", ComparedLead.None), Row(comparison, "스킬 코어"));
        Assert.Equal("없음", Row(comparison, "공용 코어").Right);
        Assert.Equal(("-", "-"), (Row(comparison, "세트").Left, Row(comparison, "전투력").Right));
    }

    [Fact]
    public void 전투력이_거의_같으면_비슷하다고_한다() => Assert.Equal("전투력이 비슷합니다", CharacterComparison.Of(
        Character("가람", "비숍", [("전투력", "10000000")]), Character("나래", "비숍", [("전투력", "10400000")])).Headline);

    [Fact]
    public void 탭은_여섯이고_화면_열은_모두_한_번씩_들어_있다()
    {
        Assert.Equal(["개요", "장비", "스킬", "세팅", "성장", "일정"], CharacterTabs.All.Select(group => group.Title));
        Assert.Equal(
            Enum.GetNames<MapleDock.App.Characters.CharacterPage>().Select(name => name.ToLowerInvariant()).Order(),
            CharacterTabs.All.SelectMany(group => group.Pages).Select(page => page.Page).Order());
        Assert.Equal("장비", CharacterTabs.Of("expiration").Title);
    }
}
