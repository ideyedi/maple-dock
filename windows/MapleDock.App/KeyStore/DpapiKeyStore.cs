using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;
using MapleDock.Core.OpenApi;

namespace MapleDock.App.KeyStore;

/// <summary>윈도우 데이터 보호(DPAPI)로 암호화해 파일에 둔다. 같은 PC의 같은 윈도우 사용자만 풀 수 있다.</summary>
[SupportedOSPlatform("windows")]
internal sealed class DpapiKeyStore(string path) : IApiKeyStore
{
    private string Draft => path + ".new";

    public async Task SaveAsync(ApiKey key)
    {
        var sealedKey = ProtectedData.Protect(Encoding.UTF8.GetBytes(key.Value), null, DataProtectionScope.CurrentUser);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        // 쓰다가 꺼져도 앞서 저장한 키가 깨지지 않게 다 쓴 뒤에 바꾼다.
        await File.WriteAllBytesAsync(Draft, sealedKey);
        File.Move(Draft, path, overwrite: true);
    }

    public async Task<ApiKey?> LoadAsync()
    {
        if (!File.Exists(path)) return null;
        var opened = ProtectedData.Unprotect(await File.ReadAllBytesAsync(path), null, DataProtectionScope.CurrentUser);
        return ApiKey.Parse(Encoding.UTF8.GetString(opened));
    }

    public Task DeleteAsync()
    {
        File.Delete(path);
        File.Delete(Draft);
        return Task.CompletedTask;
    }
}
