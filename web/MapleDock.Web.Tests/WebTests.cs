using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc.Testing;

namespace MapleDock.Web.Tests;

public sealed class WebTests(WebApplicationFactory<Program> factory) : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly HttpClient client = factory.CreateClient();

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    private static string Fixture(string name) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", $"{name}.json"));

    private static string Character(string? basic = null, string? stat = null, string? gear = null) =>
        $$"""{"basic":{{basic ?? Fixture("basic")}},"stat":{{stat ?? Fixture("stat")}},"itemEquipment":{{gear ?? Fixture("item-equipment")}}}""";

    private async Task<(HttpResponseMessage Response, string Text)> Post(string fragment, HttpContent content)
    {
        var response = await client.PostAsync($"/fragments/{fragment}", content, Cancellation);
        return (response, WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync(Cancellation)));
    }

    private Task<(HttpResponseMessage Response, string Text)> Post(string fragment, string json) =>
        Post(fragment, new StringContent(json, Encoding.UTF8, "application/json"));

    [Fact]
    public async Task 캐릭터_목록을_그린다()
    {
        var (response, text) = await Post("characters", Fixture("character-list"));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/html", response.Content.Headers.ContentType?.MediaType);
        Assert.True(response.Headers.CacheControl?.NoStore);
        Assert.Contains("data-character=\"ocid-1\"", text);
        Assert.Contains("시험캐릭터", text);
        Assert.Contains("스카니아 · Lv. 251", text);
    }

    [Fact]
    public async Task 개요와_장비를_그린다()
    {
        var (response, text) = await Post("character", Character());
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        Assert.All(
            ["스카니아 · 나이트로드 · Lv. 251", "길드 시험길드", "경험치 45.678%", "1234만 5678", "시험용 모자 1", "스타포스 11", "잠재 유니크", "에디셔널 에픽"],
            expected => Assert.Contains(expected, text));
        Assert.Equal(25, Regex.Count(text, "class=\"item\""));
    }

    [Fact]
    public async Task 그림은_넥슨_주소만_그린다()
    {
        const string nexon = "https://open.api.nexon.com/static/maplestory/character/look/A";
        var (_, text) = await Post("character", Character(basic: Fixture("basic").Replace("https://example.com/character", nexon)));
        Assert.Contains($"src=\"{nexon}\"", text);
        Assert.DoesNotContain("example.com", text);
    }

    [Fact]
    public async Task 이름에_든_HTML_은_글자로_보인다()
    {
        const string attack = "<img src=x onerror=alert(1)>";
        var responses = new[]
        {
            await client.PostAsync("/fragments/characters", Json(Fixture("character-list").Replace("시험캐릭터", attack).Replace("ocid-1", "'><b>")), Cancellation),
            await client.PostAsync("/fragments/character", Json(Character(
                Fixture("basic").Replace("시험캐릭터", attack), gear: Fixture("item-equipment").Replace("시험용 모자 1", attack))), Cancellation),
        };
        foreach (var response in responses)
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var html = await response.Content.ReadAsStringAsync(Cancellation);
            Assert.Contains("&lt;img src=x onerror=alert(1)&gt;", html);
            Assert.DoesNotContain("<img src=x", html);
            Assert.DoesNotContain("<b>", html);
        }

        static StringContent Json(string json) => new(json, Encoding.UTF8, "application/json");
    }

    [Theory]
    [InlineData("characters", ""), InlineData("characters", "{"), InlineData("characters", "null"), InlineData("characters", "[]"), InlineData("characters", """{"account_list":"없음"}""")]
    [InlineData("character", ""), InlineData("character", "{"), InlineData("character", "null"), InlineData("character", "[]"), InlineData("character", "{}")]
    [InlineData("character", """{"basic":{},"stat":{},"itemEquipment":{}}"""), InlineData("character", """{"basic":1,"stat":null,"itemEquipment":"\ud800"}""")]
    public async Task 형식이_틀리면_400_이다(string fragment, string body)
    {
        var (response, text) = await Post(fragment, body);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("응답을 해석하지 못했습니다.", text);
        Assert.True(response.Headers.Contains("Content-Security-Policy"));
        Assert.True(response.Headers.CacheControl?.NoStore);
    }

    [Fact]
    public async Task UTF8_이_아닌_본문도_400_이다()
    {
        var content = new ByteArrayContent([.. "{\"account_list\":[{\"character_list\":[{\"ocid\":\""u8, 0xFF, .. "\"}]}]}"u8]);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        Assert.Equal(HttpStatusCode.BadRequest, (await Post("characters", content)).Response.StatusCode);
    }

    [Theory]
    [InlineData("text/plain"), InlineData("application/x-www-form-urlencoded"), InlineData(null)]
    public async Task JSON_이_아니면_받지_않는다(string? type)
    {
        var content = new ByteArrayContent(Encoding.UTF8.GetBytes(Fixture("character-list")));
        content.Headers.ContentType = type is null ? null : new MediaTypeHeaderValue(type);
        Assert.Equal(HttpStatusCode.UnsupportedMediaType, (await Post("characters", content)).Response.StatusCode);
    }

    [Theory]
    [InlineData(Fragments.MaxBody, HttpStatusCode.OK), InlineData(Fragments.MaxBody + 1, HttpStatusCode.RequestEntityTooLarge)]
    public async Task 본문_크기를_제한한다(int size, HttpStatusCode expected)
    {
        var body = """{"account_list":[]}""".PadRight(size);
        Assert.Equal(expected, (await Post("characters", body)).Response.StatusCode);

        using var chunked = new HttpRequestMessage(HttpMethod.Post, "/fragments/characters") { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        chunked.Headers.TransferEncodingChunked = true;
        Assert.Equal(expected, (await client.SendAsync(chunked, Cancellation)).StatusCode);
    }

    [Theory]
    [InlineData(Fragments.MaxObjects, HttpStatusCode.OK), InlineData(Fragments.MaxObjects + 1, HttpStatusCode.RequestEntityTooLarge)]
    public async Task 묶음_수를_제한한다(int count, HttpStatusCode expected)
    {
        // 바깥 묶음까지 세어 count 개다.
        var accounts = string.Join(',', Enumerable.Repeat("{}", count - 1));
        Assert.Equal(expected, (await Post("characters", $$"""{"account_list":[{{accounts}}]}""")).Response.StatusCode);
    }

    [Theory]
    [InlineData("/", HttpStatusCode.OK), InlineData("/app.js", HttpStatusCode.OK), InlineData("/app.css", HttpStatusCode.OK)]
    [InlineData("/none", HttpStatusCode.NotFound)]
    public async Task 모든_응답에_보안_헤더가_있다(string path, HttpStatusCode expected)
    {
        var response = await client.GetAsync(path, Cancellation);
        Assert.Equal(expected, response.StatusCode);
        Assert.Equal(
            "default-src 'none'; script-src 'self'; style-src 'self'; connect-src 'self' https://open.api.nexon.com; img-src https://open.api.nexon.com; "
            + "form-action 'none'; base-uri 'none'; frame-ancestors 'none'",
            Assert.Single(response.Headers.GetValues("Content-Security-Policy")));
        Assert.Equal("nosniff", Assert.Single(response.Headers.GetValues("X-Content-Type-Options")));
        Assert.Equal("no-referrer", Assert.Single(response.Headers.GetValues("Referrer-Policy")));
    }

    /// <summary>스크립트가 돌지 않으면 폼이 그대로 제출된다. 이름이 없는 입력칸은 실리지 않는다.</summary>
    [Fact]
    public async Task 키_입력칸은_폼으로_나가지_않는다()
    {
        var html = await client.GetStringAsync("/", Cancellation);
        var input = Assert.Single(Regex.Matches(html, "<input[^>]*>")).Value;
        Assert.Contains("type=\"password\"", input);
        Assert.Contains("autocomplete=\"off\"", input);
        Assert.DoesNotMatch(@"\sname\s*=", input);
        Assert.DoesNotMatch("<(script(?![^>]*src=)|style)|\\sstyle=|\\son[a-z]+=", html);
    }
}
