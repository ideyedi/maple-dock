using MapleDock.App.Settings;
using MapleDock.Core.Models;
using MapleDock.Core.OpenApi;

namespace MapleDock.Tests.App;

public class ApiAccessTests : StoreTests
{
    private static readonly AccountId Mine = AccountId.Parse("mine")!;

    private ApiAccess Access(MemoryKeyStore keys) => new(keys, new MemoryUsageStore(), AppSettings.Load(File));

    [Fact]
    public async Task 알아낸_계정은_다시_켜거나_키를_지워도_남는다()
    {
        var access = Access(new MemoryKeyStore("dummy"));
        await access.LoadAsync();
        Assert.Null(access.Account);
        access.Confirm(Mine, access.Client!);
        await access.DeleteKeyAsync();
        Assert.Equal(Mine, access.Account);
        Assert.Equal(Mine, Access(new MemoryKeyStore()).Account);
    }

    [Fact]
    public async Task 오늘_쓴_횟수는_키마다_센다()
    {
        var transport = new StubTransport(200, "{}");
        var access = new ApiAccess(new MemoryKeyStore("dummy"), new MemoryUsageStore(), new AppSettings(), (key, limiter) => new OpenApiClient(key, limiter, transport));
        await access.LoadAsync();
        await access.Client!.GetAsync(Endpoint.CharacterList, cancellation: Cancellation);
        Assert.Equal(1, access.UsedToday);
        await access.SaveAsync(ApiKey.Parse("other")!);
        Assert.Equal(0, access.UsedToday);
        await access.DeleteKeyAsync();
        await access.SaveAsync(ApiKey.Parse("dummy")!);
        Assert.Equal(1, access.UsedToday);
    }

    [Fact]
    public async Task 새_키를_저장하기_전에_앞의_계정을_먼저_지운다()
    {
        var keys = new MemoryKeyStore("dummy");
        var access = Access(keys);
        await access.LoadAsync();
        access.Confirm(Mine, access.Client!);
        var saved = "";
        keys.Saving = () => saved = AppSettings.Load(File).Account;
        await access.SaveAsync(ApiKey.Parse("other")!);
        Assert.Null(saved);
        Assert.Null(access.Account);
        Assert.Equal(1, access.KeyRevision);
    }

    [Fact]
    public async Task 물어보는_사이에_키가_바뀌면_계정을_버린다()
    {
        var access = Access(new MemoryKeyStore("dummy"));
        await access.LoadAsync();
        var old = access.Client!;
        await access.SaveAsync(ApiKey.Parse("other")!);
        access.Confirm(Mine, old);
        Assert.Null(access.Account);
        await access.DeleteKeyAsync();
        access.Confirm(Mine, old);
        Assert.Null(AppSettings.Load(File).Account);
    }
}
