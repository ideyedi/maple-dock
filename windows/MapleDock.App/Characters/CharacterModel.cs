using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MapleDock.App.Overview;
using MapleDock.App.Settings;
using MapleDock.App.Shared;
using MapleDock.Core.Models;
using MapleDock.Core.Storage;
using MapleDock.Core.Sync;

namespace MapleDock.App.Characters;

/// <summary>한 캐릭터의 최신 값. 저장된 것을 먼저 보여 주고, 없을 때만 저절로 받아 온다.</summary>
internal sealed partial class CharacterModel(string ocid, ApiAccess access, SnapshotStore store) : ObservableObject, IDisposable
{
    // 다른 캐릭터로 옮겨 가면 취소한다.
    private readonly CancellationTokenSource closing = new();

    public string Ocid => ocid;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Subtitle), nameof(Overview))]
    public partial LatestSnapshot<CharacterBasic>? Basic { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Overview))]
    public partial LatestSnapshot<CharacterStat>? Stat { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Subtitle))]
    [NotifyCanExecuteChangedFor(nameof(RefreshCommand))]
    public partial bool IsRefreshing { get; private set; }

    /// <summary>오류나 알림. 없으면 null.</summary>
    [ObservableProperty]
    public partial string? Notice { get; private set; }

    /// <summary>개요 화면. 아직 받지 않았으면 안내.</summary>
    public object Overview => Basic is { } basic && Stat is { } stat
        ? new OverviewModel(basic.Value, stat.Value)
        : new Guide("아직 불러온 정보가 없습니다");

    public string Subtitle => IsRefreshing
        ? "불러오는 중"
        : Basic is { } basic ? $"{basic.FetchedAt.ToLocalTime():M월 d일 HH:mm} 조회" : "";

    private bool CanRefresh => !IsRefreshing && access.Client is not null;

    public async Task OpenAsync()
    {
        await Capture(ReadSaved);
        if ((Basic is null || Stat is null) && CanRefresh) await RefreshAsync();
    }

    /// <summary>뒤에서 갱신된 값을 다시 읽는다. 사용자가 부른 일이 아니라 실패해도 알리지 않는다.</summary>
    public async Task ReloadAsync()
    {
        try
        {
            await ReadSaved();
        }
        catch (Exception)
        {
            // 보이던 값을 그대로 둔다.
        }
    }

    [RelayCommand(CanExecute = nameof(CanRefresh))]
    private async Task RefreshAsync()
    {
        if (access.Client is not { } client) return;
        IsRefreshing = true;
        await Capture(async () =>
        {
            var fetched = await new SnapshotLoader(client, store).RefreshStaleAsync(ocid, cancellation: closing.Token);
            await ReadSaved();
            if (!fetched) _ = ShowBriefly("받은 지 15분이 안 돼 다시 부르지 않았습니다. 서버 값도 평균 15분마다 바뀝니다.");
        });
        IsRefreshing = false;
    }

    public void Dispose()
    {
        closing.Cancel();
        closing.Dispose();
    }

    private async Task ReadSaved()
    {
        Basic = await store.LatestAsync(CharacterResource.Basic, ocid);
        Stat = await store.LatestAsync(CharacterResource.Stat, ocid);
    }

    private async Task ShowBriefly(string text)
    {
        Notice = text;
        await Task.Delay(TimeSpan.FromSeconds(5));
        if (Notice == text) Notice = null;
    }

    private async Task Capture(Func<Task> action)
    {
        Notice = null;
        try
        {
            await action();
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception error)
        {
            Notice = ErrorMessage.For(error);
        }
    }
}
