using MapleDock.Core.Models;
using MapleDock.Core.OpenApi;
using MapleDock.Core.Storage;
using MapleDock.Core.Sync;
using MapleDock.Tests.App;

namespace MapleDock.Tests;

/// <summary>키 없이 볼 때 우리 서버로 무엇이 가는지.</summary>
public class KeylessLookupTests : StoreTests
{
    private const string Raw = "ocid-1";

    private static OpenApiClient Client(StubTransport server, string? name = "시험하나") => new(new Uri("https://lookup.test/"), _ => Task.FromResult(name), server);

    private static List<string> Sent(StubTransport server) => [.. server.Requests.Select(request => Uri.UnescapeDataString(request.Address.PathAndQuery))];

    [Fact]
    public async Task 우리_서버로_앱이라고_적어_보내고_키는_없다()
    {
        var server = LookupServer.Fixtures();
        var client = Client(server);
        var found = Endpoint.CharacterId("시험하나").Decode(await client.GetAsync(Endpoint.CharacterId("시험하나"), cancellation: Cancellation));
        await client.GetAsync(Endpoint.Character(CharacterResource.Stat, found.Ocid), cancellation: Cancellation);
        Assert.Equal(["/nexon/id?character_name=시험하나", $"/nexon/character/stat?ocid={found.Ocid}"], Sent(server));
        Assert.All(server.Requests, request => Assert.Equal(("lookup.test", null), (request.Address.Host, request.Key)));
        Assert.Equal(2, server.FromApp);
    }

    /// <summary>내 키로 받은 ocid 에는 키의 일부가 들어 있을 수 있다.</summary>
    [Fact]
    public async Task 봉하지_않은_식별자는_보내지_않고_닉네임으로_한_번만_찾는다()
    {
        var server = LookupServer.Fixtures();
        var client = Client(server);
        await client.GetAsync(Endpoint.Character(CharacterResource.Basic, Raw), cancellation: Cancellation);
        await client.GetAsync(Endpoint.Character(CharacterResource.Stat, Raw), cancellation: Cancellation);
        var found = LookupServer.Sealed("시험하나");
        Assert.Equal(["/nexon/id?character_name=시험하나", $"/nexon/character/basic?ocid={found}", $"/nexon/character/stat?ocid={found}"], Sent(server));
    }

    [Fact]
    public async Task 닉네임을_모르거나_봉하지_않은_것이_오면_그만둔다()
    {
        var server = LookupServer.Fixtures();
        var unknown = await Assert.ThrowsAsync<OpenApiException>(() => Client(server, null).GetAsync(Endpoint.Character(CharacterResource.Basic, Raw), cancellation: Cancellation));
        Assert.Equal(OpenApiFailure.InvalidIdentifier, unknown.Failure);
        Assert.Empty(server.Requests);

        server = new StubTransport(200, """{"ocid":"ocid-9"}""");
        var open = await Assert.ThrowsAsync<OpenApiException>(() => Client(server).GetAsync(Endpoint.Character(CharacterResource.Basic, Raw), cancellation: Cancellation));
        Assert.Equal(OpenApiFailure.MalformedResponse, open.Failure);
        Assert.Single(server.Requests);
    }

    [Fact]
    public async Task 서버의_키가_바뀌면_닉네임으로_다시_찾는다()
    {
        var server = LookupServer.Fixtures();
        var client = Client(server);
        await client.GetAsync(Endpoint.Character(CharacterResource.Basic, "sealed.0.old"), cancellation: Cancellation);
        await client.GetAsync(Endpoint.Character(CharacterResource.Stat, "sealed.0.old"), cancellation: Cancellation);
        Assert.Equal(["basic", "id", "basic", "stat"], server.Requests.Select(request => request.Address.Resource()));

        // 다시 찾아도 받지 않으면 되풀이하지 않는다.
        server = new StubTransport(address => address.Resource() == "id" ? LookupServer.Answer(address) : (400, LookupServer.Error("LOOKUP_OUTDATED", "")));
        await Assert.ThrowsAsync<OpenApiException>(() => Client(server).GetAsync(Endpoint.Character(CharacterResource.Basic, "sealed.0.old"), cancellation: Cancellation));
        Assert.Equal(3, server.Requests.Count);
    }

    [Fact]
    public async Task 내_키로만_받는_것과_닉네임이_아닌_글은_보내지_않는다()
    {
        var server = LookupServer.Fixtures();
        var client = Client(server);
        var sealedOcid = LookupServer.Sealed("시험하나");
        await Refused(Endpoint.CharacterList);
        await Refused(Endpoint.AccountId);
        await Refused(Endpoint.Enhancements(EnhancementKind.Starforce, GameDate.Parse("2026-12-01")!.Value, null));
        await Refused(Endpoint.Character(CharacterResource.Skills("6"), sealedOcid));
        await Refused(Endpoint.Character(CharacterResource.Scheduler, sealedOcid));
        await Refused(Endpoint.Character(CharacterResource.Union, sealedOcid));
        await Refused(Endpoint.Character(CharacterResource.Basic, sealedOcid, GameDate.Parse("2026-12-01")!.Value));
        await Refused(Endpoint.CharacterId("abcdefghijklm"), OpenApiFailure.InvalidParameter);
        await Refused(Endpoint.CharacterId("시험 하나"), OpenApiFailure.InvalidParameter);
        Assert.Empty(server.Requests);

        async Task Refused<T>(Endpoint<T> endpoint, OpenApiFailure failure = OpenApiFailure.KeyRequired) =>
            Assert.Equal(failure, (await Assert.ThrowsAsync<OpenApiException>(() => client.GetAsync(endpoint, cancellation: Cancellation))).Failure);
    }

    [Theory]
    [InlineData(429, "VISITOR_LIMIT", "하루 몫을 다 썼습니다.", "하루 몫을 다 썼습니다.", true)]
    [InlineData(503, "LOOKUP_UNAVAILABLE", "지금은 볼 수 없습니다.", "지금은 볼 수 없습니다.", true)]
    [InlineData(502, "LOOKUP_FAILED", "받지 못했습니다.", "받지 못했습니다.", false)]
    [InlineData(502, "LOOKUP_FAILED", "", null, false)]
    public async Task 서버가_적은_까닭을_그대로_전한다(int status, string name, string message, string? reason, bool suggestsKey)
    {
        var error = await Fail(new StubTransport(status, LookupServer.Error(name, message)));
        Assert.Equal((OpenApiFailure.LookupRefused, reason, suggestsKey), (error.Failure, error.Reason, error.SuggestsKey));
    }

    /// <summary>앞단이 몰린 요청을 막을 때는 JSON 이 아니라 글이 온다.</summary>
    [Fact]
    public async Task 까닭이_없거나_너무_길면_전하지_않고_넥슨의_코드는_그대로_읽는다()
    {
        Assert.Equal((OpenApiFailure.LookupRefused, null), Of(await Fail(new StubTransport(429, "요청이 몰려 받지 못했습니다."))));
        Assert.Equal((OpenApiFailure.LookupRefused, null), Of(await Fail(new StubTransport(429, LookupServer.Error("VISITOR_LIMIT", new string('가', 201))))));
        Assert.Equal((OpenApiFailure.InvalidParameter, null), Of(await Fail(new StubTransport(400, Stub.Error("OPENAPI00004")))));

        static (OpenApiFailure, string?) Of(OpenApiException error) => (error.Failure, error.Reason);
    }

    private static Task<OpenApiException> Fail(StubTransport server) =>
        Assert.ThrowsAsync<OpenApiException>(() => Client(server).GetAsync(Endpoint.Notices(NoticeSection.Events), cancellation: Cancellation));

    [Fact]
    public async Task 서버가_받아_둔_것은_넥슨에서_받은_때로_적는다()
    {
        var store = Open();
        var server = LookupServer.Fixtures();
        server.Age = TimeSpan.FromMinutes(4);
        await new SnapshotLoader(Client(server), store).RefreshAsync(CharacterResource.Stat, Raw, Cancellation);
        var saved = await store.LatestAsync(CharacterResource.Stat, Raw);
        Assert.InRange(DateTimeOffset.UtcNow - saved!.FetchedAt, TimeSpan.FromMinutes(4), TimeSpan.FromMinutes(5));

        server.Age = TimeSpan.FromDays(3);
        var (_, at) = await Client(server).ReceiveAsync(Endpoint.Notices(NoticeSection.Events), cancellation: Cancellation);
        Assert.InRange(DateTimeOffset.UtcNow - at, TimeSpan.FromMinutes(10), TimeSpan.FromMinutes(11));
    }

    [Theory]
    [InlineData("https://app.example.com", true), InlineData(" https://app.example.com/ ", true), InlineData("http://localhost:5000", true), InlineData("http://127.0.0.1:5000/", true)]
    [InlineData("http://app.example.com", false), InlineData("https://user:pw@app.example.com", false), InlineData("https://app.example.com/path", false), InlineData("https://app.example.com/?a=1", false)]
    [InlineData("file:///c:/a", false), InlineData("app.example.com", false), InlineData("", false), InlineData(null, false)]
    public void 서버의_주소는_https_이고_이_기기만_http_도_된다(string? text, bool isUsable) => Assert.Equal(isUsable, KeylessLookup.ParseServer(text) is not null);

    [Fact]
    public async Task 식별자를_바꾸면_받아_둔_것도_따라가고_이미_있는_것은_남긴다()
    {
        var store = Open();
        var at = DateTimeOffset.UtcNow;
        var (alone, both) = (LookupServer.Sealed("하나"), LookupServer.Sealed("둘"));
        await store.SaveCharacterAsync(new SavedCharacter(alone, "하나", "스카니아", "비숍", 280, CharacterOrigin.Manual));
        await store.SaveCharacterAsync(new SavedCharacter(both, "둘", "스카니아", "은월", 270, CharacterOrigin.Manual));
        await store.SaveCharacterAsync(new SavedCharacter("ocid-2", "둘", "스카니아", "은월", 270, CharacterOrigin.Account));
        await store.SaveLatestAsync(Stub.Fixture("stat"), CharacterResource.Stat, alone, at);
        await store.SaveLatestAsync(Stub.Fixture("stat"), CharacterResource.Stat, both, at.AddDays(-1));
        await store.SaveLatestAsync(Stub.Fixture("stat"), CharacterResource.Stat, "ocid-2", at);
        Assert.NotNull(await store.LatestAsync(CharacterResource.Stat, alone));

        await store.RenameCharacterAsync(alone, "ocid-1");
        await store.RenameCharacterAsync(both, "ocid-2");
        Assert.Equal([("ocid-1", CharacterOrigin.Manual, false), ("ocid-2", CharacterOrigin.Account, true)], (await store.CharactersAsync()).Select(item => (item.Ocid, item.Origin, item.IsAlsoAdded)));
        Assert.Null(await store.LatestAsync(CharacterResource.Stat, alone));
        Assert.NotNull(await store.LatestAsync(CharacterResource.Stat, "ocid-1"));
        Assert.Equal(at.ToUnixTimeSeconds(), (await store.LatestAsync(CharacterResource.Stat, "ocid-2"))!.FetchedAt.ToUnixTimeSeconds());
    }

    [Fact]
    public async Task 키_없이_받은_것만_30일이_지나면_지운다()
    {
        var store = Open();
        var today = GameDate.Parse("2026-12-31")!.Value;
        var (old, recent) = (today.AddDays(-31).Start, today.AddDays(-5).Start);
        await store.SaveLatestAsync(Stub.Fixture("stat"), CharacterResource.Stat, "sealed.1.old", old);
        await store.SaveLatestAsync(Stub.Fixture("stat"), CharacterResource.Stat, "sealed.1.recent", recent);
        await store.SaveLatestAsync(Stub.Fixture("stat"), CharacterResource.Stat, Raw, old);
        await store.DiscardKeylessAsync(today);
        Assert.Null(await store.LatestAsync(CharacterResource.Stat, "sealed.1.old"));
        Assert.NotNull(await store.LatestAsync(CharacterResource.Stat, "sealed.1.recent"));
        Assert.NotNull(await store.LatestAsync(CharacterResource.Stat, Raw));
    }
}
