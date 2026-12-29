using Avalonia.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MapleDock.App.Shared;

namespace MapleDock.App.Auction;

/// <summary>웹 옥션 화면이 앱에 열어 주는 조작.</summary>
internal interface IAuctionBrowser
{
    /// <summary>페이지를 그리는 자리.</summary>
    Control View { get; }

    /// <summary>열린 페이지가 바뀌었다.</summary>
    event Action<Uri>? Moved;

    /// <summary>연결하지 못해 보일 페이지가 없으면 true, 페이지가 열리면 false.</summary>
    event Action<bool>? UnreachableChanged;

    /// <summary>브라우저를 띄우지 못했다.</summary>
    event Action<Exception>? Failed;

    void Open(Uri address);
    void Back();
    void Reload();
    Task ClearDataAsync();
}

/// <summary>웹 옥션을 띄울 브라우저. 운영체제마다 다르다.</summary>
internal interface IAuctionBrowserSource
{
    /// <summary>로그인 유지를 앱이 맡아, 켜고 끌 수 있다.</summary>
    bool CanKeepLogin { get; }

    /// <summary>로그인할 때 따로 체크하지 않아도 앱을 껐다 켠 뒤 로그인이 남는다. 끄면 보관한 것도 지운다.</summary>
    bool KeepsLogin { get; set; }

    /// <summary>로그인 유지를 껐지만 보관한 것을 지우지 못했으면 true, 풀리면 false.</summary>
    event Action<bool>? LeftoverChanged;

    IAuctionBrowser Create();

    /// <summary>브라우저를 만들지 않은 채 남아 있는 로그인과 사이트 자료를 지운다.</summary>
    Task ClearDataAsync();
}

/// <summary>앱에서 보고 있는 캐릭터. 웹 옥션은 캐릭터를 하나 골라 들어가므로 어느 캐릭터로 볼지 알려 준다.</summary>
internal sealed record AuctionCharacter(string Name, string World, int Level)
{
    /// <summary>공식 안내의 이용 조건.</summary>
    public const int RequiredLevel = 200;

    public bool IsEligible => Level >= RequiredLevel;
    public string Text => $"{Name} · {World} · Lv.{Level}";
    public Uri? WorldImage => MapleImage.World(World);
}

internal sealed partial class AuctionModel : ObservableObject
{
    private static readonly Uri Home = new("https://auction.maplestory.nexon.com/");
    // 옥션이 캐릭터를 고르게 하는 화면. 로그인할 때마다 옥션이 골라 둔 캐릭터를 지운다.
    private static readonly Uri CharacterSelect = new(Home, "character-select");
    private static readonly HashSet<string> SignInHosts = ["nxlogin.nexon.com", "signin.nexon.com"];

    private readonly IAuctionBrowserSource browsers;
    private IAuctionBrowser? browser;

    public AuctionModel(IAuctionBrowserSource browsers)
    {
        this.browsers = browsers;
        browsers.LeftoverChanged += value => HasLeftover = value;
    }

    /// <summary>지금 열린 페이지의 서버 이름. 로그인하기 전에 어느 사이트인지 볼 수 있게 한다.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NeedsSignInTip), nameof(IsSecure), nameof(IsInsecure))]
    public partial string? CurrentHost { get; private set; }

    /// <summary>자물쇠는 https 일 때만 보인다. 서버 이름이 길면 앞의 http:// 가 잘리므로 따로 알린다.</summary>
    public bool IsSecure => CurrentHost is { } host && !host.Contains("://", StringComparison.Ordinal);

    public bool IsInsecure => CurrentHost?.StartsWith("http://", StringComparison.Ordinal) == true;

    public bool CanKeepLogin => browsers.CanKeepLogin;

    public bool KeepsLogin
    {
        get => browsers.KeepsLogin;
        set
        {
            if (browsers.KeepsLogin == value) return;
            browsers.KeepsLogin = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(NeedsSignInTip));
        }
    }

    /// <summary>로그인 유지를 껐는데 보관한 로그인이 남아 있다.</summary>
    [ObservableProperty]
    public partial bool HasLeftover { get; private set; }

    /// <summary>연결하지 못해 페이지 대신 보이는 안내.</summary>
    [ObservableProperty]
    public partial Guide? Offline { get; private set; }

    [ObservableProperty]
    public partial string? ClearResult { get; private set; }

    [ObservableProperty]
    public partial bool IsConfirmingClear { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasCharacter), nameof(CharacterHint), nameof(IsCharacterBlocked))]
    public partial AuctionCharacter? Character { get; set; }

    public bool HasCharacter => Character is not null;

    /// <summary>레벨이 모자라 옥션에서 고를 수 없는 캐릭터다.</summary>
    public bool IsCharacterBlocked => Character is { IsEligible: false };

    public string CharacterHint => Character switch
    {
        null => "",
        { IsEligible: false } => $"웹 옥션은 {AuctionCharacter.RequiredLevel}레벨부터 쓸 수 있습니다",
        _ => "옥션의 캐릭터 선택에서 이 캐릭터를 고르세요",
    };

    /// <summary>넥슨 로그인 화면에 와 있어, 로그인이 남게 하는 방법을 알려 줘야 한다.</summary>
    public bool NeedsSignInTip => !browsers.KeepsLogin && CurrentHost is { } host && SignInHosts.Contains(host);

    public IAuctionBrowser CreateBrowser() => browsers.Create();

    /// <summary>화면에 붙인 브라우저를 이어받아 옥션을 연다.</summary>
    public void Attach(IAuctionBrowser browser)
    {
        this.browser = browser;
        browser.Moved += address => CurrentHost = HostText(address);
        browser.UnreachableChanged += value => Offline = value ? Guide.Offline(ReloadCommand) : null;
        browser.Open(Home);
    }

    /// <summary>비슷하게 생긴 글자로 속이지 못하게 국제화 이름은 변환된 그대로, https 가 아니면 앞을 붙여 보인다.</summary>
    internal static string HostText(Uri address) =>
        address.Scheme == Uri.UriSchemeHttps ? address.IdnHost : $"{address.Scheme}://{address.IdnHost}";

    [RelayCommand]
    private void GoHome() => browser?.Open(Home);

    [RelayCommand]
    private void GoCharacterSelect() => browser?.Open(CharacterSelect);

    [RelayCommand]
    private void GoBack() => browser?.Back();

    [RelayCommand]
    private void Reload() => browser?.Reload();

    [RelayCommand]
    private void AskClear() => (IsConfirmingClear, ClearResult) = (true, null);

    [RelayCommand]
    private void CancelClear() => IsConfirmingClear = false;

    /// <summary>쿠키와 저장된 데이터를 모두 지워 로그인을 푼다.</summary>
    [RelayCommand]
    private async Task ClearAsync()
    {
        IsConfirmingClear = false;
        ClearResult = "지우는 중";
        try
        {
            if (browser is not null)
            {
                await browser.ClearDataAsync();
                browser.Open(Home);
            }
            else
            {
                await browsers.ClearDataAsync();
            }
            ClearResult = "지웠습니다";
        }
        catch (Exception)
        {
            ClearResult = "지우지 못했습니다";
        }
    }
}
