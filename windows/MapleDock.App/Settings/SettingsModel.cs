using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MapleDock.App.Auction;
using MapleDock.App.Shared;
using MapleDock.App.Update;
using MapleDock.Core.OpenApi;

namespace MapleDock.App.Settings;

internal sealed partial class SettingsModel : ObservableObject
{
    private readonly ApiAccess access;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ApplyCommand))]
    public partial decimal? PerSecond { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ApplyCommand))]
    public partial decimal? PerDay { get; set; }

    public SettingsModel(ApiAccess access, AuctionModel auction, UpdateModel update, ErrorNotice? errors = null)
    {
        Auction = auction;
        Update = update;
        Errors = errors ?? new ErrorNotice(null);
        RevealsErrors = Errors.HasNew;
        Errors.MarkSeen();
        this.access = access;
        Key = new KeyForm(access) { KeepsOld = true };
        ShowLimits();
    }

    public KeyForm Key { get; }

    public AuctionModel Auction { get; }

    public UpdateModel Update { get; }

    public ErrorNotice Errors { get; }

    /// <summary>아직 보지 않은 오류가 있을 때 열렸다. 화면이 아래쪽의 오류 기록 칸을 보이는 자리로 민다.</summary>
    public bool RevealsErrors { get; }

    /// <summary>설정을 보고 있는데 오류 알림 줄을 눌렀다.</summary>
    public event Action? ErrorsRequested;

    public string UsedToday => $"{access.UsedToday:N0}회";

    private bool CanApply => Entered is { } limits && limits != access.Limits;

    private CallLimits? Entered => PerSecond is { } second && PerDay is { } day ? new CallLimits((int)second, (int)day) : null;

    /// <summary>키가 바뀌었거나 새 키로 목록을 받았다. 오늘 쓴 횟수는 키마다 다르다.</summary>
    public void ShowKey()
    {
        Key.ShowKeyState();
        OnPropertyChanged(nameof(UsedToday));
    }

    /// <summary>오류 기록 칸을 보이는 자리로 밀고, 본 것으로 친다. 쓰고 있던 입력은 그대로 둔다.</summary>
    public void ShowErrors()
    {
        Errors.MarkSeen();
        ErrorsRequested?.Invoke();
    }

    [RelayCommand(CanExecute = nameof(CanApply))]
    private void Apply()
    {
        access.Apply(Entered!);
        ShowLimits();
    }

    private void ShowLimits()
    {
        (PerSecond, PerDay) = (access.Limits.PerSecond, access.Limits.PerDay);
        ApplyCommand.NotifyCanExecuteChanged();
    }
}
