using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace MapleDock.App.Auction;

/// <summary>웹 옥션 화면이 앱에 열어 주는 조작.</summary>
internal interface IAuctionBrowser
{
    /// <summary>열린 페이지가 바뀌었다.</summary>
    event Action<Uri>? Moved;
    void Open(Uri address);
    Task ClearDataAsync();
}

/// <param name="dataFolder">로그인 상태가 남는 폴더. 정하지 않으면 실행 파일 옆에 생긴다.</param>
internal sealed partial class AuctionModel(string dataFolder) : ObservableObject
{
    private static readonly Uri Home = new("https://auction.maplestory.nexon.com/");

    private IAuctionBrowser? browser;

    public string DataFolder => dataFolder;

    /// <summary>지금 열린 페이지의 서버 이름. 로그인하기 전에 어느 사이트인지 볼 수 있게 한다.</summary>
    [ObservableProperty]
    public partial string? CurrentHost { get; private set; }

    [ObservableProperty]
    public partial string? ClearResult { get; private set; }

    [ObservableProperty]
    public partial bool IsConfirmingClear { get; private set; }

    public void Attach(IAuctionBrowser browser)
    {
        this.browser = browser;
        browser.Moved += address => CurrentHost = HostText(address);
        browser.Open(Home);
    }

    /// <summary>비슷하게 생긴 글자로 속이지 못하게 국제화 이름은 변환된 그대로, https 가 아니면 앞을 붙여 보인다.</summary>
    internal static string HostText(Uri address) =>
        address.Scheme == Uri.UriSchemeHttps ? address.IdnHost : $"{address.Scheme}://{address.IdnHost}";

    [RelayCommand]
    private void GoHome() => browser?.Open(Home);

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
            else if (Directory.Exists(dataFolder))
            {
                // 이번에 옥션을 열지 않았으면 쓰는 프로그램이 없다.
                await Task.Run(() => Directory.Delete(dataFolder, recursive: true));
            }
            ClearResult = "지웠습니다";
        }
        catch (Exception)
        {
            ClearResult = "지우지 못했습니다";
        }
    }
}
