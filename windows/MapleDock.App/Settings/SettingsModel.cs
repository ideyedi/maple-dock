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
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial string? KeyText { get; set; }

    [ObservableProperty]
    public partial string? Error { get; private set; }

    [ObservableProperty]
    public partial bool IsConfirmingDelete { get; set; }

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
        ShowLimits();
    }

    public AuctionModel Auction { get; }

    public UpdateModel Update { get; }

    public ErrorNotice Errors { get; }

    /// <summary>아직 보지 않은 오류가 있을 때 열렸다. 화면이 아래쪽의 오류 기록 칸을 보이는 자리로 민다.</summary>
    public bool RevealsErrors { get; }

    /// <summary>설정을 보고 있는데 오류 알림 줄을 눌렀다.</summary>
    public event Action? ErrorsRequested;

    public bool HasKey => access.KeyState == KeyState.Ready;
    public string KeyPrompt => HasKey ? "새 키로 바꾸기" : "발급받은 키 붙여 넣기";
    public string UsedToday => $"{access.UsedToday:N0}회";
    public Uri IssueAddress { get; } = new("https://openapi.nexon.com/");

    private bool CanSave => !string.IsNullOrEmpty(KeyText);

    private bool CanApply => Entered is { } limits && limits != access.Limits;

    private CallLimits? Entered => PerSecond is { } second && PerDay is { } day ? new CallLimits((int)second, (int)day) : null;

    /// <summary>오류 기록 칸을 보이는 자리로 밀고, 본 것으로 친다. 쓰고 있던 입력은 그대로 둔다.</summary>
    public void ShowErrors()
    {
        Errors.MarkSeen();
        ErrorsRequested?.Invoke();
    }

    [RelayCommand(CanExecute = nameof(CanSave))]
    private async Task SaveAsync()
    {
        if (ApiKey.Parse(KeyText ?? "") is not { } key)
        {
            Error = "키 형식이 아닙니다. 공백이나 한글이 섞였는지 확인해 주세요.";
            return;
        }
        await Perform("키를 저장하지 못했습니다.", async () =>
        {
            await access.SaveAsync(key);
            KeyText = null;
        });
    }

    [RelayCommand]
    private void AskDelete() => IsConfirmingDelete = true;

    [RelayCommand]
    private void CancelDelete() => IsConfirmingDelete = false;

    [RelayCommand]
    private async Task DeleteAsync()
    {
        IsConfirmingDelete = false;
        await Perform("키를 삭제하지 못했습니다.", access.DeleteKeyAsync);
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

    private async Task Perform(string failure, Func<Task> action)
    {
        try
        {
            await action();
            Error = null;
        }
        catch (Exception)
        {
            Error = failure;
        }
        OnPropertyChanged(nameof(HasKey));
        OnPropertyChanged(nameof(KeyPrompt));
    }
}
