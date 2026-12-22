using MapleDock.App.Shared;
using MapleDock.Core.Models;
using MapleDock.Core.OpenApi;

namespace MapleDock.Tests;

/// <summary>서버가 약속과 다른 응답을 보내도 저장소를 더럽히거나 앱이 죽지 않아야 한다.</summary>
public class BrokenResponseTests : StoreTests
{
    private static readonly GameDate Day = Stub.Day("2026-12-21");

    private static async Task<OpenApiFailure> Failure(Func<Task> action) => (await Assert.ThrowsAsync<OpenApiException>(action)).Failure;

    [Theory]
    [InlineData("<html>점검</html>"), InlineData(""), InlineData("[]"), InlineData("null"), InlineData("\"점검\""), InlineData("""{"character_level":""")]
    public async Task JSON_객체가_아니면_저장된_값을_덮지_않는다(string body)
    {
        var store = Open();
        await Loader(new StubTransport(200, Stub.FixtureText("stat")), store).RefreshAsync(CharacterResource.Stat, "a", Cancellation);
        var broken = Loader(new StubTransport(200, body), store);
        Assert.Equal(OpenApiFailure.MalformedResponse, await Failure(() => broken.RefreshAsync(CharacterResource.Stat, "a", Cancellation)));
        Assert.Equal(OpenApiFailure.MalformedResponse, await Failure(() => broken.LoadRecordAsync(CharacterResource.Stat, "a", Day, cancellation: Cancellation)));
        Assert.Equal(OpenApiFailure.MalformedResponse, await Failure(() => Stub.Client(new StubTransport(200, body)).GetAsync(Endpoint.CharacterList, cancellation: Cancellation)));
        Assert.NotNull(await store.LatestAsync(CharacterResource.Stat, "a"));
        Assert.Equal("응답을 해석하지 못했습니다.", ErrorMessage.For(new OpenApiException(OpenApiFailure.MalformedResponse)));
        Assert.False(await store.HasRecordAsync(CharacterResource.Stat, "a", Day));
    }
}
