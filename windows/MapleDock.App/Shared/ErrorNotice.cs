using System.ComponentModel;
using System.Diagnostics;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace MapleDock.App.Shared;

/// <summary>
/// 넘기고 계속 돈 오류가 있었다는 것과 그 기록이 어디 있는지를 화면에 알린다.
/// 오류 내용은 보이지 않는다(<see cref="ErrorLog"/>). 사이드바의 알림 줄과 설정의 오류 기록 칸이 함께 본다.
/// </summary>
internal sealed partial class ErrorNotice : ObservableObject
{
    private readonly ErrorLog? log;
    private readonly Func<string, bool> open;
    private readonly Action<Action> post;

    // 화면 스레드로 아직 넘기지 않은 건수. 몰려 와도 화면은 한 번만 고친다.
    private int arrived;

    /// <param name="log">없으면 아무것도 알리지 않는다(시험에서 기록 파일 없이 화면을 조립할 때).</param>
    /// <param name="open">파일을 여는 일. 시험에서 바꿔 끼운다.</param>
    /// <param name="post">화면 스레드로 넘기는 일.</param>
    public ErrorNotice(ErrorLog? log, Func<string, bool>? open = null, Action<Action>? post = null)
    {
        this.log = log;
        this.open = open ?? OpenWithDefaultProgram;
        this.post = post ?? (action => Dispatcher.UIThread.Post(action));
        if (log is not null) log.Written += OnWritten;
        Refresh();
    }

    /// <summary>이번 실행에서 적힌 오류 가운데 설정에서 아직 보지 않은 건수.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNew), nameof(NewText))]
    public partial int NewCount { get; private set; }

    /// <summary>기록 파일이 마지막으로 적힌 때. 지난 실행에서 적힌 것도 센다.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasRecord), nameof(RecordText))]
    [NotifyCanExecuteChangedFor(nameof(OpenCommand))]
    public partial DateTimeOffset? LastWrittenAt { get; private set; }

    [ObservableProperty]
    public partial string? OpenError { get; private set; }

    public bool HasNew => NewCount > 0;

    /// <summary>줄 하나에 건수만 바뀐다. 오류마다 줄이 늘지 않는다.</summary>
    public string NewText => $"처리하지 못한 오류 {NewCount:N0}건";

    public bool HasRecord => LastWrittenAt is not null;

    public string RecordText => LastWrittenAt is { } at ? $"마지막 기록 {at.LocalTimeText()}" : "기록된 오류가 없습니다";

    public string? Path => log?.Path;

    /// <summary>사용자가 설정에서 오류 기록 칸을 봤다. 새 오류가 날 때까지 알림 줄을 거둔다.</summary>
    public void MarkSeen()
    {
        Refresh();
        NewCount = 0;
    }

    /// <summary>기록 파일을 다시 본다. 켜 둔 사이 사용자가 파일을 지웠을 수 있다.</summary>
    public void Refresh()
    {
        LastWrittenAt = log?.LastWrittenAt;
        if (!HasRecord) OpenError = null;
    }

    [RelayCommand(CanExecute = nameof(HasRecord))]
    private void Open()
    {
        Refresh();
        if (log is null || !HasRecord) return;
        OpenError = open(log.Path) ? null : "열지 못했습니다. 아래 경로의 파일을 직접 열어 주세요.";
        MarkSeen();
    }

    private void OnWritten()
    {
        // 같은 오류가 잇달아 나도 넘기는 일은 하나만 걸어 둔다.
        if (Interlocked.Increment(ref arrived) == 1) post(Flush);
    }

    private void Flush()
    {
        var count = Interlocked.Exchange(ref arrived, 0);
        Refresh();
        NewCount += count;
    }

    /// <summary>확장자에 이어진 기본 프로그램(보통 메모장)으로 연다.</summary>
    private static bool OpenWithDefaultProgram(string path)
    {
        try
        {
            using var started = Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
            return true;
        }
        catch (Exception failure) when (failure is Win32Exception or IOException or InvalidOperationException)
        {
            return false;
        }
    }
}
