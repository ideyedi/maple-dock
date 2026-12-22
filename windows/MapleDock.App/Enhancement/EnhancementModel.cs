using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MapleDock.App.Settings;
using MapleDock.App.Shared;
using MapleDock.Core.Models;
using MapleDock.Core.OpenApi;
using MapleDock.Core.Storage;
using MapleDock.Core.Sync;

namespace MapleDock.App.Enhancement;

public enum EnhancementPeriod
{
    Week = 7,
    Month = 30,
    Quarter = 90,
}

internal sealed record EnhancementPeriodTab(EnhancementPeriod Period, string Title, bool IsSelected)
{
    public IBrush Background => IsSelected ? ThemeBrushes.Raised : ThemeBrushes.Surface;
    public IBrush BorderBrush => IsSelected ? ThemeBrushes.Maple : ThemeBrushes.Line;
}

internal sealed record CharacterFilterChoice(string? Name, string Label);

internal sealed record StarforceStatRow(string Stage, int Tries, int Successes, string Rate, int Destroyed, IBrush DestroyedBrush);

internal sealed record PotentialStatRow(string Source, int Tries, int GradeUps, string Rate);

/// <summary>계정의 강화 통계. 다른 화면으로 옮겨 가도 받기가 이어지도록 앱에서 하나만 둔다.</summary>
internal sealed partial class EnhancementModel : ObservableObject
{
    private const string AllCharactersLabel = "모든 캐릭터";

    private readonly ApiAccess access;
    private readonly SnapshotStore store;
    private CancellationTokenSource? cancellation;
    private bool isUpdatingChoices;

    [ObservableProperty]
    public partial EnhancementPeriod Period { get; set; } = EnhancementPeriod.Week;

    [ObservableProperty]
    public partial IReadOnlyList<EnhancementPeriodTab> PeriodTabs { get; private set; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<CharacterFilterChoice> CharacterChoices { get; private set; } = [];

    [ObservableProperty]
    public partial bool ShowsCharacterPicker { get; private set; }

    private string? selectedCharacter;

    public CharacterFilterChoice? SelectedCharacterChoice
    {
        get => CharacterChoices.FirstOrDefault(choice => choice.Name == selectedCharacter) ?? CharacterChoices.FirstOrDefault();
        set
        {
            if (isUpdatingChoices || value is null || value.Name == selectedCharacter) return;
            selectedCharacter = value.Name;
            OnPropertyChanged();
            _ = LoadAsync();
        }
    }

    [ObservableProperty]
    public partial EnhancementPlan? Plan { get; private set; }

    [ObservableProperty]
    public partial bool IsFetching { get; private set; }

    [ObservableProperty]
    public partial double ProgressValue { get; private set; }

    [ObservableProperty]
    public partial double ProgressMaximum { get; private set; } = 1;

    [ObservableProperty]
    public partial string ProgressText { get; private set; } = "";

    [ObservableProperty]
    public partial string? StatusText { get; private set; }

    [ObservableProperty]
    public partial bool ShowsFetchButton { get; private set; }

    [ObservableProperty]
    public partial bool CanFetch { get; private set; }

    [ObservableProperty]
    public partial string? Notice { get; private set; }

    [ObservableProperty]
    public partial bool HasStatistics { get; private set; }

    [ObservableProperty]
    public partial bool IsEmpty { get; private set; }

    [ObservableProperty]
    public partial string EmptyTitle { get; private set; } = "";

    [ObservableProperty]
    public partial string? EmptyDescription { get; private set; }

    [ObservableProperty]
    public partial string StarforceSummary { get; private set; } = "";

    [ObservableProperty]
    public partial IReadOnlyList<StarforceStatRow> StarforceRows { get; private set; } = [];

    [ObservableProperty]
    public partial string? ScrollNotice { get; private set; }

    [ObservableProperty]
    public partial string PotentialSummary { get; private set; } = "";

    [ObservableProperty]
    public partial IReadOnlyList<PotentialStatRow> PotentialRows { get; private set; } = [];

    public EnhancementModel(ApiAccess access, SnapshotStore store)
    {
        this.access = access;
        this.store = store;
        BuildPeriodTabs();
        this.access.PropertyChanged += async (_, change) =>
        {
            if (change.PropertyName == nameof(ApiAccess.KeyRevision)) await LoadAsync();
            SyncFetchControl();
        };
    }

    public async Task LoadAsync()
    {
        var last = GameDate.LatestRecorded(DateTimeOffset.UtcNow);
        var first = last.AddDays(1 - (int)Period);
        try
        {
            var account = await EnsureAccountAsync();
            if (account is null)
            {
                Clear();
                SyncFetchControl();
                return;
            }
            var characters = await store.EnhancedCharactersAsync(account);
            if (selectedCharacter is not null && !characters.Contains(selectedCharacter))
            {
                selectedCharacter = null;
            }
            var plan = await store.EnhancementPlanAsync(account, first, last);
            var stats = await store.EnhancementStatisticsAsync(account, first, last, selectedCharacter);
            if (account != access.Account) return;

            isUpdatingChoices = true;
            CharacterChoices =
            [
                new CharacterFilterChoice(null, AllCharactersLabel),
                .. characters.Select(name => new CharacterFilterChoice(name, name)),
            ];
            ShowsCharacterPicker = characters.Count > 1;
            isUpdatingChoices = false;
            OnPropertyChanged(nameof(SelectedCharacterChoice));

            Plan = plan;
            ApplyStatistics(stats, plan.CallCount == 0);
            Notice = null;
        }
        catch (Exception error)
        {
            Clear();
            Notice = ErrorMessage.For(error);
        }
        SyncFetchControl();
    }

    [RelayCommand]
    private async Task SelectPeriod(EnhancementPeriod period)
    {
        if (Period == period) return;
        Period = period;
        BuildPeriodTabs();
        await LoadAsync();
    }

    [RelayCommand]
    private void Fetch()
    {
        if (IsFetching || Plan is not { CallCount: > 0 } plan || plan.Account != access.Account || access.Client is not { } client) return;
        IsFetching = true;
        ProgressMaximum = Math.Max(plan.CallCount, 1);
        ProgressValue = 0;
        ProgressText = $"0 / {plan.CallCount}건";
        Notice = null;
        cancellation = new CancellationTokenSource();
        var token = cancellation.Token;
        SyncFetchControl();
        _ = RunFetchAsync(client, plan, token);
    }

    [RelayCommand]
    private void Stop() => cancellation?.Cancel();

    private async Task RunFetchAsync(OpenApiClient client, EnhancementPlan plan, CancellationToken token)
    {
        var loader = new SnapshotLoader(client, store);
        var reporter = new Progress<int>(finished =>
        {
            ProgressValue = finished;
            ProgressText = $"{finished} / {plan.CallCount}건";
        });
        try
        {
            await loader.LoadEnhancementsAsync(plan, reporter, token);
        }
        catch (OperationCanceledException)
        {
            Notice = "멈췄습니다. 다시 누르면 남은 날부터 이어집니다.";
        }
        catch (OpenApiException error) when (error.Failure == OpenApiFailure.DailyLimitReached)
        {
            Notice = "새로고침에 쓸 몫을 남기고 오늘의 호출을 다 썼습니다. 내일 남은 날부터 이어서 받을 수 있습니다.";
        }
        catch (Exception error)
        {
            Notice = ErrorMessage.For(error) + " 받은 날까지는 저장했습니다.";
        }
        finally
        {
            cancellation?.Dispose();
            cancellation = null;
            IsFetching = false;
            if (access.Client is null || access.Client == client) await LoadAsync();
            SyncFetchControl();
        }
    }

    private async Task<AccountId?> EnsureAccountAsync()
    {
        if (access.Account is { } saved) return saved;
        if (access.Client is not { } client) return null;
        var loaded = await new SnapshotLoader(client, store).LoadAccountAsync();
        access.Confirm(loaded, client);
        return access.Account;
    }

    private void Clear()
    {
        isUpdatingChoices = true;
        CharacterChoices = [];
        ShowsCharacterPicker = false;
        isUpdatingChoices = false;
        Plan = null;
        HasStatistics = false;
        IsEmpty = false;
        StarforceRows = [];
        PotentialRows = [];
        ScrollNotice = null;
    }

    private void ApplyStatistics(EnhancementStatistics stats, bool isComplete)
    {
        var empty = stats.Starforce.Count == 0 && stats.Potential.Count == 0 && stats.ScrollTries == 0;
        IsEmpty = empty;
        HasStatistics = !empty;
        if (empty)
        {
            EmptyTitle = isComplete ? "이 기간에는 강화하지 않았습니다" : "받아 둔 강화 이력이 없습니다";
            EmptyDescription = isComplete ? null : "위의 이력 받기를 누르면 어제까지의 이력을 받아 옵니다.";
            return;
        }

        var sfTries = stats.Starforce.Sum(row => row.Tries);
        var sfDestroyed = stats.Starforce.Sum(row => row.Destroyed);
        StarforceSummary = $"{sfTries}회 시도, 파괴 {sfDestroyed}회";
        StarforceRows =
        [
            .. stats.Starforce.Select(row => new StarforceStatRow(
                $"{row.Star} → {row.Star + 1}성",
                row.Tries,
                row.Successes,
                GameDateText.PercentText(row.Successes, row.Tries),
                row.Destroyed,
                ThemeBrushes.CountBrush(row.Destroyed))),
        ];
        ScrollNotice = stats.ScrollTries > 0
            ? $"주문서나 특수 재화로 올린 {stats.ScrollTries}회는 표에서 뺐습니다."
            : null;

        PotentialSummary = $"{stats.Potential.Sum(row => row.Tries)}회";
        PotentialRows =
        [
            .. stats.Potential.Select(row => new PotentialStatRow(
                row.Source,
                row.Tries,
                row.GradeUps,
                GameDateText.PercentText(row.GradeUps, row.Tries))),
        ];
    }

    private void BuildPeriodTabs()
    {
        PeriodTabs =
        [
            new EnhancementPeriodTab(EnhancementPeriod.Week, "7일", Period == EnhancementPeriod.Week),
            new EnhancementPeriodTab(EnhancementPeriod.Month, "30일", Period == EnhancementPeriod.Month),
            new EnhancementPeriodTab(EnhancementPeriod.Quarter, "90일", Period == EnhancementPeriod.Quarter),
        ];
    }

    private void SyncFetchControl()
    {
        if (IsFetching)
        {
            StatusText = null;
            ShowsFetchButton = false;
            CanFetch = false;
            return;
        }
        if (Plan is { } plan)
        {
            if (plan.CallCount == 0)
            {
                StatusText = "이 기간의 이력이 모두 있습니다.";
                ShowsFetchButton = false;
                CanFetch = false;
            }
            else
            {
                StatusText = $"호출 {plan.CallCount}건 이상";
                ShowsFetchButton = true;
                CanFetch = access.Client is not null;
            }
        }
        else
        {
            StatusText = null;
            ShowsFetchButton = false;
            CanFetch = false;
        }
    }
}
