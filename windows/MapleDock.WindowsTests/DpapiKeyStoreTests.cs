using System.Runtime.Versioning;
using System.Text;
using MapleDock.App.KeyStore;
using MapleDock.Core.OpenApi;

[assembly: SupportedOSPlatform("windows")]

namespace MapleDock.WindowsTests;

public sealed class DpapiKeyStoreTests : IDisposable
{
    private readonly string folder = Path.Combine(Path.GetTempPath(), $"MapleDock-{Guid.NewGuid()}");

    private string KeyFile => Path.Combine(folder, "key.bin");

    [Fact]
    public async Task 저장하고_읽고_바꾸고_지운다()
    {
        Assert.Null(await new DpapiKeyStore(KeyFile).LoadAsync());
        await new DpapiKeyStore(KeyFile).SaveAsync(ApiKey.Parse("first-dummy")!);
        await new DpapiKeyStore(KeyFile).SaveAsync(ApiKey.Parse("second-dummy")!);
        Assert.Equal("second-dummy", (await new DpapiKeyStore(KeyFile).LoadAsync())?.Value);
        Assert.Equal([KeyFile], Directory.GetFiles(folder));
        Assert.DoesNotContain("second-dummy", Encoding.UTF8.GetString(await File.ReadAllBytesAsync(KeyFile, TestContext.Current.CancellationToken)));

        // 저장하다 꺼져 남은 임시 파일도 함께 지운다.
        await File.WriteAllBytesAsync(KeyFile + ".new", [1], TestContext.Current.CancellationToken);
        await new DpapiKeyStore(KeyFile).DeleteAsync();
        Assert.Empty(Directory.GetFiles(folder));
        Assert.Null(await new DpapiKeyStore(KeyFile).LoadAsync());
        await new DpapiKeyStore(KeyFile).DeleteAsync();
    }

    public void Dispose()
    {
        if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
    }
}
