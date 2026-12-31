using System.Collections.Concurrent;
using System.IO.Compression;
using System.Net;
using System.Reflection;
using System.Text.RegularExpressions;
using MapleDock.Core.Models;
using MapleDock.Core.OpenApi;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Endpoint = MapleDock.Core.OpenApi.Endpoint;

namespace MapleDock.Web.Tests;

/// <summary>키 없는 방문자의 길(/nexon). 넥슨은 이 컴퓨터에 띄운 가짜 서버가 대신한다.</summary>
public sealed class LookupTests : IAsyncLifetime
{
    private const string Key = "dummy-default-key";
    /// <summary>키의 뒷부분이 든 ocid.</summary>
    private const string Ocid = "0123456789abcdef-default-key";
    private static readonly OcidSeal Seal = new(ApiKey.Parse(Key)!);
    /// <summary>브라우저가 받는 것.</summary>
    private static readonly string Sealed = Seal.Seal(Ocid);
    /// <summary>무엇을 불러도 되는 시험에서 부르는 것.</summary>
    private static readonly string Basic = $"/nexon/character/basic?ocid={Sealed}", Stat = $"/nexon/character/stat?ocid={Sealed}";

    private readonly Clock clock = new();
    private readonly Logs logs = new();
    /// <summary>가짜 넥슨이 받은 주소와 키.</summary>
    private readonly ConcurrentQueue<(string Address, string? Key)> received = [];
    private readonly List<IDisposable> opened = [];
    private WebApplication nexon = null!;
    private Func<HttpContext, Task> answer = context => context.Response.WriteAsync($$"""{"ocid":"{{Ocid}}"}""");

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    private sealed class Clock : TimeProvider
    {
        public TimeSpan Passed { get; set; }
        /// <summary>한국 시각의 정오.</summary>
        public override DateTimeOffset GetUtcNow() => new DateTimeOffset(2026, 12, 30, 3, 0, 0, TimeSpan.Zero) + Passed;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => Passed.Ticks;
    }

    private sealed class Logs : ILoggerProvider, ILogger
    {
        public ConcurrentQueue<string> Lines { get; } = [];
        public ILogger CreateLogger(string categoryName) => this;
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) => Lines.Enqueue($"{formatter(state, exception)} {exception}");
        public void Dispose() { }
    }

    public async ValueTask InitializeAsync()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        nexon = builder.Build();
        nexon.Run(context =>
        {
            received.Enqueue(($"{context.Request.Path}{context.Request.QueryString}", context.Request.Headers["x-nxopen-api-key"]));
            return answer(context);
        });
        await nexon.StartAsync(Cancellation);
    }

    public async ValueTask DisposeAsync()
    {
        opened.ForEach(item => item.Dispose());
        await nexon.DisposeAsync();
    }

    private WebApplicationFactory<Program> Open(params (string Name, string Value)[] settings)
    {
        var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(host =>
        {
            foreach (var (name, value) in new[] { ("ApiKey", Key), ("Address", $"{nexon.Urls.Single()}/maplestory/v1/"), ("PerSecond", "1000") }.Concat(settings)) host.UseSetting($"DefaultKey:{name}", value);
            host.ConfigureTestServices(services => services.AddSingleton<TimeProvider>(clock).AddSingleton<ILoggerProvider>(logs));
        });
        opened.Add(factory);
        return factory;
    }

    private static async Task<(HttpResponseMessage Response, string Body)> Get(HttpClient client, string address, string? site = "same-origin", string? forwarded = null, bool isApp = false)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, address);
        if (site is not null) request.Headers.Add("Sec-Fetch-Site", site);
        if (forwarded is not null) request.Headers.Add("X-Forwarded-For", forwarded);
        if (isApp) request.Headers.Add("X-MapleDock-App", "1");
        var response = await client.SendAsync(request, Cancellation);
        return (response, await response.Content.ReadAsStringAsync(Cancellation));
    }

    private static string? NameOf(string body) => System.Text.Json.Nodes.JsonNode.Parse(body)!["error"]!["name"]!.GetValue<string>();

    private static string Named(string name) => $"/nexon/id?character_name={Uri.EscapeDataString(name)}";

    [Theory]
    [InlineData(null), InlineData(""), InlineData(" ")]
    public async Task 기본_키가_없으면_길도_표시도_없다(string? key)
    {
        await using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(host => host.UseSetting("DefaultKey:ApiKey", key));
        using var client = factory.CreateClient();
        var (response, body) = await Get(client, Named("시험"));
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Empty(body);
        Assert.DoesNotContain("data-lookup", await client.GetStringAsync("/", Cancellation));
        Assert.Empty(received);
    }

    /// <summary>표시 하나 말고는 화면이 같다.</summary>
    [Fact]
    public async Task 기본_키가_있으면_첫_화면에_표시가_붙는다()
    {
        await using var off = new WebApplicationFactory<Program>();
        var html = await Open().CreateClient().GetStringAsync("/", Cancellation);
        Assert.Matches($"<body[^>]* data-lookup=\"{Seal.Id}\">", html);
        Assert.Equal(await off.CreateClient().GetStringAsync("/", Cancellation), html.Replace($" data-lookup=\"{Seal.Id}\">", ">"));
        Assert.DoesNotContain(Key, html);
    }

    /// <summary>화면은 답의 이름을 보고 키를 넣는 버튼을 알림에 붙인다(nexon.js). 글이 키를 넣으라고 하는데 버튼이 없거나, 그 반대이면 안 된다.</summary>
    [Fact]
    public async Task 내_키를_넣으라는_답의_이름이_화면과_같다()
    {
        var script = await Open().CreateClient().GetStringAsync("/nexon.js", Cancellation);
        var advised = Regex.Matches(Regex.Match(script, @"KEY_ADVISED = \[(.*?)\]").Groups[1].Value, "\"([^\"]+)\"").Select(match => match.Groups[1].Value).ToHashSet();
        var answers = typeof(LookupAnswer).GetFields(BindingFlags.Public | BindingFlags.Static).Select(field => (LookupAnswer)field.GetValue(null)!).ToList();
        Assert.Contains(answers, answer => advised.Contains(answer.Name));
        Assert.All(answers, answer => Assert.Equal(answer.Message.Contains("내 API 키"), advised.Contains(answer.Name)));
        Assert.Subset(answers.Select(answer => answer.Name).ToHashSet(), advised);
    }

    [Fact]
    public async Task 넥슨의_본문을_그대로_준다()
    {
        // 다시 쓰면 달라지는 모양.
        const string Body = "{ \"character_name\" : \"\\uc2dc험\",\n \"level\": 1.50 }";
        answer = context => context.Response.WriteAsync(Body);
        var client = Open().CreateClient();
        foreach (var _ in new[] { "부른 것", "저장한 것" })
        {
            var (response, body) = await Get(client, Basic);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
            Assert.True(response.Headers.CacheControl?.NoStore);
            Assert.False(response.Headers.Contains("Access-Control-Allow-Origin"));
            Assert.Equal(Body, body);
        }
        Assert.Equal(($"/maplestory/v1/character/basic?ocid={Ocid}", Key), Assert.Single(received));
    }

    /// <summary>찾은 ocid 는 봉해서 준다. 서버를 다시 띄워도 같은 글자이고, 그것으로 부르면 원래의 ocid 로 넥슨에 묻는다.</summary>
    [Fact]
    public async Task 찾은_ocid_는_봉해서_준다()
    {
        answer = context => context.Response.WriteAsync($$"""{"ocid":"{{Ocid}}","other":"{{Ocid}}"}""");
        foreach (var client in new[] { Open().CreateClient(), Open().CreateClient() })
        {
            var (response, body) = await Get(client, Named("시험"));
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal($$"""{"ocid":"{{Sealed}}"}""", body);
            await Get(client, Basic);
        }
        Assert.Matches(@"\Asealed\.[0-9a-f]{8}\.[0-9A-Za-z_-]+\z", Sealed);
        Assert.Equal([("/maplestory/v1/id?character_name=%EC%8B%9C%ED%97%98", Key), ($"/maplestory/v1/character/basic?ocid={Ocid}", Key)], received.Distinct());
    }

    [Theory]
    [InlineData("{}"), InlineData("""{"ocid":""}"""), InlineData("""{"ocid":null}"""), InlineData("""{"ocid":1}"""), InlineData("[]")]
    public async Task 찾았는데_ocid_가_없으면_받지_못한_것이다(string sent)
    {
        answer = context => context.Response.WriteAsync(sent);
        Assert.Equal("LOOKUP_FAILED", NameOf((await Get(Open().CreateClient(), Named("시험"))).Body));
    }

    /// <summary>지어낸 것, 방문자의 키로 받은 것, 고친 것, 다른 키로 봉한 것으로는 넥슨을 부르지 않는다. 모두의 몫도 줄지 않는다.</summary>
    [Fact]
    public async Task 이_서버가_봉한_ocid_만_부른다()
    {
        var client = Open(("PerDay", "1")).CreateClient();
        var changed = $"{Sealed[..^4]}{(Sealed[^4] == 'A' ? 'B' : 'A')}{Sealed[^3..]}";
        var other = new OcidSeal(ApiKey.Parse("another-default-key")!).Seal(Ocid);
        foreach (var ocid in new[] { Ocid, "a", "", changed, Sealed[..^1], Sealed[..(Sealed.LastIndexOf('.') + 1)], $"sealed.{Seal.Id}.AAAA", $"sealed.{Seal.Id}.한글", other, $"sealed.{Seal.Id}.{other[(other.LastIndexOf('.') + 1)..]}", Sealed.ToUpperInvariant() })
        {
            var (response, body) = await Get(client, $"/nexon/character/basic?ocid={Uri.EscapeDataString(ocid)}");
            Assert.Equal((HttpStatusCode.BadRequest, "LOOKUP_OUTDATED"), (response.StatusCode, NameOf(body)));
        }
        Assert.Empty(received);
        Assert.Equal(HttpStatusCode.OK, (await Get(client, Basic)).Response.StatusCode);
    }

    /// <summary>브라우저처럼 gzip 을 받겠다고 하면 줄여 둔 것이 한 번만 압축되어 나간다.</summary>
    [Fact]
    public async Task 줄여_둔_것을_그대로_보낸다()
    {
        var gear = await File.ReadAllBytesAsync(Path.Combine(AppContext.BaseDirectory, "Fixtures", "item-equipment.json"), Cancellation);
        answer = context => context.Response.Body.WriteAsync(gear).AsTask();
        using var request = new HttpRequestMessage(HttpMethod.Get, $"/nexon/character/item-equipment?ocid={Sealed}");
        request.Headers.Add("Sec-Fetch-Site", "same-origin");
        request.Headers.Add("Accept-Encoding", "gzip, deflate, br");
        var response = await Open().CreateClient().SendAsync(request, Cancellation);
        Assert.Equal(["gzip"], response.Content.Headers.ContentEncoding);
        var sent = await response.Content.ReadAsByteArrayAsync(Cancellation);
        Assert.True(sent.Length < gear.Length / 10, $"{sent.Length}");
        using var plain = new MemoryStream();
        await using (var gzip = new GZipStream(new MemoryStream(sent), CompressionMode.Decompress)) await gzip.CopyToAsync(plain, Cancellation);
        Assert.Equal(gear, plain.ToArray());
    }

    /// <summary>한 명을 다 여는 데 이만큼이고, 이것이 기본 키로 부를 수 있는 모두다. 늘면 방문자 한도(LookupLimits.cs)와 docs/design.md 의 기준도 다시 정한다.</summary>
    [Fact]
    public async Task 기본_키로는_열다섯만_부른다()
    {
        string[] addresses = [$"id?character_name=a", .. new[] { "basic", "stat", "item-equipment", "symbol-equipment", "hexamatrix", "hexamatrix-stat", "pet-equipment", "cashitem-equipment", "hyper-stat", "ability", "set-effect" }.Select(name => $"character/{name}?ocid={Sealed}")];
        string[] news = ["notice-event", "notice-update", "notice"];
        var client = Open().CreateClient();
        foreach (var address in addresses.Concat(news)) Assert.Equal(HttpStatusCode.OK, (await Get(client, $"/nexon/{address}")).Response.StatusCode);
        Assert.Equal(addresses.Concat(news).Select(address => $"/maplestory/v1/{address.Replace(Sealed, Ocid)}"), received.Select(call => call.Address));
        Assert.Equal(12, addresses.Length);
        Assert.Equal(2, LookupLimits.VisitorPerMinute / addresses.Length);
        Assert.Equal(5, LookupLimits.VisitorPerDay / addresses.Length);
    }

    /// <summary>웹이 방문자의 키로 부르는 나머지.</summary>
    [Theory]
    [InlineData("character/skill"), InlineData("character/link-skill"), InlineData("notice/detail"), InlineData("notice-event/detail"), InlineData("notice-update/detail"), InlineData("notice-cashshop")]
    [InlineData("user/union"), InlineData("user/union-raider"), InlineData("user/union-artifact"), InlineData("user/union-champion"), InlineData("")]
    public async Task 자기_키가_있어야_하는_것은_부르지_않는다(string path)
    {
        var client = Open().CreateClient();
        foreach (var query in new[] { "", $"?ocid={Sealed}", $"?ocid={Sealed}&character_skill_grade=6" })
        {
            var (response, body) = await Get(client, $"/nexon/{path}{query}");
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
            Assert.Equal("LOOKUP_NOT_ALLOWED", NameOf(body));
        }
        Assert.Empty(received);
    }

    /// <summary>키 주인의 계정 것이 나오는 주소. HttpClient 가 `..` 을 미리 풀지 않게 적은 그대로 보낸다.</summary>
    [Theory]
    [InlineData("character/list"), InlineData("ouid"), InlineData("legacy/ouid"), InlineData("user/achievement"), InlineData("scheduler/character-state")]
    [InlineData("history/starforce"), InlineData("history/cube"), InlineData("history/potential"), InlineData("history/soul-potential")]
    public async Task 계정의_것은_어떻게_적어도_부르지_않는다(string path)
    {
        // TestServer 는 주소를 Kestrel 처럼 풀지 않으므로 진짜 서버로 띄운다.
        var factory = Open();
        factory.UseKestrel(0);
        factory.StartServer();
        var port = factory.ClientOptions.BaseAddress.Port;
        var (head, tail) = path.Split('/') is [var folder, var name] ? (folder, name) : ("", path);
        string Escape(string text) => string.Concat(text.Select(letter => $"%{(int)letter:X2}"));
        string[] addresses =
        [
            path, $"{path}/", $"/{path}", $"./{path}", $"%2e/{path}", path.ToUpperInvariant(), $"{char.ToUpperInvariant(path[0])}{path[1..]}", Escape(path), Escape(Escape(path)),
            path.Replace("/", "%2f"), path.Replace("/", "%5c"), path.Replace("/", "\\"), path.Replace("/", "%252f"), path.Replace("/", "//"),
            $"character/../{path}", $"character/basic/../../{path}", $"character/%2e%2e/{path}", $"character/basic/%2E%2E/%2e%2e/{path}", $"character%2f..%2f{path}", $"character/..%2f{path}", $"character/..%5c{path}", $"character/%252e%252e/{path}",
            $"{(head == "" ? "id" : $"{head}/basic")}/../{tail}", $"{path};/basic", $"{path}%00", $"{path}%20", $"{path}%23", $"{path}%3Focid={Sealed}", $"id%3f/../../{path}", $"character/basic%2f..%2f..%2f{path}",
        ];
        foreach (var query in new[] { "", $"?ocid={Sealed}", "?character_name=a", "?count=10&date=2026-12-29" })
        {
            foreach (var address in addresses)
            {
                var status = await Raw(port, $"/nexon/{address}{query}");
                Assert.True(status is 400 or 404, $"{address}{query}: {status}");
            }
        }
        Assert.Empty(received);
    }

    /// <summary>주소를 고치지 않고 보낸다.</summary>
    private static async Task<int> Raw(int port, string target)
    {
        using var socket = new System.Net.Sockets.TcpClient();
        await socket.ConnectAsync(IPAddress.Loopback, port, Cancellation);
        var stream = socket.GetStream();
        await stream.WriteAsync(System.Text.Encoding.ASCII.GetBytes($"GET {target} HTTP/1.1\r\nHost: localhost\r\nSec-Fetch-Site: same-origin\r\nConnection: close\r\n\r\n"), Cancellation);
        using var reader = new StreamReader(stream);
        return int.Parse((await reader.ReadToEndAsync(Cancellation)).Split(' ')[1]);
    }

    /// <summary>표에 있는 것은 이 시험의 방법으로도 닿는다. 위의 시험이 엉뚱한 까닭으로 막힌 것이 아님을 본다.</summary>
    [Fact]
    public async Task 적은_그대로_보내도_허락한_것은_부른다()
    {
        var factory = Open();
        factory.UseKestrel(0);
        factory.StartServer();
        Assert.Equal(200, await Raw(factory.ClientOptions.BaseAddress.Port, $"/nexon/user/../character/%62asic?ocid={Sealed}"));
        Assert.Equal($"/maplestory/v1/character/basic?ocid={Ocid}", Assert.Single(received).Address);
    }

    [Theory]
    [InlineData("/nexon/character/basic"), InlineData("/nexon/character/basic?"), InlineData("/nexon/character/basic?OCID=a")]
    [InlineData("/nexon/character/basic?ocid=a&date=2026-12-01"), InlineData("/nexon/character/basic?ocid=a&Date=2026-12-01"), InlineData("/nexon/character/basic?date=2026-12-01"), InlineData("/nexon/character/basic?ocid=a&x=1")]
    [InlineData("/nexon/character/basic?ocid=a&ocid=b"), InlineData("/nexon/character/basic?ocid=a&OCID=b"), InlineData("/nexon/character/ability?ocid=a&date=2026-12-01")]
    [InlineData("/nexon/notice?ocid=a"), InlineData("/nexon/notice?page=2"), InlineData("/nexon/notice-event?date=2026-12-01")]
    [InlineData("/nexon/id"), InlineData("/nexon/id?character_name="), InlineData("/nexon/id?character_name=a%20b"), InlineData("/nexon/id?character_name=a%26b"), InlineData("/nexon/id?character_name=abcdefghijklm"), InlineData("/nexon/id?ocid=a"), InlineData("/nexon/character/basic?character_name=a")]
    public async Task 모르는_쿼리와_형식은_부르지_않는다(string address)
    {
        var (response, body) = await Get(Open().CreateClient(), address);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("OPENAPI00004", NameOf(body));
        Assert.Empty(received);
    }

    [Theory]
    [InlineData(null), InlineData("cross-site"), InlineData("same-site"), InlineData("none"), InlineData("same-origin, cross-site")]
    public async Task 다른_사이트에서는_부르지_못한다(string? site)
    {
        var (response, body) = await Get(Open().CreateClient(), Named("시험"), site);
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal("LOOKUP_NOT_ALLOWED", NameOf(body));
        Assert.False(response.Headers.Contains("Access-Control-Allow-Origin"));
        Assert.Empty(received);
    }

    /// <summary>브라우저가 아니어서 Sec-Fetch-Site 를 붙이지 않는다. 받는 것과 한도는 화면과 같다.</summary>
    [Fact]
    public async Task 데스크톱_앱은_제_머리글로_부른다()
    {
        var client = Open().CreateClient();
        Assert.Equal(HttpStatusCode.OK, (await Get(client, Basic, site: null, isApp: true)).Response.StatusCode);
        var (response, body) = await Get(client, "/nexon/character/list", site: null, isApp: true);
        Assert.Equal((HttpStatusCode.NotFound, "LOOKUP_NOT_ALLOWED"), (response.StatusCode, NameOf(body)));
        Assert.Single(received);
    }

    /// <summary>앱이 쓰는 통신 코드로 띄운 서버를 부른다. 주소, 머리글, 압축, 받은 때, 거절의 까닭이 두 쪽에서 맞는지 본다.</summary>
    [Fact]
    public async Task 데스크톱_앱의_통신_코드로_찾고_받는다()
    {
        var gear = await File.ReadAllBytesAsync(Path.Combine(AppContext.BaseDirectory, "Fixtures", "item-equipment.json"), Cancellation);
        answer = context => context.Request.Path.Value!.EndsWith("/id", StringComparison.Ordinal)
            ? context.Response.WriteAsync("""{"ocid":"ocid-1"}""")
            : context.Response.Body.WriteAsync(gear).AsTask();
        var factory = Open();
        factory.UseKestrel(0);
        factory.StartServer();
        var client = new OpenApiClient(new Uri($"http://127.0.0.1:{factory.ClientOptions.BaseAddress.Port}/"), _ => Task.FromResult<string?>("시험"));

        // 내 키로 받아 둔 ocid 는 보내지 않고 닉네임으로 다시 찾는다.
        var body = await client.GetAsync(Endpoint.Character(CharacterResource.ItemEquipment, "ocid-of-my-key"), cancellation: Cancellation);
        Assert.Equal(gear, body);
        Assert.Equal(2, received.Count);
        Assert.DoesNotContain(received, call => call.ToString()!.Contains("ocid-of-my-key", StringComparison.Ordinal));

        var refused = await Assert.ThrowsAsync<OpenApiException>(() => client.GetAsync(Endpoint.CharacterList, cancellation: Cancellation));
        Assert.Equal(OpenApiFailure.KeyRequired, refused.Failure);
        Assert.Equal(2, received.Count);
    }

    /// <summary>다른 사이트의 화면이 앱의 머리글을 붙이면 브라우저가 먼저 OPTIONS 로 묻는다. 허락하지 않는다.</summary>
    [Fact]
    public async Task 다른_사이트가_앱의_머리글을_붙여도_부르지_못한다()
    {
        var client = Open().CreateClient();
        Assert.Equal(HttpStatusCode.Forbidden, (await Get(client, Basic, "cross-site", isApp: true)).Response.StatusCode);
        using var asked = new HttpRequestMessage(HttpMethod.Options, Basic);
        asked.Headers.Add("Origin", "https://example.com");
        asked.Headers.Add("Access-Control-Request-Method", "GET");
        asked.Headers.Add("Access-Control-Request-Headers", "x-mapledock-app");
        var answer = await client.SendAsync(asked, Cancellation);
        Assert.DoesNotContain(answer.Headers, header => header.Key.StartsWith("Access-Control", StringComparison.OrdinalIgnoreCase));
        Assert.Empty(received);
    }

    [Fact]
    public async Task 넥슨이_키를_거절하면_키_이야기를_하지_않는다()
    {
        var client = Open().CreateClient();
        foreach (var (status, sent) in new[] { (400, """{"error":{"name":"OPENAPI00005","message":"Please input valid api key"}}"""), (403, """{"error":{"name":"OPENAPI00002"}}"""), (401, "") })
        {
            answer = Refuse(status, sent);
            var (response, body) = await Get(client, Basic);
            Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
            Assert.Equal("LOOKUP_UNAVAILABLE", NameOf(body));
            Assert.DoesNotContain("OPENAPI", body);
        }
    }

    private static Func<HttpContext, Task> Refuse(int status, string body) => context =>
    {
        context.Response.StatusCode = status;
        return context.Response.WriteAsync(body);
    };

    [Theory]
    [InlineData(400, "OPENAPI00003"), InlineData(400, "OPENAPI00004"), InlineData(400, "OPENAPI00009"), InlineData(400, "OPENAPI00010"), InlineData(503, "OPENAPI00011"), InlineData(500, "OPENAPI00001"), InlineData(429, "OPENAPI00007")]
    public async Task 그_밖의_오류는_코드와_상태를_넘기고_저장하지_않는다(int status, string name)
    {
        answer = Refuse(status, $$$"""{"error":{"name":"{{{name}}}","message":"-"}}""");
        var client = Open().CreateClient();
        foreach (var _ in new int[2])
        {
            var (response, body) = await Get(client, Basic);
            Assert.Equal(status, (int)response.StatusCode);
            Assert.Equal(name, NameOf(body));
            clock.Passed += TimeSpan.FromSeconds(1);
        }
        Assert.Equal(2, received.Count);
    }

    /// <summary>키가 든 답이 와도 넘기지 않는다. 다른 주소로 가라고 해도 따라가지 않는다.</summary>
    [Theory]
    [InlineData(200, "점검 중"), InlineData(200, "[]"), InlineData(200, ""), InlineData(500, "<html>"), InlineData(500, """{"error":"-"}"""), InlineData(500, "[1]"), InlineData(500, """{"error":{"name":"dummy-default-key"}}"""), InlineData(302, ""), InlineData(204, "")]
    public async Task 알_수_없는_답은_받지_못한_것이다(int status, string sent)
    {
        answer = async context =>
        {
            context.Response.StatusCode = status;
            context.Response.Headers.Location = "/maplestory/v1/character/list";
            if (sent != "") await context.Response.WriteAsync(sent);
        };
        var (response, body) = await Get(Open().CreateClient(), Basic);
        Assert.Equal(HttpStatusCode.BadGateway, response.StatusCode);
        Assert.Equal("LOOKUP_FAILED", NameOf(body));
        Assert.Single(received);
    }

    [Fact]
    public async Task 너무_큰_답과_닿지_못한_것도_받지_못한_것이다()
    {
        answer = context => context.Response.WriteAsync($$"""{"a":"{{new string('a', Lookup.MaxResponse)}}"}""");
        var client = Open().CreateClient();
        Assert.Equal("LOOKUP_FAILED", NameOf((await Get(client, Basic)).Body));
        await nexon.StopAsync(Cancellation);
        Assert.Equal("LOOKUP_FAILED", NameOf((await Get(client, Stat)).Body));
    }

    [Fact]
    public async Task 답이_늦으면_브라우저보다_먼저_그만둔다()
    {
        Assert.True(LookupLimits.MaxWait + Lookup.Timeout < TimeSpan.FromSeconds(15));
        answer = context => Task.Delay(System.Threading.Timeout.Infinite, context.RequestAborted);
        var (response, body) = await Get(Open().CreateClient(), Basic);
        Assert.Equal(HttpStatusCode.BadGateway, response.StatusCode);
        Assert.Equal("LOOKUP_FAILED", NameOf(body));
    }

    [Fact]
    public async Task 키와_닉네임과_방문자를_로그와_답에_남기지_않는다()
    {
        const string Visitor = "203.0.113.77";
        var client = Open().CreateClient();
        // 키를 되돌려 주는 오류, 알 수 없는 오류, 끊긴 연결, 성공.
        foreach (var next in new Func<HttpContext, Task>[]
                 {
                     Refuse(400, $$$"""{"error":{"name":"OPENAPI00009","message":"{{{Key}}}"}}"""), Refuse(500, Key),
                     context => { context.Abort(); return Task.CompletedTask; }, context => context.Response.WriteAsync(context.Request.Path.Value!.EndsWith("/id") ? $$"""{"ocid":"{{Ocid}}"}""" : "{}"),
                 })
        {
            answer = next;
            foreach (var address in new[] { Named("비밀이름"), Basic, "/nexon/character/list" })
            {
                var (response, body) = await Get(client, address, forwarded: Visitor);
                Assert.DoesNotMatch($"{Key}|{Ocid}", $"{response}{body}");
            }
        }
        Assert.All(received, call => Assert.Equal(Key, call.Key));
        Assert.NotEmpty(received);
        // 시험이 로그를 듣고 있는지부터 본다.
        opened.OfType<WebApplicationFactory<Program>>().Single().Services.GetRequiredService<ILoggerFactory>().CreateLogger("시험").LogInformation("듣는 중");
        Assert.Contains(logs.Lines, line => line.Contains("듣는 중"));
        Assert.All(logs.Lines, line => Assert.DoesNotMatch($"{Key}|비밀이름|{Regex.Escape(Uri.EscapeDataString("비밀이름"))}|{Ocid}|{Regex.Escape(Sealed)}|{Regex.Escape(Visitor)}", line));
    }

    [Fact]
    public async Task 같은_것은_10분_동안_다시_부르지_않고_언제_받은_것인지_알린다()
    {
        var client = Open().CreateClient();
        Assert.Equal(TimeSpan.Zero, (await Get(client, Named("하나"))).Response.Headers.Age);
        clock.Passed = TimeSpan.FromMinutes(9.9);
        Assert.Equal(TimeSpan.FromSeconds(594), (await Get(client, Named("하나"))).Response.Headers.Age);
        Assert.Single(received);
        await Get(client, Named("둘"));
        Assert.Equal(2, received.Count);
        clock.Passed = TimeSpan.FromMinutes(10.1);
        await Get(client, Named("하나"));
        Assert.Equal(3, received.Count);
    }

    [Fact]
    public async Task 동시에_온_같은_것은_한_번만_부른다()
    {
        var arrived = new TaskCompletionSource();
        var release = new TaskCompletionSource();
        answer = async context =>
        {
            arrived.TrySetResult();
            await release.Task;
            await context.Response.WriteAsync("""{"a":1}""");
        };
        var client = Open().CreateClient();
        using var leaving = new CancellationTokenSource();
        using var first = new HttpRequestMessage(HttpMethod.Get, Basic);
        first.Headers.Add("Sec-Fetch-Site", "same-origin");
        var left = client.SendAsync(first, leaving.Token);
        await arrived.Task.WaitAsync(TimeSpan.FromSeconds(10), Cancellation);
        var calls = Enumerable.Range(0, 20).Select(_ => Get(client, Basic)).ToList();
        // 먼저 부른 사람이 떠나도 나머지는 받는다.
        await leaving.CancelAsync();
        release.SetResult();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => left);
        Assert.All(await Task.WhenAll(calls), result => Assert.Equal("""{"a":1}""", result.Body));
        Assert.Single(received);
    }

    [Fact]
    public async Task 없는_닉네임은_1분_동안만_다시_부르지_않는다()
    {
        answer = Refuse(400, """{"error":{"name":"OPENAPI00004","message":"-"}}""");
        var client = Open().CreateClient();
        foreach (var _ in new int[3])
        {
            var (response, body) = await Get(client, Named("없음"));
            Assert.Equal((HttpStatusCode.BadRequest, "OPENAPI00004"), (response.StatusCode, NameOf(body)));
        }
        Assert.Single(received);
        clock.Passed = TimeSpan.FromMinutes(1.1);
        await Get(client, Named("없음"));
        Assert.Equal(2, received.Count);
    }

    [Fact]
    public async Task 없는_닉네임을_다섯_번_찾으면_한_시간_동안_찾기만_멈춘다()
    {
        const string Visitor = "203.0.113.1";
        answer = context => context.Request.Query["character_name"].ToString().StartsWith("없음") ? Refuse(400, """{"error":{"name":"OPENAPI00004"}}""")(context) : context.Response.WriteAsync($$"""{"ocid":"{{Ocid}}"}""");
        var client = Open().CreateClient();
        async Task<string?> Ask(string address, string visitor = Visitor) => await Get(client, address, forwarded: visitor) is ({ StatusCode: not HttpStatusCode.OK }, var body) ? NameOf(body) : null;
        // 찾은 것은 세지 않는다.
        for (var count = 0; count < 6; count++) Assert.Null(await Ask(Named($"있음{count}")));
        // 저장해 둔 없는 닉네임을 다시 찾은 것도 센다.
        for (var count = 0; count < LookupLimits.UnknownPerHour; count++) Assert.Equal("OPENAPI00004", await Ask(Named("없음")));
        Assert.Equal(7, received.Count);
        var (response, body) = await Get(client, Named("새이름"), forwarded: Visitor);
        Assert.Equal((HttpStatusCode.TooManyRequests, "VISITOR_LIMIT"), (response.StatusCode, NameOf(body)));
        Assert.Contains("한 시간 안에 다시 풀리고", System.Text.Json.Nodes.JsonNode.Parse(body)!["error"]!["message"]!.GetValue<string>());
        // 저장해 둔 답과 이미 추가한 캐릭터는 그대로 준다. 다른 사람도 찾는다.
        Assert.Equal("OPENAPI00004", await Ask(Named("없음")));
        Assert.Null(await Ask(Named("있음0")));
        Assert.Null(await Ask(Basic));
        Assert.Null(await Ask(Named("새이름"), "203.0.113.2"));
        clock.Passed = TimeSpan.FromMinutes(59);
        Assert.Equal("VISITOR_LIMIT", await Ask(Named("다른이름")));
        clock.Passed = TimeSpan.FromMinutes(60);
        Assert.Null(await Ask(Named("다른이름")));
    }

    /// <summary>답이 오기 전에 한꺼번에 보내도 다섯 번을 넘지 않는다. 같은 것을 함께 기다린 사람도 센다.</summary>
    [Fact]
    public async Task 없는_닉네임을_한꺼번에_찾아도_다섯_번까지다()
    {
        var release = new TaskCompletionSource();
        answer = async context =>
        {
            await release.Task;
            await Refuse(400, """{"error":{"name":"OPENAPI00004"}}""")(context);
        };
        var client = Open().CreateClient();
        var calls = Enumerable.Range(0, 20).Select(number => Get(client, Named($"없음{number}"), forwarded: "203.0.113.1")).ToList();
        while (received.Count < LookupLimits.UnknownPerHour) await Task.Delay(10, Cancellation);
        var waited = received.Select(call => Get(client, call.Address.Replace("/maplestory/v1/", "/nexon/"), forwarded: "203.0.113.2")).ToList();
        await Task.Delay(300, Cancellation);
        release.SetResult();
        Assert.Equal(15, (await Task.WhenAll(calls)).Count(result => NameOf(result.Body) == "VISITOR_LIMIT"));
        Assert.All(await Task.WhenAll(waited), result => Assert.Equal("OPENAPI00004", NameOf(result.Body)));
        Assert.Equal(LookupLimits.UnknownPerHour, received.Count);
        Assert.Equal("VISITOR_LIMIT", NameOf((await Get(client, Named("새이름"), forwarded: "203.0.113.2")).Body));
    }

    [Fact]
    public async Task 모두의_몫을_다_쓰면_저장한_것만_주고_한국_자정에_다시_센다()
    {
        var client = Open(("PerDay", "2")).CreateClient();
        await Get(client, Named("하나"), forwarded: "203.0.113.1");
        await Get(client, Named("둘"), forwarded: "203.0.113.2");
        var (response, body) = await Get(client, Named("셋"), forwarded: "203.0.113.3");
        Assert.Equal((HttpStatusCode.TooManyRequests, "SHARED_LIMIT"), (response.StatusCode, NameOf(body)));
        Assert.Equal(HttpStatusCode.OK, (await Get(client, Named("하나"))).Response.StatusCode);
        // 정오에서 시작했다.
        clock.Passed = TimeSpan.FromHours(12) - TimeSpan.FromSeconds(1);
        Assert.Equal("SHARED_LIMIT", NameOf((await Get(client, Named("셋"))).Body));
        clock.Passed = TimeSpan.FromHours(12);
        Assert.Equal(HttpStatusCode.OK, (await Get(client, Named("셋"))).Response.StatusCode);
        Assert.Equal(3, received.Count);
    }

    [Fact]
    public async Task 모두_합쳐_한_시간에_백_건을_넘으면_저장한_것만_주고_그_시간이_지나면_다시_부른다()
    {
        var client = Open().CreateClient();
        // 방문자마다의 한도에 걸리지 않게 열 건씩 나눠 부른다. 저장한 것을 받아 간 것은 세지 않는다.
        for (var count = 0; count < LookupLimits.SharedPerHour; count++)
        {
            foreach (var _ in new int[2]) Assert.Equal(HttpStatusCode.OK, (await Get(client, Named($"이름{count}"), forwarded: $"203.0.113.{count / 10}")).Response.StatusCode);
        }
        var (response, body) = await Get(client, Named("새이름"), forwarded: "203.0.113.99");
        Assert.Equal((HttpStatusCode.TooManyRequests, "SHARED_LIMIT"), (response.StatusCode, NameOf(body)));
        Assert.Equal(HttpStatusCode.OK, (await Get(client, Named("이름0"), forwarded: "203.0.113.99")).Response.StatusCode);
        clock.Passed = TimeSpan.FromMinutes(59);
        Assert.Equal("SHARED_LIMIT", NameOf((await Get(client, Named("새이름"))).Body));
        clock.Passed = TimeSpan.FromMinutes(60);
        Assert.Equal(HttpStatusCode.OK, (await Get(client, Named("새이름"))).Response.StatusCode);
        Assert.Equal(LookupLimits.SharedPerHour + 1, received.Count);
    }

    /// <summary>하루 몫을 다 쓴 방문자에게도 저장한 것은 준다.</summary>
    [Fact]
    public async Task 방문자의_하루_몫을_다_써도_저장한_것은_준다()
    {
        var client = Open().CreateClient();
        for (var count = 0; count < LookupLimits.VisitorPerDay; count++)
        {
            clock.Passed += TimeSpan.FromSeconds(3);
            Assert.Equal(HttpStatusCode.OK, (await Get(client, Named($"이름{count}"))).Response.StatusCode);
        }
        Assert.Equal("VISITOR_LIMIT", NameOf((await Get(client, Named("새이름"))).Body));
        Assert.Equal(HttpStatusCode.OK, (await Get(client, Named("이름0"))).Response.StatusCode);
        Assert.Equal(LookupLimits.VisitorPerDay, received.Count);
    }

    /// <summary>소식은 누구에게나 같은 답 하나다.</summary>
    [Fact]
    public async Task 소식은_모두가_함께_쓰고_하루_몫을_다_쓴_방문자에게도_준다()
    {
        const string First = "203.0.113.1", Second = "203.0.113.2";
        var client = Open().CreateClient();
        Assert.Equal(HttpStatusCode.OK, (await Get(client, "/nexon/notice-event", forwarded: First)).Response.StatusCode);
        for (var count = 0; count < LookupLimits.VisitorPerDay; count++)
        {
            clock.Passed += TimeSpan.FromSeconds(3);
            Assert.Equal(HttpStatusCode.OK, (await Get(client, Named($"이름{count}"), forwarded: Second)).Response.StatusCode);
        }
        Assert.Equal("VISITOR_LIMIT", NameOf((await Get(client, "/nexon/notice", forwarded: Second)).Body));
        var (response, _) = await Get(client, "/nexon/notice-event", forwarded: Second);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(clock.Passed, response.Headers.Age);
        Assert.Single(received, call => call.Address == "/maplestory/v1/notice-event");
    }

    /// <summary>주소를 바꿔 가며 저장해 둔 답만 받아 가 방문자 표를 채워도, 새로 온 사람은 저마다 제 몫을 받는다. 넥슨을 부른 사람의 수는 남는다.</summary>
    [Fact]
    public void 표가_차면_넥슨을_부르지_않은_방문자부터_잊는다()
    {
        static IPAddress At(int number) => new([10, 0, (byte)(number >> 8), (byte)number]);
        // 넥슨을 부른 사람만으로는 차지 않는다.
        Assert.True(24 * LookupLimits.SharedPerHour < LookupLimits.MaxVisitors);
        var limits = new LookupLimits(new CallLimits(1000, 1000), clock);
        for (var count = 0; count < LookupLimits.VisitorPerDay; count++) Assert.Null(limits.TryCall(One, false, out _));
        for (var number = 0; number < LookupLimits.MaxVisitors; number++) Assert.True(limits.TryAsk(At(number)));
        clock.Passed = TimeSpan.FromMinutes(1);
        for (var number = 0; number < 40; number++)
        {
            for (var count = 0; count < LookupLimits.VisitorPerMinute; count++) Assert.True(limits.TryAsk(At(20_000 + number)));
            Assert.False(limits.TryAsk(At(20_000 + number)));
        }
        Assert.Same(LookupAnswer.DayLimit, limits.TryCall(One, false, out _));
    }

    [Fact]
    public async Task 방문자의_1분_한도는_저장한_것에도_걸리고_다른_사람에게는_걸리지_않는다()
    {
        var client = Open().CreateClient();
        for (var count = 0; count < LookupLimits.VisitorPerMinute; count++) Assert.Equal(HttpStatusCode.OK, (await Get(client, Basic, forwarded: "203.0.113.1")).Response.StatusCode);
        // 앞의 주소를 꾸며도 맨 끝으로 센다.
        var (response, body) = await Get(client, Basic, forwarded: "198.51.100.9, 203.0.113.1");
        Assert.Equal((HttpStatusCode.TooManyRequests, "VISITOR_LIMIT"), (response.StatusCode, NameOf(body)));
        Assert.Equal(HttpStatusCode.OK, (await Get(client, Basic, forwarded: "203.0.113.1, 203.0.113.2")).Response.StatusCode);
        clock.Passed = TimeSpan.FromMinutes(1);
        Assert.Equal(HttpStatusCode.OK, (await Get(client, Basic, forwarded: "203.0.113.1")).Response.StatusCode);
        Assert.Single(received);
    }

    /// <summary>앞단의 비밀값이 있으면 앞단이 적은 주소만 본다. 앞단이 적지 않았으면 Cloud Run 이 본 주소가 달라도 한 사람이다.</summary>
    [Fact]
    public async Task 앞단을_거치면_앞단이_적은_주소로_가른다()
    {
        const string Secret = "dummy-front-secret-0123456789abcdef";
        var client = Open().WithWebHostBuilder(host => host.UseSetting("Front:Secret", Secret)).CreateClient();
        client.DefaultRequestHeaders.Add(FrontGate.Secret, Secret);
        var edge = 0;
        async Task<HttpStatusCode> Ask(string? visitor)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, Basic);
            request.Headers.Add("Sec-Fetch-Site", "same-origin");
            request.Headers.Add("X-Forwarded-For", $"198.51.100.{++edge}");
            if (visitor is not null) request.Headers.Add(FrontGate.Visitor, visitor);
            return (await client.SendAsync(request, Cancellation)).StatusCode;
        }
        foreach (var (visitor, same, other) in new (string?, string?, string)[] { ("203.0.113.1", "::ffff:203.0.113.1", "203.0.113.2"), ("2001:db8:1:2::1", "2001:db8:1:2:ffff::1", "2001:db8:1:3::1"), (null, "nonsense", "198.51.100.1") })
        {
            for (var count = 0; count < LookupLimits.VisitorPerMinute; count++) Assert.Equal(HttpStatusCode.OK, await Ask(visitor));
            Assert.Equal((HttpStatusCode.TooManyRequests, HttpStatusCode.OK), (await Ask(same), await Ask(other)));
        }
        Assert.NotEmpty(logs.Lines);
        Assert.All(logs.Lines, line => Assert.DoesNotMatch($@"{Secret}|203\.0\.113\.|198\.51\.100\.|2001:db8", line));
    }

    /// <summary>비밀값이 없으면 앞단의 머리글은 누구나 꾸며 보낼 수 있다.</summary>
    [Fact]
    public async Task 앞단의_비밀값이_없으면_앞단의_머리글을_보지_않는다()
    {
        var client = Open().CreateClient();
        for (var count = 0; count <= LookupLimits.VisitorPerMinute; count++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, Basic);
            request.Headers.Add("Sec-Fetch-Site", "same-origin");
            request.Headers.Add("X-Forwarded-For", "203.0.113.1");
            request.Headers.Add(FrontGate.Visitor, $"198.51.100.{count}");
            Assert.Equal(count < LookupLimits.VisitorPerMinute ? HttpStatusCode.OK : HttpStatusCode.TooManyRequests, (await client.SendAsync(request, Cancellation)).StatusCode);
        }
    }

    /// <summary>조각만 네 자리를 나눠 쓴다. 자리가 없어도 넥슨을 부르는 길과 첫 화면은 기다리지 않는다.</summary>
    [Fact]
    public async Task 조각은_한꺼번에_넷까지만_그린다()
    {
        // CreateClient 가 주는 것은 본문을 다 받은 뒤에 서버로 넘긴다.
        var client = Open().Server.CreateClient();
        var release = new TaskCompletionSource();
        var slow = Enumerable.Range(0, 4).Select(_ => client.PostAsync("/fragments/listing", new SlowContent(release.Task), Cancellation)).ToList();
        try
        {
            await Task.Delay(300, Cancellation);
            var fifth = client.PostAsync("/fragments/listing", new SlowContent(Task.CompletedTask), Cancellation);
            Assert.Equal(HttpStatusCode.OK, (await Get(client, Basic)).Response.StatusCode);
            Assert.NotEmpty(await client.GetStringAsync("/", Cancellation));
            await Task.Delay(300, Cancellation);
            Assert.False(fifth.IsCompleted);
            release.SetResult();
            Assert.Equal(HttpStatusCode.OK, (await fifth).StatusCode);
        }
        finally
        {
            release.TrySetResult();
        }
        Assert.All(await Task.WhenAll(slow), response => Assert.Equal(HttpStatusCode.OK, response.StatusCode));
    }

    /// <summary>until 이 끝날 때까지 본문을 보내지 않는다.</summary>
    private sealed class SlowContent : HttpContent
    {
        private readonly Task until;

        public SlowContent(Task until)
        {
            this.until = until;
            Headers.ContentType = new("application/json");
        }

        protected override async Task SerializeToStreamAsync(Stream stream, TransportContext? context)
        {
            await until;
            await stream.WriteAsync("""{"main":"dex","stat":60}"""u8.ToArray());
        }

        protected override bool TryComputeLength(out long length)
        {
            length = 0;
            return false;
        }
    }

    private static readonly IPAddress One = IPAddress.Parse("203.0.113.1"), Other = IPAddress.Parse("203.0.113.2");

    [Fact]
    public void 방문자의_하루_한도는_넥슨을_부른_것만_센다()
    {
        var limits = new LookupLimits(new CallLimits(1000, 1000), clock);
        for (var count = 0; count < 2 * LookupLimits.VisitorPerDay; count++)
        {
            clock.Passed += TimeSpan.FromSeconds(3);
            Assert.True(limits.TryAsk(One));
        }
        for (var count = 0; count < LookupLimits.VisitorPerDay; count++)
        {
            clock.Passed += TimeSpan.FromSeconds(1);
            Assert.Null(limits.TryCall(One, false, out _));
        }
        Assert.Same(LookupAnswer.DayLimit, limits.TryCall(One, false, out _));
        Assert.Null(limits.TryCall(Other, false, out _));
        clock.Passed = TimeSpan.FromHours(12);
        Assert.Null(limits.TryCall(One, false, out _));
    }

    /// <summary>1초에 다섯 건이면 여유까지 0.23초 간격이다. 5초 넘게 기다릴 것은 거절하고 세지 않는다.</summary>
    [Fact]
    public void 초당_한도는_줄을_세우고_오래_걸리면_거절한다()
    {
        var limits = new LookupLimits(new CallLimits(5, 23), clock);
        var waits = new List<double>();
        while (limits.TryCall(One, false, out var wait) is null) waits.Add(wait.TotalSeconds);
        Assert.Equal(Enumerable.Range(0, 22).Select(at => Math.Round(at * 0.23, 2)), waits.Select(wait => Math.Round(wait, 2)));
        Assert.Same(LookupAnswer.Busy, limits.TryCall(Other, false, out _));
        clock.Passed = TimeSpan.FromSeconds(10);
        Assert.Null(limits.TryCall(Other, false, out var rested));
        Assert.Equal(TimeSpan.Zero, rested);
        Assert.Same(LookupAnswer.SharedDayLimit, limits.TryCall(Other, false, out _));
    }

    [Fact]
    public void 넥슨이_호출량_초과로_거절하면_1초를_미룬다()
    {
        var limits = new LookupLimits(new CallLimits(5, 1000), clock);
        limits.Hold();
        Assert.Null(limits.TryCall(One, false, out var wait));
        Assert.Equal(TimeSpan.FromSeconds(1), wait);
    }

    [Theory]
    [InlineData("203.0.113.1", "203.0.113.1"), InlineData("198.51.100.1,203.0.113.1", "203.0.113.1"), InlineData("nonsense, 203.0.113.1 ", "203.0.113.1"), InlineData("::ffff:203.0.113.1", "203.0.113.1")]
    [InlineData("2001:db8:1:2:3:4:5:6", "2001:db8:1:2::"), InlineData("2001:db8:1:2:ffff::1", "2001:db8:1:2::"), InlineData("2001:db8:1:3::1", "2001:db8:1:3::")]
    [InlineData("203.0.113.1, nonsense", "255.255.255.255"), InlineData("203.0.113.1,", "255.255.255.255"), InlineData(null, "192.0.2.1")]
    public void 방문자는_맨_끝의_주소로_가른다(string? forwarded, string expected)
    {
        var context = new DefaultHttpContext();
        context.Connection.RemoteIpAddress = IPAddress.Parse("192.0.2.1");
        if (forwarded is not null) context.Request.Headers["X-Forwarded-For"] = forwarded;
        Assert.Equal(IPAddress.Parse(expected), LookupLimits.VisitorOf(context));
    }

    /// <summary>앞의 것을 다른 줄로 보내도 맨 끝은 Cloud Run 의 것이다.</summary>
    [Fact]
    public void 주소가_여러_줄로_와도_맨_끝을_본다()
    {
        var context = new DefaultHttpContext();
        context.Request.Headers["X-Forwarded-For"] = new(["198.51.100.1", "198.51.100.2, 203.0.113.1"]);
        Assert.Equal(One, LookupLimits.VisitorOf(context));
    }
}
