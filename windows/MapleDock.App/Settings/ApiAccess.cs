using CommunityToolkit.Mvvm.ComponentModel;
using MapleDock.Core.Models;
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

    /// <summary>키를 새로 저장할 때마다 바뀐다.</summary>
    [ObservableProperty]
    public partial int KeyRevision { get; private set; }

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
        Account = AccountId.Parse(settings.Account);
    }

    public OpenApiClient? Client { get; private set; }

    /// <summary>키를 발급받은 계정. 아직 물어보지 않았으면 null. 키를 지워도 받아 둔 기록을 볼 수 있게 남긴다.</summary>
    public AccountId? Account { get; private set; }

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
        // 저장 도중에 앱이 꺼져도 새 키가 이전 계정으로 이어지지 않게 먼저 지운다.
        Remember(null);
        await keyStore.SaveAsync(key);
        SetAccount(null);
        Use(key);
        KeyRevision++;
    }

    public async Task DeleteKeyAsync()
    {
        await keyStore.DeleteAsync();
        settings.WeeklyBossPicks.Clear();
        settings.IncludesSoulPotential = false;
        settings.Save();
        Use(null);
    }

    /// <summary>계정을 물어본 결과를 기억한다. 그사이 키가 바뀌었으면 버린다.</summary>
    public void Confirm(AccountId account, OpenApiClient client)
    {
        if (client == Client) SetAccount(account);
    }

    public void Apply(CallLimits limits)
    {
        (settings.PerSecond, settings.PerDay) = (limits.PerSecond, limits.PerDay);
        settings.Save();
        limiter.Update(limits);
    }

    private void SetAccount(AccountId? account)
    {
        Account = account;
        Remember(account);
    }

    private void Remember(AccountId? account)
    {
        settings.Account = account?.Ouid;
        settings.Save();
    }

    private void Use(ApiKey? key)
    {
        // 앞의 키로 하던 수집이 남아 있어도 더 부르지 않게 한다.
        Client?.Revoke();
        limiter.Use(key);
        Client = key is null ? null : connect(key, limiter);
        KeyState = key is null ? KeyState.Missing : KeyState.Ready;
    }
}
