namespace MapleDock.Core.OpenApi;

/// <summary>키를 기기에만 보관하는 저장소. 구현은 앱에 둔다.</summary>
public interface IApiKeyStore
{
    Task SaveAsync(ApiKey key);

    /// <summary>저장된 키가 없으면 null.</summary>
    Task<ApiKey?> LoadAsync();

    /// <summary>저장된 키가 없어도 오류로 보지 않는다.</summary>
    Task DeleteAsync();
}
