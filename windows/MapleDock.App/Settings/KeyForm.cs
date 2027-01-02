using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MapleDock.App.Shared;
using MapleDock.Core.OpenApi;

namespace MapleDock.App.Settings;

/// <summary>API 키를 넣고 저장하고 지운다. 키가 없을 때의 첫 화면과 설정이 함께 쓴다.</summary>
/// <param name="error">처음부터 보일 까닭. 앞서 넣은 키가 거절되어 다시 받을 때 쓴다.</param>
internal sealed partial class KeyForm(ApiAccess access, string? error = null) : ObservableObject
{
    public const string Rejected = "API 키가 올바르지 않습니다. 키를 다시 복사해 붙여 넣어 주세요.";

    public const string Dropped = "화면을 옮겨 새 키를 확인하지 못했습니다. 쓰던 키는 그대로입니다.";

    /// <summary>저장하기 전에 새 키를 확인하는 일.</summary>
    private CancellationTokenSource? checking;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial string? Text { get; set; }

    [ObservableProperty]
    public partial string? Error { get; private set; } = error;

    [ObservableProperty]
    public partial bool IsConfirmingDelete { get; private set; }

    /// <summary>넣은 키로 계정의 캐릭터를 불러 맞는지 보는 중이다.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SaveText))]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial bool IsChecking { get; set; }

    public string SaveText => IsChecking ? "확인하는 중" : "저장";

    /// <summary>쓰던 키가 있으면 새 키로 캐릭터 목록을 받은 뒤에만 바꾼다. 첫 화면은 쓰던 키가 없거나 거절됐을 때만 나와 바로 저장한다.</summary>
    public bool KeepsOld { get; init; }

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

    private bool CanSave => !IsChecking && !string.IsNullOrEmpty(Text);

    [RelayCommand(CanExecute = nameof(CanSave))]
    private async Task SaveAsync()
    {
        if (ApiKey.Parse(Text ?? "") is not { } key)
        {
            Error = "키 형식이 아닙니다. 공백이나 한글이 섞였는지 확인해 주세요.";
            return;
        }
        byte[]? list = null;
        if (KeepsOld && access.KeyState != KeyState.Missing)
        {
            list = await CheckAsync(key);
            if (list is null) return;
        }
        await Perform("키를 저장하지 못했습니다.", async () =>
        {
            await access.SaveAsync(key, list);
            Text = null;
        });
    }

    /// <summary>새 키로 받은 캐릭터 목록. 받지 못했거나 그만두었으면 null.</summary>
    private async Task<byte[]?> CheckAsync(ApiKey key)
    {
        using var cancellation = checking = new CancellationTokenSource();
        (Error, IsChecking) = (null, true);
        try
        {
            return await access.CheckAsync(key, cancellation.Token);
        }
        catch (OperationCanceledException)
        {
            return null;
        }
        catch (Exception error)
        {
            Error = $"{(error is OpenApiException { Failure: OpenApiFailure.InvalidKey } ? Rejected : ErrorMessage.For(error))} 쓰던 키는 그대로입니다.";
            return null;
        }
        finally
        {
            (checking, IsChecking) = (null, false);
        }
    }

    /// <summary>확인하던 중에 화면을 떠나거나 키를 지웠으면 넣은 키를 쓰지 않는다. 버린 것이 있으면 true.</summary>
    public bool DropUnchecked()
    {
        checking?.Cancel();
        return checking is not null;
    }

    /// <summary>저장한 키를 넥슨이 거절했다. 틀린 키를 두면 키 없이 보던 것도 보지 못한다. 지우고 까닭을 적는다.</summary>
    public Task RejectAsync() => Perform("키를 지우지 못했습니다.", access.DeleteKeyAsync, Rejected);

    [RelayCommand]
    private void AskDelete() => IsConfirmingDelete = true;

    [RelayCommand]
    private void CancelDelete() => IsConfirmingDelete = false;

    [RelayCommand]
    private async Task DeleteAsync()
    {
        IsConfirmingDelete = false;
        DropUnchecked();
        await Perform("키를 지우지 못했습니다.", access.ForgetKeyAsync);
    }

    /// <param name="reason">마친 뒤에도 보일 까닭.</param>
    private async Task Perform(string failure, Func<Task> action, string? reason = null)
    {
        Error = reason;
        try
        {
            await action();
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
