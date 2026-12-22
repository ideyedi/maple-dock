using CommunityToolkit.Mvvm.ComponentModel;
using MapleDock.Core.OpenApi;

namespace MapleDock.App.Settings;

public enum KeyState
{
    Loading,
    Missing,
    Ready,
    /// <summary>저장된 키를 읽지 못했다.</summary>
    Unavailable,
}

/// <summary>API 키와 호출 한도. 키가 있을 때만 클라이언트가 생긴다.</summary>
internal sealed partial class ApiAccess : ObservableObject
{
    private readonly IApiKeyStore keyStore;
    private readonly AppSettings settings;
    private readonly CallLimiter limiter;
    private readonly Func<ApiKey, CallLimiter, OpenApiClient> connect;

    [ObservableProperty]
    public partial KeyState KeyState { get; private set; }

    public ApiAccess(
        IApiKeyStore keyStore,
        ICallUsageStore usageStore,
        AppSettings settings,
        Func<ApiKey, CallLimiter, OpenApiClient>? connect = null)
    {
        this.keyStore = keyStore;
        this.settings = settings;
        this.connect = connect ?? ((key, limiter) => new OpenApiClient(key, limiter));
        limiter = new CallLimiter(Limits, usageStore);
    }

    public OpenApiClient? Client { get; private set; }

    public CallLimits Limits => new(settings.PerSecond, settings.PerDay);

    public int UsedToday => limiter.UsedToday;

    public async Task LoadAsync()
    {
        try
        {
            Use(await keyStore.LoadAsync());
        }
        catch (Exception)
        {
            KeyState = KeyState.Unavailable;
        }
    }

    public async Task SaveAsync(ApiKey key)
    {
        await keyStore.SaveAsync(key);
        Use(key);
    }

    public async Task DeleteKeyAsync()
    {
        await keyStore.DeleteAsync();
        Use(null);
    }

    public void Apply(CallLimits limits)
    {
        (settings.PerSecond, settings.PerDay) = (limits.PerSecond, limits.PerDay);
        settings.Save();
        limiter.Update(limits);
    }

    private void Use(ApiKey? key)
    {
        // 앞의 키로 하던 수집이 남아 있어도 더 부르지 않게 한다.
        Client?.Revoke();
        Client = key is null ? null : connect(key, limiter);
        KeyState = key is null ? KeyState.Missing : KeyState.Ready;
    }
}
