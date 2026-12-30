using CommunityToolkit.Mvvm.ComponentModel;
using MapleDock.App.Settings;
using MapleDock.App.Shared;
using MapleDock.Core.Models;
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

/// <param name="OnlyDay">하루만 채운 결과면 그날.</param>
internal sealed record BackfillNotice(string Ocid, GameDate? OnlyDay, string Text);

/// <summary>과거 기록 채우기. 다른 화면으로 옮겨 가도 이어지도록 앱에서 하나만 두고, 한 번에 한 캐릭터만 채운다.</summary>
internal sealed partial class BackfillRunner : ObservableObject
{
    private readonly ApiAccess access;
    private readonly SnapshotStore store;
    private CancellationTokenSource? cancellation;

    public BackfillRunner(ApiAccess access, SnapshotStore store)
    {
        this.access = access;
        this.store = store;
        access.PropertyChanged += (_, _) =>
        {
            // 앞의 키로 채운 결과라 새 키에는 맞지 않는다. 오늘 부를 몫도 키마다 다르다.
            Notice = null;
            OnPropertyChanged(nameof(CanStart));
        };
    }

    /// <summary>키가 있고 채우는 중인 것이 없다.</summary>
    public bool CanStart => Run is null && access.Client is not null;

    [ObservableProperty]
    public partial BackfillRun? Run { get; private set; }

    [ObservableProperty]
    public partial BackfillProgress Progress { get; private set; } = new();

    /// <summary>마지막으로 끝난 채우기의 결과. 다 채웠으면 null.</summary>
    [ObservableProperty]
    public partial BackfillNotice? Notice { get; private set; }

    /// <summary>끝나거나 멈출 때까지 기다린다. 채우는 중이거나 키가 없으면 아무것도 하지 않는다.</summary>
    public Task Start(BackfillPlan plan, string ocid)
    {
        if (Run is not null || access.Client is not { } client) return Task.CompletedTask;
        Run = new BackfillRun(ocid, plan);
        Progress = new BackfillProgress();
        Notice = null;
        cancellation = new CancellationTokenSource();
        var token = cancellation.Token;
        return RunAsync(client, plan, ocid, token);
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

        var isOnlyDay = plan.OnlyDay is not null;
        string? text = null;
        try
        {
            await loader.BackfillAsync(plan, ocid, reporter, cancellation: token);
            if (Run?.Progress.Skipped is > 0 and var skipped)
            {
                text = isOnlyDay ? "아직 서버에 기록이 없습니다. 잠시 뒤 다시 받아 주세요." : $"{skipped}일은 서버에 기록이 없어 건너뛰었습니다.";
            }
        }
        catch (OperationCanceledException)
        {
            text = "멈췄습니다." + (isOnlyDay ? "" : " 다시 누르면 남은 날부터 이어집니다.");
        }
        catch (OpenApiException error) when (error.Failure == OpenApiFailure.DailyLimitReached)
        {
            text = "새로고침에 쓸 몫을 남기고 오늘의 호출을 다 썼습니다. " + (isOnlyDay ? "내일 다시 받을 수 있습니다." : "내일 남은 날부터 이어서 채울 수 있습니다.");
        }
        catch (Exception error)
        {
            text = ErrorMessage.For(error) + (isOnlyDay ? "" : " 받은 기록은 저장했고, 남은 날부터 이어서 채울 수 있습니다.");
        }
        finally
        {
            cancellation?.Dispose();
            cancellation = null;
            // 그사이 키를 지우거나 바꿨으면 이어서 받을 것이 없다.
            Notice = text is null || access.Client != client ? null : new BackfillNotice(ocid, plan.OnlyDay, text);
            Run = null;
        }
    }
}
