using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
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

/// <summary>API 키와 호출 한도. 키가 있으면 넥슨을 바로 부르고, 없으면 우리 서버를 거쳐 닉네임으로 찾은 캐릭터와 소식만 본다.</summary>
internal sealed partial class ApiAccess : ObservableObject
{
    private readonly IApiKeyStore keyStore;
    private readonly AppSettings settings;
    private readonly CallLimiter limiter;
    private readonly Func<ApiKey, CallLimiter, OpenApiClient> connect;
    private readonly Func<OpenApiClient>? connectKeyless;
    private OpenApiClient? keyless;
    /// <summary>새 키를 확인하며 받은 캐릭터 목록. 저장한 뒤의 불러오기가 한 번 쓰고 다시 부르지 않는다.</summary>
    private byte[]? checkedList;

    [ObservableProperty]
    public partial KeyState KeyState { get; private set; }

    /// <summary>키를 새로 저장할 때마다 바뀐다.</summary>
    [ObservableProperty]
    public partial int KeyRevision { get; private set; }

    public ApiAccess(
        IApiKeyStore keyStore,
        ICallUsageStore usageStore,
        AppSettings settings,
        Func<ApiKey, CallLimiter, OpenApiClient>? connect = null,
        Func<OpenApiClient>? connectKeyless = null)
    {
        this.connectKeyless = connectKeyless;
        this.keyStore = keyStore;
        this.settings = settings;
        this.connect = connect ?? ((key, limiter) => new OpenApiClient(key, limiter));
        limiter = new CallLimiter(Limits, usageStore);
        Account = AccountId.Parse(settings.Account);
    }

    /// <summary>내 키로 부르는 것. 키가 없으면 null.</summary>
    public OpenApiClient? Client { get; private set; }

    /// <summary>닉네임으로 찾은 캐릭터와 소식을 받는 것. 내 키가 없으면 우리 서버를 거친다. 스킬, 성장, 기록, 유니온, 주간 보스, 강화 이력은 이것으로 부르지 않는다.</summary>
    public OpenApiClient? Viewer => Client ?? keyless;

    /// <summary>이 앱에 서버 주소가 들어 있어 키가 없을 때 우리 서버를 거칠 수 있다.</summary>
    public bool CanLookUp => connectKeyless is not null;

    /// <summary>지금 우리 서버를 거쳐 본다.</summary>
    public bool IsKeyless => Client is null && keyless is not null;

    /// <summary>키를 넣는 화면을 보이라고 알린다.</summary>
    public event Action? KeyAsked;

    [RelayCommand]
    private void AskKey() => KeyAsked?.Invoke();

    /// <summary>키를 발급받은 계정. 아직 물어보지 않았으면 null. 키를 지워도 받아 둔 기록을 볼 수 있게 남긴다.</summary>
    public AccountId? Account { get; private set; }

    public CallLimits Limits => new(settings.PerSecond, settings.PerDay);

    public int UsedToday => limiter.UsedToday;

    /// <summary>기록 채우기와 이력 받기가 오늘 더 부를 수 있는 횟수.</summary>
    public int LeftToday => Math.Max(0, Limits.BackgroundPerDay - UsedToday);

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

    /// <summary>쓰던 키를 둔 채 새 키로 캐릭터 목록을 받아 본다. 받지 못하면 까닭을 던지고, 아무것도 바꾸지 않는다.</summary>
    /// <returns>받은 목록. <see cref="SaveAsync"/> 에 넘긴다.</returns>
    public async Task<byte[]> CheckAsync(ApiKey key, CancellationToken cancellation)
    {
        var list = await connect(key, limiter.For(key)).GetAsync(Endpoint.CharacterList, cancellation: cancellation);
        cancellation.ThrowIfCancellationRequested();
        Endpoint.CharacterList.Decode(list);
        return list;
    }

    public async Task SaveAsync(ApiKey key, byte[]? list = null)
    {
        // 저장 도중에 앱이 꺼져도 새 키가 이전 계정으로 이어지지 않게 먼저 지운다.
        Remember(null);
        try
        {
            await keyStore.SaveAsync(key);
        }
        catch (Exception)
        {
            Remember(Account);
            throw;
        }
        SetAccount(null);
        Use(key);
        checkedList = list;
        KeyRevision++;
    }

    public byte[]? TakeCheckedList()
    {
        var list = checkedList;
        checkedList = null;
        return list;
    }

    /// <summary>키를 지우라고 했을 때 함께 지울, 설정 밖에 둔 것.</summary>
    public Func<Task>? Forgetting { get; set; }

    /// <summary>키를 지우라고 했을 때. 키 없이 볼 때 적은 것도 지운다.</summary>
    public async Task ForgetKeyAsync()
    {
        if (Forgetting is { } forget) await forget();
        await DeleteKeyAsync();
    }

    /// <summary>키만 지운다. 넥슨이 키를 거절했을 때도 부르므로, 키 없이 볼 때 적은 것은 둔다.</summary>
    public async Task DeleteKeyAsync()
    {
        await keyStore.DeleteAsync();
        settings.WeeklyBossPicks.Clear();
        settings.IncludesSoulPotential = false;
        settings.NewsSeen.Clear();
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
        keyless?.Revoke();
        checkedList = null;
        keyless = key is null ? connectKeyless?.Invoke() : null;
        limiter.Use(key);
        Client = key is null ? null : connect(key, limiter);
        KeyState = key is null ? KeyState.Missing : KeyState.Ready;
    }
}
