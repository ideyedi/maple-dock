using System.Runtime.Versioning;
using MapleDock.App.KeyStore;
using MapleDock.App.Platform;
using MapleDock.Core.OpenApi;

[assembly: SupportedOSPlatform("macos")]

namespace MapleDock.MacTests;

/// <summary>로그인 키체인에 시험용 이름으로 더미 값만 넣고 끝나면 지운다.</summary>
public sealed class SecurityToolKeyStoreTests : IAsyncLifetime
{
    private readonly SecurityToolKeyStore store = new($"qa.mapledock.{Guid.NewGuid():N}");
    private readonly string folder = Directory.CreateTempSubdirectory("MapleDock-").FullName;

    public ValueTask InitializeAsync() => ValueTask.CompletedTask;

    public async ValueTask DisposeAsync()
    {
        await store.DeleteAsync();
        Directory.Delete(folder, recursive: true);
    }

    [Fact]
    public async Task 저장하고_읽고_바꾸고_지운다()
    {
        Assert.Null(await store.LoadAsync());
        await store.SaveAsync(ApiKey.Parse("first-dummy")!);
        // 명령 줄에서 뜻이 있는 글자도 그대로 돌아온다.
        await store.SaveAsync(ApiKey.Parse("second\"$dummy'\\;")!);
        Assert.Equal("second\"$dummy'\\;", (await store.LoadAsync())?.Value);
        await store.DeleteAsync();
        Assert.Null(await store.LoadAsync());
        await store.DeleteAsync();
    }

    [Fact]
    public void 이름은_앱_ID_를_따르고_개발_빌드는_배포한_앱의_키에_닿지_않는다()
    {
        var shipped = new SecurityToolKeyStore("com.ideyedi.MapleDock").Item;
        Assert.Equal(("com.ideyedi.MapleDock.openapi", "nexon-open-api"), (shipped.Service, shipped.Account));
        Assert.NotEqual(shipped.Service, new SecurityToolKeyStore(AppIdentity.Id).Item.Service);
    }

    [Fact]
    public async Task 비밀값은_인자가_아니라_표준_입력으로_넘긴다()
    {
        var item = new KeychainItem("qa.mapledock.fake", "fake") { Tool = Script($"echo \"$@\" > '{folder}/args'; cat > '{folder}/input'") };
        await item.SaveAsync("dummy");
        Assert.Equal("-i\n", Read("args"));
        Assert.Equal("add-generic-password -U -s qa.mapledock.fake -a fake -X 64756d6d79\n", Read("input"));
    }

    [Fact]
    public async Task 응답이_없거나_실패하면_오류로_알린다()
    {
        var stuck = new KeychainItem("qa.mapledock.fake", "fake") { Tool = Script("exec sleep 30"), Timeout = TimeSpan.FromMilliseconds(300) };
        await Assert.ThrowsAsync<TimeoutException>(stuck.LoadAsync);
        var failing = new KeychainItem("qa.mapledock.fake", "fake") { Tool = Script("exit 51") };
        await Assert.ThrowsAsync<IOException>(failing.LoadAsync);
    }

    private string Read(string name) => File.ReadAllText(Path.Combine(folder, name));

    private string Script(string body)
    {
        var path = Path.Combine(folder, Guid.NewGuid().ToString("N"));
        File.WriteAllText(path, $"#!/bin/sh\n{body}\n");
        File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        return path;
    }
}
