using System.Net;
using System.Text;
using Microsoft.AspNetCore.Mvc.Testing;

namespace MapleDock.Web.Tests;

/// <summary>장비 탭의 매물 추옵 계산. 셈의 규칙은 데스크톱의 AdditionalGradeTests 가 본다.</summary>
public sealed class ListingTests(WebApplicationFactory<Program> factory) : FragmentTests(factory)
{
    private Task<(HttpResponseMessage Response, string Text)> Grade(string listing) => Post("listing", new StringContent(listing, Encoding.UTF8, "application/json"));

    [Theory]
    [InlineData("""{"job":"메르세데스","stat":60,"power":5,"all-stat":5}""", "추가옵션 130급", "DEX 1 = 1급, 공격력 1 = 4급, 올스탯 1% = 10급", null)]
    [InlineData("""{"job":"비숍","stat":60,"power":5,"current":100}""", "추가옵션 80급", "INT 1 = 1급, 마력 1 = 4급", "고른 장비(100급)보다 20급 낮습니다.")]
    [InlineData("""{"job":"비숍","stat":60,"power":5,"current":50}""", "추가옵션 80급", "INT 1 = 1급", "고른 장비(50급)보다 30급 높습니다.")]
    [InlineData("""{"job":"비숍","stat":80,"current":80}""", "추가옵션 80급", "INT 1 = 1급", "고른 장비(80급)와 같습니다.")]
    [InlineData("""{"job":"비숍","is-weapon":true,"level":200,"basic":283,"added":136,"current":80}""", "추가옵션 2추", "마력 +136 기준", null)]
    [InlineData("""{"job":"비숍","is-weapon":true,"level":200,"basic":283,"added":135}""", null, "160제와 200제 무기의 표에 없는 값입니다", null)]
    [InlineData("""{"job":"제로","is-weapon":true,"level":200,"basic":283,"added":136}""", null, "제로의 무기는 추를 셀 기준이 없습니다", null)]
    public async Task 급과_기준과_고른_장비와의_차이를_적는다(string listing, string? title, string basis, string? comparison)
    {
        var (response, text) = await Grade(listing);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(title is null ? [] : [title], Values(text, "class=\"erda-amount listing-grade additional\">([^<]*)<"));
        Assert.Contains(basis, text);
        if (comparison is null) Assert.DoesNotContain("고른 장비", text);
        else Assert.Contains(comparison, text);
    }

    [Theory]
    [InlineData(""), InlineData("null"), InlineData("[]"), InlineData("""{"job":"비숍","stat":"많이"}"""), InlineData("""{"job":"비숍","stat":99999999999}""")]
    public async Task 읽을_수_없는_본문은_거절한다(string listing) => Assert.Equal(HttpStatusCode.BadRequest, (await Grade(listing)).Response.StatusCode);

    [Theory]
    [InlineData("비숍", "int", "magic", "추가 마력"), InlineData("나이트로드", "luk", "attack", "추가 공격력")]
    public async Task 직업이_쓰는_옵션을_묻는다(string job, string stat, string attack, string label)
    {
        var text = await Gear($$"""{"character_class":"{{job}}","item_equipment":[]}""");
        Assert.Contains($"data-job=\"{job}\" data-stat=\"{stat}\" data-attack=\"{attack}\"", text);
        Assert.Contains(label, text);
    }

    [Theory]
    [InlineData("\"제논\""), InlineData("\"데몬어벤져\""), InlineData("\"모르는직업\""), InlineData("null")]
    public async Task 셀_기준이_없는_직업에는_없다(string job) => Assert.DoesNotContain("매물 추옵 계산", await Gear($$"""{"character_class":{{job}},"item_equipment":[]}"""));

    private async Task<string> Gear(string gear)
    {
        var (response, text) = await Post("equipment", Responses(("item-equipment", gear)));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return text;
    }
}
