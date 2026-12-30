using System.Net;
using System.Text;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace MapleDock.Web.Tests;

/// <summary>앞단의 비밀값을 정해 두면 그것을 붙인 요청만 받는다. 방문자를 가르는 것은 LookupTests 에 있다.</summary>
public sealed class FrontGateTests
{
    private static readonly string Secret = new('s', FrontGate.MinSecret);

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    private static WebApplicationFactory<Program> Open(string? secret) => new WebApplicationFactory<Program>().WithWebHostBuilder(host =>
    {
        host.UseSetting("DefaultKey:ApiKey", "dummy-default-key");
        // null 을 넘기면 빈 글자가 된다.
        if (secret is not null) host.UseSetting("Front:Secret", secret);
    });

    private static async Task<HttpResponseMessage> Send(WebApplicationFactory<Program> factory, string address, params string[] secrets)
    {
        using var request = new HttpRequestMessage(address.StartsWith("/fragments/") ? HttpMethod.Post : HttpMethod.Get, address);
        if (request.Method == HttpMethod.Post) request.Content = new StringContent("""{"account_list":[]}""", Encoding.UTF8, "application/json");
        if (secrets.Length > 0) request.Headers.Add(FrontGate.Secret, secrets);
        return await factory.CreateClient().SendAsync(request, Cancellation);
    }

    /// <summary>worker.js 는 이 상수를 읽지 못해 글자로 적는다. 그쪽은 edge.test.mjs 가 본다.</summary>
    [Fact]
    public void 머리글의_이름은_앞단이_적은_것과_같다() =>
        Assert.Equal(("X-Front-Secret", "X-Front-Visitor"), (FrontGate.Secret, FrontGate.Visitor));

    /// <summary>파일, 모듈의 폴더, 화면, 조각, 넥슨을 대신 부르는 길, 없는 주소.</summary>
    [Theory]
    [InlineData("/", HttpStatusCode.OK), InlineData("/notices", HttpStatusCode.OK), InlineData("/app.js", HttpStatusCode.OK), InlineData("/m/0123456789abcdef/app.js", HttpStatusCode.OK)]
    [InlineData("/fragments/characters", HttpStatusCode.OK), InlineData("/nexon/none", HttpStatusCode.Forbidden), InlineData("/none", HttpStatusCode.NotFound)]
    public async Task 비밀값이_같아야_받는다(string address, HttpStatusCode expected)
    {
        await using var factory = Open(Secret);
        foreach (var wrong in new string[][] { [], [""], [Secret[1..]], [$"{Secret}s"], [$"{Secret[1..]}S"], [Secret, Secret] })
        {
            var refused = await Send(factory, address, wrong);
            Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
            Assert.Empty(await refused.Content.ReadAsByteArrayAsync(Cancellation));
            // 다른 무엇보다 먼저 끝난다.
            Assert.False(refused.Headers.Contains("Content-Security-Policy"));
        }
        var passed = await Send(factory, address, Secret);
        Assert.Equal(expected, passed.StatusCode);
        Assert.True(passed.Headers.Contains("Content-Security-Policy"));

        await using var open = Open(null);
        Assert.Equal(expected, (await Send(open, address)).StatusCode);
    }

    [Theory]
    [InlineData(""), InlineData("0123456789012345678901234567890")]
    public void 짧은_비밀값으로는_뜨지_않고_값을_적지_않는다(string secret)
    {
        using var factory = Open(secret);
        var error = Assert.Throws<InvalidOperationException>(factory.CreateClient);
        Assert.Equal("Front:Secret 이 32자보다 짧습니다.", error.Message);
    }
}
