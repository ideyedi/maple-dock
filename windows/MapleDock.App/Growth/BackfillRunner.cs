using CommunityToolkit.Mvvm.ComponentModel;
using MapleDock.App.Settings;
using MapleDock.App.Shared;
using MapleDock.Core.OpenApi;
using MapleDock.Core.Storage;
using MapleDock.Core.Sync;

namespace MapleDock.App.Growth;

internal sealed class BackfillRun(string ocid, BackfillPlan plan)
{
    public string Ocid { get; } = ocid;
    public BackfillPlan Plan { get; } = plan;
    public BackfillProgress Progress { get; set; } = new();
}

/// <summary>과거 기록 채우기. 다른 화면으로 옮겨 가도 이어지도록 앱에서 하나만 두고, 한 번에 한 캐릭터만 채운다.</summary>
internal sealed partial class BackfillRunner(ApiAccess access, SnapshotStore store) : ObservableObject
{
    private CancellationTokenSource? cancellation;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsRunning))]
    public partial BackfillRun? Run { get; private set; }

    [ObservableProperty]
    public partial BackfillProgress Progress { get; private set; } = new();

    /// <summary>마지막으로 끝난 채우기의 결과. 다 채웠으면 null.</summary>
    [ObservableProperty]
    public partial (string Ocid, string Text)? Notice { get; private set; }

    public bool IsRunning => Run is not null;

    public void Start(BackfillPlan plan, string ocid)
    {
        if (Run is not null || access.Client is not { } client) return;
        Run = new BackfillRun(ocid, plan);
        Progress = new BackfillProgress();
        Notice = null;
        cancellation = new CancellationTokenSource();
        var token = cancellation.Token;
        _ = RunAsync(client, plan, ocid, token);
    }

    public void Stop() => cancellation?.Cancel();

    private async Task RunAsync(OpenApiClient client, BackfillPlan plan, string ocid, CancellationToken token)
    {
        var loader = new SnapshotLoader(client, store);
        var reporter = new Progress<BackfillProgress>(progress =>
        {
            if (Run is { } current && current.Ocid == ocid)
            {
                current.Progress = progress;
                Progress = progress;
            }
        });

        string? text = null;
        try
        {
            await loader.BackfillAsync(plan, ocid, reporter, cancellation: token);
            if (Run?.Progress.Skipped is > 0 and var skipped) text = $"{skipped}일은 서버에 기록이 없어 건너뛰었습니다.";
        }
        catch (OperationCanceledException)
        {
            text = "멈췄습니다. 다시 누르면 남은 날부터 이어집니다.";
        }
        catch (OpenApiException error) when (error.Failure == OpenApiFailure.DailyLimitReached)
        {
            text = "새로고침에 쓸 몫을 남기고 오늘의 호출을 다 썼습니다. 내일 남은 날부터 이어서 채울 수 있습니다.";
        }
        catch (Exception error)
        {
            text = ErrorMessage.For(error) + " 받은 기록은 저장했고, 남은 날부터 이어서 채울 수 있습니다.";
        }
        finally
        {
            cancellation?.Dispose();
            cancellation = null;
            Notice = text is null ? null : (ocid, text);
            Run = null;
        }
    }
}
