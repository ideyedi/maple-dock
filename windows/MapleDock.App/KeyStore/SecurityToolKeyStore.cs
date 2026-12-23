using System.Runtime.Versioning;
using MapleDock.Core.OpenApi;

namespace MapleDock.App.KeyStore;

/// <summary>로그인 키체인에 키를 둔다.</summary>
[SupportedOSPlatform("macos")]
internal sealed class SecurityToolKeyStore(string appId) : IApiKeyStore
{
    internal KeychainItem Item { get; } = new($"{appId}.openapi", "nexon-open-api");

    public Task SaveAsync(ApiKey key) => Item.SaveAsync(key.Value);

    public async Task<ApiKey?> LoadAsync() => await Item.LoadAsync() is { } text ? ApiKey.Parse(text) : null;

    public Task DeleteAsync() => Item.DeleteAsync();
}
