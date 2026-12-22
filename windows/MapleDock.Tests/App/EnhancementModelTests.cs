using MapleDock.App.Enhancement;
using MapleDock.Core.Models;

namespace MapleDock.Tests.App;

public class EnhancementModelTests : StoreTests
{
    [Fact]
    public async Task 기간을_좁혀_강화가_없으면_앞서_보던_표를_남기지_않는다()
    {
        var store = Open();
        var last = GameDate.LatestRecorded(DateTimeOffset.UtcNow);
        // 보름 전에 두 캐릭터가 강화했다. 30일에는 들고 7일에는 들지 않는다.
        var day = last.AddDays(-15).ToString();
        var seed = new StubTransport(address =>
        {
            var kind = address.Resource();
            var items = kind == "starforce" && address.Query("date") == day
                ? string.Join(",", new[] { "가", "가", "나" }.Select((name, index) =>
                    $$"""{"id":"s{{index}}","item_upgrade_result":"성공","before_starforce_count":10,"after_starforce_count":11,"upgrade_item":"","character_name":"{{name}}","date_create":"{{day}}T12:00:00.000+09:00"}"""))
                : "";
            return (200, $$"""{"count":0,"next_cursor":null,"{{kind}}_history":[{{items}}]}""");
        });
        var account = AccountId.Parse("account")!;
        await Loader(seed, store, perDay: 1000).LoadEnhancementsAsync(
            await store.EnhancementPlanAsync(account, last.AddDays(-29), last), cancellation: Cancellation);

        var app = new TestApp(store, new MemoryKeyStore("dummy"), Server.Fixtures());
        await app.Access.LoadAsync();
        var model = new EnhancementModel(app.Access, store);
        await model.SelectPeriodCommand.ExecuteAsync(EnhancementPeriod.Month);
        await model.LoadAsync();
        Assert.True(model.HasStatistics);
        Assert.Equal(["가", "나"], model.CharacterRows.Select(row => row.Name));
        Assert.True(model.ShowsCharacterRows);
        Assert.Equal("3", model.Tiles[0].Value);
        Assert.Equal(30, model.DayBars.Count);
        Assert.Single(model.DayBars, bar => bar.StarforceHeight > 0);

        await model.SelectPeriodCommand.ExecuteAsync(EnhancementPeriod.Week);
        Assert.True(model.IsEmpty);
        Assert.False(model.ShowsCharacterRows);
        Assert.Empty(model.CharacterRows);
        Assert.Empty(model.Tiles);
        Assert.Empty(model.DayBars);
    }
}
