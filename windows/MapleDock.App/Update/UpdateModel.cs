using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MapleDock.App.Settings;
using MapleDock.Core.Update;

namespace MapleDock.App.Update;

/// <summary>새 버전 알림. 받거나 설치하지 않고 릴리스 페이지로 안내만 한다.</summary>
internal sealed partial class UpdateModel : ObservableObject
{
    private readonly Version current;
    private readonly AppSettings settings;
    private readonly Func<Task<AppRelease?>> latest;

    /// <summary>지금 앱보다 높은 버전.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AvailableText))]
    public partial AppRelease? Available { get; private set; }

    /// <summary>직접 확인한 결과. 자동 확인은 여기에 남기지 않는다.</summary>
    [ObservableProperty]
    public partial string? Result { get; private set; }

    public UpdateModel(Version current, AppSettings settings, Func<Task<AppRelease?>> latest)
    {
        this.current = current;
        this.settings = settings;
        this.latest = latest;
        // 오늘 이미 확인했어도 찾아 둔 새 버전은 계속 알린다.
        if (settings is { UpdateTag: { } tag, UpdatePage: { } page }) Available = Newer(AppRelease.Parse(tag, page));
    }

    public string CurrentText => $"현재 버전 {current.ToString(3)}";
    public string? AvailableText => Available is { } release ? $"새 버전 {release.Version}" : null;

    private static DateOnly Today => DateOnly.FromDateTime(DateTime.Now);

    public async Task CheckAutomaticallyAsync()
    {
        if (!ReleaseChecker.IsAutomaticCheckDue(settings.UpdateCheckedOn, Today)) return;
        try
        {
            await RefreshAsync();
        }
        catch (Exception)
        {
            // 저절로 한 확인의 실패는 알리지 않는다.
        }
    }

    [RelayCommand]
    private async Task CheckAsync()
    {
        Result = "확인 중";
        try
        {
            await RefreshAsync();
            Result = Available is null ? "최신 버전입니다" : null;
        }
        catch (Exception)
        {
            Result = "확인하지 못했습니다";
        }
    }

    private async Task RefreshAsync()
    {
        settings.UpdateCheckedOn = Today;
        settings.Save();
        var release = await latest();
        (settings.UpdateTag, settings.UpdatePage) = (release?.Tag, release?.Page.AbsoluteUri);
        settings.Save();
        Available = Newer(release);
    }

    private AppRelease? Newer(AppRelease? release) => release?.Version > current ? release : null;
}
