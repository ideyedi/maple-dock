using MapleDock.App.Shared;
using MapleDock.Core.Models;
using MapleDock.Core.OpenApi;
using MapleDock.Core.Storage;

namespace MapleDock.Tests.App;

/// <summary>한꺼번에 받는 일이 오늘의 몫을 넘을 때 붙이는 글. 웹의 limitText 와 같다.</summary>
public class LimitTextTests : StoreTests
{
    [Theory]
    [InlineData(300, "")]
    [InlineData(299, " · 오늘은 빈 날까지만 채울 수 있습니다")]
    [InlineData(200, " · 오늘은 빈 날까지만 채울 수 있습니다")]
    [InlineData(199, " · 오늘은 약 49일까지")]
    [InlineData(3, " · 오늘 몫은 다 썼습니다")]
    public void 빈_날이_있으면_그것이_며칠까지_되는지_적는다(int left, string text)
    {
        var last = GameDate.Parse("2026-06-30")!.Value;
        var days = Enumerable.Range(0, 50).Select(index => last.AddDays(-index)).ToList();
        Assert.Equal(text, LimitText.For(left, new BackfillPlan(last.AddDays(-49), last, days, 10, 300) { DetailCalls = 100 }));
    }

    [Theory]
    [InlineData(100, "")]
    [InlineData(55, " · 오늘은 약 5일까지")]
    [InlineData(0, " · 오늘 몫은 다 썼습니다")]
    public void 심볼과_HEXA_만_남았으면_그_날수를_적는다(int left, string text)
    {
        var last = GameDate.Parse("2026-06-30")!.Value;
        Assert.Equal(text, LimitText.For(left, new BackfillPlan(last.AddDays(-9), last, [], 10, 100) { DetailCalls = 100 }));
    }

    [Theory]
    [InlineData(40, "")]
    [InlineData(35, " · 오늘 소울 잠재능력은 약 5일까지")]
    [InlineData(30, " · 오늘 소울 잠재능력은 받지 못합니다")]
    [InlineData(29, " · 오늘은 약 9일까지")]
    [InlineData(2, " · 오늘 몫은 다 썼습니다")]
    public async Task 강화는_소울_잠재능력을_맨_뒤에_센다(int left, string text)
    {
        var last = GameDate.Parse("2026-06-30")!.Value;
        var plan = await Open().EnhancementPlanAsync(AccountId.Parse("account")!, last.AddDays(-9), last, includesSoul: true);
        Assert.Equal((40, 10), (plan.CallCount, plan.SoulCalls));
        Assert.Equal(text, LimitText.For(left, plan));
    }

    [Fact]
    public void 까닭_없이_몰려서_막히면_잠시_뒤에_하라고_적는다() =>
        Assert.Equal("요청이 몰려 받지 못했습니다. 1분 뒤에 다시 시도해 주세요.", ErrorMessage.For(new OpenApiException(OpenApiFailure.LookupRefused, 429)));
}
