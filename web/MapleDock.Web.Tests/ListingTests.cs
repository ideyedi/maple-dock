using System.Net;
using System.Text;
using Microsoft.AspNetCore.Mvc.Testing;

namespace MapleDock.Web.Tests;

/// <summary>도구의 매물 추옵 계산. 셈의 규칙은 데스크톱의 AdditionalGradeTests 가 본다.</summary>
public sealed class ListingTests(WebApplicationFactory<Program> factory) : FragmentTests(factory)
{
    private Task<(HttpResponseMessage Response, string Text)> Grade(string listing) => Post("listing", new StringContent(listing, Encoding.UTF8, "application/json"));

    [Theory]
    [InlineData("""{"main":"dex","stat":60,"power":5,"all-stat":5}""", "추가옵션 130급", "DEX 1 = 1급, 공격력 1 = 4급, 올스탯 1% = 10급")]
    [InlineData("""{"main":"int","stat":60,"power":5}""", "추가옵션 80급", "INT 1 = 1급, 마력 1 = 4급")]
    [InlineData("""{"main":"int","is-weapon":true,"level":200,"basic":283,"added":136}""", "추가옵션 2추", "마력 +136 기준")]
    [InlineData("""{"main":"str","is-weapon":true,"level":200,"basic":283,"added":135}""", null, "160제와 200제 무기의 표에 없는 값입니다")]
    [InlineData("""{"main":"str","is-weapon":true,"level":200}""", null, "160제와 200제 무기의 표에 없는 값입니다")]
    [InlineData("""{"main":"str","is-weapon":true,"level":200,"basic":283,"added":0}""", null, ">공격력 추가옵션이 없습니다.<")]
    [InlineData("""{"main":"int","is-weapon":true,"level":200,"basic":283,"added":0}""", null, ">마력 추가옵션이 없습니다.<")]
    public async Task 급과_기준을_적는다(string listing, string? title, string basis)
    {
        var (response, text) = await Grade(listing);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(title is null ? [] : [title], Values(text, "class=\"erda-amount listing-grade additional\">([^<]*)<"));
        Assert.Contains(basis, text);
    }

    [Theory]
    [InlineData(""), InlineData("null"), InlineData("[]"), InlineData("""{"main":"int","stat":"많이"}"""), InlineData("""{"main":"int","stat":99999999999}""")]
    [InlineData("""{"stat":60}"""), InlineData("""{"main":"armor","stat":60}"""), InlineData("""{"main":0,"stat":60}""")]
    public async Task 읽을_수_없는_본문은_거절한다(string listing) => Assert.Equal(HttpStatusCode.BadRequest, (await Grade(listing)).Response.StatusCode);

    [Fact]
    public async Task 주스탯마다_쓰는_공격력을_적어_둔다()
    {
        var html = await client.GetStringAsync("/", Cancellation);
        Assert.Equal(["str", "dex", "int", "luk"], Values(html, "data-main=\"([^\"]*)\""));
        Assert.Equal(["attack", "attack", "magic", "attack"], Values(html, "data-attack=\"([^\"]*)\""));
    }

    /// <summary>급과 추는 게임에 없는 말이라 누구의 기준인지 함께 보인다.</summary>
    [Fact]
    public async Task 유저들이_쓰는_기준이라고_적는다()
    {
        var html = WebUtility.HtmlDecode(await client.GetStringAsync("/", Cancellation));
        Assert.Contains("유저들이 쓰는 기준", html[html.IndexOf("id=\"listing\"", StringComparison.Ordinal)..]);
    }

    /// <summary>보던 캐릭터의 주스탯을 먼저 고르게 카드에 적는다.</summary>
    [Theory]
    [InlineData("비숍", "int"), InlineData("나이트로드", "luk"), InlineData("제논", null), InlineData("데몬어벤져", null), InlineData("모르는직업", null)]
    public async Task 카드에_직업의_주스탯을_적는다(string job, string? main)
    {
        var (_, text) = await Post("characters", new StringContent($$"""{"account_list":[{"character_list":[{"ocid":"0","character_name":"시험","world_name":"루나","character_class":"{{job}}","character_level":260}]}]}""", Encoding.UTF8, "application/json"));
        Assert.Equal(main is null ? [] : [main], Values(text, "data-main=\"([^\"]*)\""));
    }
}
