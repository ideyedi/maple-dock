using System.Net;
using System.Text.Json;
using MapleDock.App.Settings;
using MapleDock.App.Update;
using MapleDock.Core.Update;

namespace MapleDock.Tests;

public class UpdateTests : StoreTests
{
    private const string Pages = "https://github.com/ideyedi/maple-dock/releases/";

    [Theory]
    [InlineData("1.2.3"), InlineData("V1.2.3"), InlineData("v1.2"), InlineData("v1.2.3.4"), InlineData("v1.2.3-beta"), InlineData("v1..3")]
    [InlineData("v1.2."), InlineData("v1.+2.3"), InlineData("v1.2.3\n"), InlineData("v1.2.99999999999999999999"), InlineData("v"), InlineData("")]
    public void 형식이_다른_태그는_무시한다(string tag) => Assert.Null(AppRelease.Parse(tag, Pages + "tag/v1.2.3"));

    [Theory]
    [InlineData("https://example.com/ideyedi/maple-dock/releases/tag/v1.1.0")]
    [InlineData("https://github.com.example.com/ideyedi/maple-dock/releases/tag/v1.1.0")]
    [InlineData("https://github.com/someone/maple-dock/releases/tag/v1.1.0")]
    [InlineData("https://github.com/ideyedi/maple-dock/releases/../../../someone")]
    [InlineData("https://github.com/ideyedi/maple-dock/releases/%2e%2e/%2E%2E/other")]
    [InlineData("http://github.com/ideyedi/maple-dock/releases/tag/v1.1.0")]
    [InlineData("file:///C:/Windows")]
    public void 이_리포의_릴리스_페이지가_아니면_받지_않는다(string page) => Assert.Null(AppRelease.Parse("v1.1.0", page));

    [Fact]
    public async Task 목록_순서와_상관없이_가장_높은_버전을_고른다()
    {
        var release = await Latest(Entry("v1.9.0"), Entry("v1.10.0"), Entry("v1.2.0"), Entry("nightly"));
        Assert.Equal((new Version(1, 10, 0), Pages + "tag/v1.10.0"), (release?.Version, release?.Page.AbsoluteUri));
    }

    [Fact]
    public async Task 초안과_시험판과_다른_플랫폼은_뺀다()
    {
        var release = await Latest(
            Entry("v5.0.0", draft: true), Entry("v4.0.0", prerelease: true), Entry("v3.0.0", assets: ["MapleDock-mac.zip"]),
            Entry("v2.0.0", assets: []), Entry("v1.1.0", assets: ["MapleDock-mac.zip", "MapleDock-win-x64.zip"]));
        Assert.Equal(new Version(1, 1, 0), release?.Version);
        Assert.Null(await Latest());
    }

    [Fact]
    public async Task 앱_이름만_보낸다()
    {
        var server = new FakeGitHub(HttpStatusCode.OK, "[]");
        await new ReleaseChecker("MapleDock-win", server).LatestAsync();
        Assert.Equal("https://api.github.com/repos/ideyedi/maple-dock/releases?per_page=20", server.Sent?.RequestUri?.AbsoluteUri);
        var header = Assert.Single(server.Sent!.Headers);
        Assert.Equal(("User-Agent", "MapleDock"), (header.Key, Assert.Single(header.Value)));
        Assert.Null(server.Sent.Content);
    }

    [Fact]
    public async Task 호출_제한이나_깨진_응답은_실패다()
    {
        await Assert.ThrowsAsync<HttpRequestException>(new ReleaseChecker("MapleDock-win", new FakeGitHub(HttpStatusCode.Forbidden, "{}")).LatestAsync);
        await Assert.ThrowsAsync<JsonException>(new ReleaseChecker("MapleDock-win", new FakeGitHub(HttpStatusCode.OK, "{}")).LatestAsync);
        await Assert.ThrowsAsync<JsonException>(new ReleaseChecker("MapleDock-win", new FakeGitHub(HttpStatusCode.OK, "[{}]")).LatestAsync);
    }

    [Fact]
    public async Task 자동_확인은_실패해도_하루_한_번이고_조용하다()
    {
        var calls = 0;
        Task<AppRelease?> Fail() { calls++; return Task.FromException<AppRelease?>(new HttpRequestException()); }
        var update = new UpdateModel(new Version(1, 0, 0), AppSettings.Load(File), Fail);
        await update.CheckAutomaticallyAsync();
        await update.CheckAutomaticallyAsync();
        await new UpdateModel(new Version(1, 0, 0), AppSettings.Load(File), Fail).CheckAutomaticallyAsync();
        Assert.Equal(1, calls);
        Assert.Null(update.Result);

        await update.CheckCommand.ExecuteAsync(null);
        Assert.Equal((2, "확인하지 못했습니다"), (calls, update.Result));

        var settings = AppSettings.Load(File);
        settings.UpdateCheckedOn = settings.UpdateCheckedOn!.Value.AddDays(-1);
        await new UpdateModel(new Version(1, 0, 0), settings, Fail).CheckAutomaticallyAsync();
        Assert.Equal(3, calls);
    }

    [Fact]
    public async Task 찾은_버전은_다시_켜도_보이고_앱을_올리면_사라진다()
    {
        var release = AppRelease.Parse("v1.1.0", Pages + "tag/v1.1.0");
        Task<AppRelease?> Found() => Task.FromResult(release);
        var update = new UpdateModel(new Version(1, 0, 0), AppSettings.Load(File), Found);
        await update.CheckCommand.ExecuteAsync(null);
        Assert.Equal(("새 버전 1.1.0", null), (update.AvailableText, update.Result));
        Assert.Equal(release, new UpdateModel(new Version(1, 0, 0), AppSettings.Load(File), Found).Available);

        var updated = new UpdateModel(new Version(1, 1, 0), AppSettings.Load(File), Found);
        Assert.Null(updated.Available);
        await updated.CheckCommand.ExecuteAsync(null);
        Assert.Equal("최신 버전입니다", updated.Result);
    }

    private static Task<AppRelease?> Latest(params string[] entries) =>
        new ReleaseChecker("MapleDock-win", new FakeGitHub(HttpStatusCode.OK, $"[{string.Join(',', entries)}]")).LatestAsync();

    private static string Entry(string tag, bool draft = false, bool prerelease = false, string[]? assets = null) => JsonSerializer.Serialize(new
    {
        tag_name = tag,
        html_url = Pages + "tag/" + tag,
        draft,
        prerelease,
        assets = (assets ?? ["MapleDock-win-x64.zip"]).Select(name => new { name }),
    });

    private sealed class FakeGitHub(HttpStatusCode status, string body) : HttpMessageHandler
    {
        public HttpRequestMessage? Sent { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Sent = request;
            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body) });
        }
    }
}
