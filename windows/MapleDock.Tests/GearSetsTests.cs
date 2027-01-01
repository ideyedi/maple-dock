using MapleDock.Core.Models;
using MapleDock.Core.OpenApi;

namespace MapleDock.Tests;

public class GearSetsTests
{
    private const string Absolab = "모자:앱솔랩스 시프캡, 상의:앱솔랩스 시프수트, 신발:앱솔랩스 시프슈즈, 장갑:앱솔랩스 시프글러브, 망토:앱솔랩스 시프케이프, 어깨장식:앱솔랩스 시프숄더";
    private const string RootAbyss = "상의:이글아이 어쌔신셔츠, 하의:트릭스터 어쌔신팬츠";

    /// <param name="gear">`자리:이름` 을 쉼표로 이은 것.</param>
    private static ItemEquipment Preset(string gear, string fields = "") => Endpoint.Character(CharacterResource.ItemEquipment, "a").Decode(Stub.Utf8($$"""
        {"preset_no":1,"item_equipment":[],"item_equipment_preset_1":[{{string.Join(',', gear.Split(", ", StringSplitOptions.RemoveEmptyEntries).Select(item => item.Split(':')).Select(item =>
            $$"""{"item_equipment_slot":"{{item[0]}}","item_equipment_part":"부위","item_name":"{{item[1]}}"{{fields}}}"""))}}]}
        """));

    private static string Sets(string gear, string fields = "") => Preset(gear, fields).SetsText(1).Replace('\u00A0', ' ');

    private const string None = "맞춘 세트가 없습니다.";

    [Theory]
    [InlineData(Absolab, "앱솔랩스 6세트")]
    [InlineData($"{Absolab}, 무기:앱솔랩스 리벤지가즈", "앱솔랩스 7세트")]
    [InlineData("모자:아케인셰이드 시프햇, 무기:아케인셰이드 가즈", "아케인셰이드 2세트")]
    [InlineData($"모자:하이네스 어쌔신보닛, {RootAbyss}, 무기:파프니르 리스크홀더", "루타비스 4세트")]
    [InlineData("모자:에테르넬 시프반다나, 상의:에테르넬 시프셔츠, 하의:에테르넬 시프팬츠, 어깨장식:에테르넬 시프숄더, 신발:에테르넬 시프부츠, 장갑:에테르넬 시프글러브, 망토:에테르넬 시프케이프, 무기:데스티니 가즈", "에테르넬 8세트")]
    // 많이 맞춘 것이 앞이다.
    [InlineData("귀고리:에스텔라 이어링, 얼굴장식:트와일라이트 마크, 눈장식:마력이 깃든 안대, 벨트:몽환의 벨트, 펜던트:고통의 근원", "칠흑 3세트 · 여명 2세트")]
    [InlineData("얼굴장식:루즈 컨트롤 머신 마크, 눈장식:마력이 깃든 안대, 귀고리:커맨더 포스 이어링, 반지1:거대한 공포, 펜던트:고통의 근원, 벨트:몽환의 벨트, 뱃지:창세의 뱃지, 기계 심장:컴플리트 언더컨트롤, 포켓 아이템:저주받은 적의 마도서, 엠블렘:미트라의 분노 : 도적", "칠흑 10세트")]
    [InlineData("훈장:칠요의 몬스터파커, 뱃지:칠요의 뱃지", "칠요 2세트")]
    [InlineData("반지1:마이스터링, 귀고리:마이스터 이어링", "마이스터 2세트")]
    [InlineData("반지1:마이스터 링, 귀고리:마이스터 이어링, 어깨장식:마이스터 숄더", "마이스터 3세트")]
    public void 이름으로_세트를_센다(string gear, string expected) => Assert.Equal(expected, Sets(gear));

    [Fact]
    public void 첫_효과가_나오기_전이면_적지_않는다()
    {
        Assert.Equal(None, Sets("무기:앱솔랩스 리벤지가즈, 모자:시험 모자"));
        // 보스 장신구의 첫 효과는 3개부터다.
        Assert.Equal(None, Sets("얼굴장식:응축된 힘의 결정석, 눈장식:파풀라투스 마크"));
        Assert.Equal("보스 장신구 3세트", Sets("얼굴장식:응축된 힘의 결정석, 눈장식:파풀라투스 마크, 포켓 아이템:영생의 돌"));
    }

    [Fact]
    public void 한_부위는_한_번만_센다()
    {
        const string two = "얼굴장식:응축된 힘의 결정석, 눈장식:파풀라투스 마크";
        Assert.Equal("보스 장신구 4세트", Sets($"{two}, 반지1:실버블라썸 링, 반지2:가디언 엔젤 링, 펜던트:도미네이터 펜던트, 펜던트2:매커네이터 펜던트"));
        // 여명의 반지는 이름에 가디언 엔젤 링이 들어가도 보스 장신구가 아니다.
        Assert.Equal(None, Sets($"{two}, 반지1:여명의 가디언 엔젤 링"));
        // 광휘의 반지 둘은 따로 센다.
        Assert.Equal("광휘 2세트", Sets("반지1:근원의 속삭임, 반지2:황홀한 악몽"));
    }

    [Fact]
    public void 럭키_아이템은_셋_이상_맞춘_세트에_하나만_더한다()
    {
        const string three = "신발:앱솔랩스 시프슈즈, 장갑:앱솔랩스 시프글러브, 망토:앱솔랩스 시프케이프";
        Assert.Equal("앱솔랩스 4세트", Sets($"{three}, 무기:제네시스 가즈"));
        Assert.Equal("앱솔랩스 4세트", Sets($"{three}, 모자:카오스 벨룸의 헬름"));
        Assert.Equal("앱솔랩스 4세트", Sets($"{three}, 모자:카오스 벨룸의 헬름, 무기:제네시스 가즈"));
        // 둘뿐이면 들어가지 않는다.
        Assert.Equal("루타비스 2세트", Sets($"{RootAbyss}, 무기:제네시스 가즈"));
        // 모든 세트에 함께 들어간다.
        Assert.Equal("앱솔랩스 5세트 · 루타비스 4세트", Sets($"{three}, 어깨장식:앱솔랩스 시프숄더, {RootAbyss}, 무기:파프니르 리스크홀더, 모자:카오스 벨룸의 헬름"));
        // 무기와 모자 자리가 없는 세트에는 들어가지 않는다.
        Assert.Equal("보스 장신구 3세트", Sets("얼굴장식:응축된 힘의 결정석, 눈장식:파풀라투스 마크, 포켓 아이템:영생의 돌, 무기:제네시스 가즈"));
        // 에테르넬에는 럭키 아이템이 아니어도 제 무기로 들어간다.
        Assert.Equal("에테르넬 2세트", Sets("모자:에테르넬 시프반다나, 무기:제네시스 가즈"));
    }

    [Fact]
    public void 기간이_끝난_장비는_세지_않는다() =>
        Assert.Equal(None, Sets("얼굴장식:루즈 컨트롤 머신 마크, 기계 심장:블랙 하트", ""","date_expire":"expired" """));

    [Fact]
    public void 뺀_것을_알린다()
    {
        Assert.Equal("이벤트 세트는 빼고 셌습니다.", Preset(Absolab).SetsNote(1));
        // 제로의 무기는 주문서로 고른 세트에 들어가 이름으로 가릴 수 없다.
        Assert.Equal("제로 무기와 이벤트 세트는 빼고 셌습니다.", Preset("무기:라즐리 9형").SetsNote(1));
        Assert.Equal("이벤트 세트는 빼고 셌습니다.", Preset("무기:제네시스 라즐리").SetsNote(1));
        // 비어 있는 프리셋에는 아무 말도 하지 않는다.
        Assert.Equal(("", ""), (Preset(Absolab).SetsText(2), Preset(Absolab).SetsNote(2)));
    }
}
