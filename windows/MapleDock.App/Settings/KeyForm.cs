using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MapleDock.Core.OpenApi;

namespace MapleDock.App.Settings;

/// <summary>API 키를 넣고 저장하고 지운다. 키가 없을 때의 첫 화면과 설정이 함께 쓴다.</summary>
/// <param name="error">처음부터 보일 까닭. 앞서 넣은 키가 거절되어 다시 받을 때 쓴다.</param>
internal sealed partial class KeyForm(ApiAccess access, string? error = null) : ObservableObject
{
    public const string Rejected = "API 키가 올바르지 않습니다. 키를 다시 복사해 붙여 넣어 주세요.";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial string? Text { get; set; }

    [ObservableProperty]
    public partial string? Error { get; private set; } = error;

    [ObservableProperty]
    public partial bool IsConfirmingDelete { get; private set; }

    /// <summary>저장한 키로 계정의 캐릭터를 불러 맞는지 보는 중이다.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SaveText))]
    public partial bool IsChecking { get; set; }

    public string SaveText => IsChecking ? "확인하는 중" : "저장";

    /// <summary>보던 화면으로 돌아간다. 키가 없으면 볼 것이 없는 첫 화면에서는 null 이다.</summary>
    public System.Windows.Input.ICommand? CloseCommand { get; init; }

    public bool CanClose => CloseCommand is not null;

    /// <summary>키 없이 보다가 열었으면 넣어서 얻는 것을 적는다.</summary>
    public string Title => CanClose ? "내 API 키 넣기" : "API 키를 넣어 주세요";

    /// <summary>키 없이도 볼 수 있는 앱이다. 그때 무엇이 우리 서버를 거치는지 적는다.</summary>
    public bool CanLookUp => access.CanLookUp;

    public bool HasKey => access.KeyState == KeyState.Ready;
    public string Prompt => HasKey ? "새 키로 바꾸기" : "발급받은 키 붙여 넣기";

    /// <summary>넥슨 Open API 의 애플리케이션 등록.</summary>
    public Uri IssueAddress { get; } = new("https://openapi.nexon.com/ko/my-application/create-app/");

    private bool CanSave => !string.IsNullOrEmpty(Text);

    [RelayCommand(CanExecute = nameof(CanSave))]
    private async Task SaveAsync()
    {
        if (ApiKey.Parse(Text ?? "") is not { } key)
        {
            Error = "키 형식이 아닙니다. 공백이나 한글이 섞였는지 확인해 주세요.";
            return;
        }
        await Perform("키를 저장하지 못했습니다.", async () =>
        {
            await access.SaveAsync(key);
            Text = null;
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
        await Perform("키를 지우지 못했습니다.", access.DeleteKeyAsync);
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
        ShowKeyState();
    }

    /// <summary>키가 있는지를 다시 보인다. 키를 읽는 동안 연 설정은 다 읽은 뒤에 바뀐다.</summary>
    public void ShowKeyState()
    {
        OnPropertyChanged(nameof(HasKey));
        OnPropertyChanged(nameof(Prompt));
    }
}
