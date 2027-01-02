using System.ComponentModel;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MapleDock.App.Settings;
using MapleDock.App.Shared;
using MapleDock.Core.Models;
using MapleDock.Core.Storage;

namespace MapleDock.App.Growth;

internal sealed record RangeTab(HistoryRange Range, string Title, bool IsSelected);

/// <summary>한 캐릭터의 저장된 기록과 비어 있는 날.</summary>
internal sealed partial class GrowthModel : ObservableObject, IDisposable
{
    private readonly string ocid;
    private readonly GameDate earliest;
    private readonly SnapshotStore store;
    private readonly BackfillRunner runner;
    private readonly ApiAccess access;
    private List<DailyRecord> history = [];

    [ObservableProperty]
    public partial HistoryRange Range { get; set; } = HistoryRange.Quarter;

    [ObservableProperty]
    public partial IReadOnlyList<RangeTab> RangeTabs { get; private set; } = [];

    [ObservableProperty]
    public partial BackfillPlan? Plan { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEmpty), nameof(WaitGuide))]
    public partial bool IsLoading { get; private set; } = true;

    /// <summary>저장된 기록을 읽지 못한 까닭. 캐릭터 화면 위의 알림에 적는다.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEmpty), nameof(WaitGuide))]
    public partial string? Error { get; private set; }

    [ObservableProperty]
    public partial IReadOnlyList<DailyRecord> Records { get; private set; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<DailyGrowth> Growth { get; private set; } = [];

    [ObservableProperty]
    public partial string? Notice { get; private set; }

    [ObservableProperty]
    public partial string? StatusText { get; private set; }

    [ObservableProperty]
    public partial string? ProgressText { get; private set; }

    [ObservableProperty]
    public partial double ProgressValue { get; private set; }

    [ObservableProperty]
    public partial double ProgressMaximum { get; private set; } = 1;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEmpty))]
    public partial bool IsBackfillingThis { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEmpty))]
    public partial bool IsBackfillingOther { get; private set; }

    [ObservableProperty]
    public partial bool CanStartBackfill { get; private set; }

    [ObservableProperty]
    public partial bool ShowsStartButton { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEmpty), nameof(WaitGuide))]
    public partial bool HasRecords { get; private set; }

    [ObservableProperty]
    public partial bool HasGrowth { get; private set; }

    /// <summary>
    /// 빈 화면 안내를 보인다. 읽지 못한 것은 없는 것과 달라 따로 알리고,
    /// 채우는 동안에는 채우기 버튼이 없으니 그것을 누르라고 하지 않는다.
    /// </summary>
    public bool IsEmpty => !IsLoading && Error is null && !HasRecords && !IsBackfillingThis && !IsBackfillingOther;

    /// <summary>저장된 기록에서 보일 값을 다시 뽑는 중이다. 끝나면 차트가 나온다.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(WaitGuide))]
    public partial bool IsRebuilding { get; private set; }

    /// <summary>처음 읽는 중이거나 읽지 못해 보일 것이 없을 때의 안내.</summary>
    public Guide? WaitGuide => IsRebuilding ? null
        : Error is not null ? HasRecords ? null : Guide.Failed("정보를 불러오지 못했습니다", RetryCommand)
        : IsLoading ? new Guide("정보를 불러오는 중") : null;

    [RelayCommand]
    private Task Retry() => LoadAsync();

    public Guide EmptyGuide { get; } = new("저장된 과거 기록이 없습니다", "위의 기록 채우기를 누르면 어제까지의 기록을 받아 옵니다.", GuideArt.History);

    public PresetChoice Presets { get; }

    /// <summary>차트마다 고른 날.</summary>
    public ChartPick PowerPick { get; }

    public ChartPick LevelPick { get; }

    public ChartPick GrowthPick { get; }

    /// <summary>기록의 이날 보기와 같은 화면을 연다.</summary>
    public Action<GameDate> OpenDay { get; init; } = _ => { };

    /// <summary>전투력 차트에 그릴 기록. 프리셋을 골랐으면 그 프리셋을 적용한 날만.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<DailyRecord> PowerRecords { get; private set; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPower))]
    public partial IReadOnlyList<PresetPowerText> PowerSummary { get; private set; } = [];

    public bool HasPower => PowerSummary.Count > 0;

    [ObservableProperty]
    public partial string LevelSummary { get; private set; } = "";

    /// <summary>다음 레벨까지의 예상. 고른 기간과 관계없이 모든 기록에서 셈한다.</summary>
    [ObservableProperty]
    public partial string? LevelForecastText { get; private set; }

    [ObservableProperty]
    public partial string GrowthSummary { get; private set; } = "";

    public GrowthModel(string ocid, GameDate? createdOn, SnapshotStore store, BackfillRunner runner, ApiAccess access)
    {
        this.ocid = ocid;
        this.store = store;
        this.runner = runner;
        this.access = access;
        earliest = createdOn is { } created && created > GameDate.FirstRecorded ? created : GameDate.FirstRecorded;
        Presets = new PresetChoice(ApplyPreset);
        (PowerPick, LevelPick, GrowthPick) = (new(ReleaseOthers), new(ReleaseOthers), new(ReleaseOthers));
        BuildRangeTabs();
        this.runner.PropertyChanged += OnRunnerChanged;
        this.access.PropertyChanged += OnAccessChanged;
        SyncRunnerState();
    }

    public async Task LoadAsync()
    {
        try
        {
            IsRebuilding = await store.IsRebuildingAsync(ocid);
            history = await store.HistoryAsync(ocid, earliest);
            Error = null;
        }
        catch (Exception error)
        {
            Error = ErrorMessage.For(error);
        }
        IsRebuilding = false;
        LevelForecastText = GrowthText.Forecast(LevelForecast.From(history, LastDay));
        ApplyRange();
        await UpdatePlanAsync();
        IsLoading = false;
        UpdateNotice();
        SyncRunnerState();
    }

    [RelayCommand]
    private async Task SelectRange(HistoryRange range)
    {
        if (Range == range) return;
        Range = range;
        BuildRangeTabs();
        ApplyRange();
        await UpdatePlanAsync();
        SyncRunnerState();
    }

    /// <summary>고른 기간에 채울 것이 없으면 있는 가장 짧은 기간을 고른다. 기록이 가리킨 심볼·HEXA 가 없는 날을 먼저 찾는다.</summary>
    public async Task ShowUnfilledAsync()
    {
        List<(HistoryRange Range, BackfillPlan Plan)> plans = [];
        try
        {
            foreach (var range in HistoryRangeExtensions.AllRanges.Prepend(Range)) plans.Add((range, await store.BackfillPlanAsync(ocid, range.FirstDay(LastDay, earliest), LastDay)));
        }
        catch (Exception)
        {
            // 세지 못했으면 고른 기간을 그대로 둔다.
            return;
        }
        if (plans.Where(item => item.Plan.DetailDays > 0).Concat(plans.Where(item => !item.Plan.IsEmpty)).ToList() is [var found, ..]) await SelectRange(found.Range);
    }

    [RelayCommand]
    private void StartBackfill()
    {
        if (Plan is { IsEmpty: false } plan) _ = runner.Start(plan, ocid);
    }

    [RelayCommand]
    private void StopBackfill() => runner.Stop();

    public void Dispose()
    {
        runner.PropertyChanged -= OnRunnerChanged;
        access.PropertyChanged -= OnAccessChanged;
    }

    /// <summary>Dispose 로 떼어 둔 것을 다시 듣는다. 그사이 달라진 것은 LoadAsync 가 읽는다.</summary>
    public void Resume()
    {
        Dispose();
        runner.PropertyChanged += OnRunnerChanged;
        access.PropertyChanged += OnAccessChanged;
        SyncRunnerState();
        UpdateNotice();
    }

    private GameDate LastDay => GameDate.LatestRecorded(DateTimeOffset.UtcNow);
    private GameDate FirstDay => Range.FirstDay(LastDay, earliest);

    private void BuildRangeTabs()
    {
        RangeTabs =
        [
            .. HistoryRangeExtensions.AllRanges.Select(range => new RangeTab(range, range.Title(), range == Range)),
        ];
    }

    private void ApplyRange()
    {
        var first = FirstDay;
        var filtered = history.Where(record => record.Date >= first).ToList();
        var growth = DailyGrowth.From(history).Where(item => item.Date >= first).ToList();
        Records = filtered;
        Growth = growth;
        HasRecords = filtered.Count > 0;
        HasGrowth = growth.Count > 0;

        Presets.Update(PresetPower.Choices(filtered));
        ApplyPreset();

        LevelSummary = GrowthText.Level(filtered);
        GrowthSummary = GrowthText.Daily(filtered, growth);
        LevelPick.Update(ChartDay.Level(filtered));
        GrowthPick.Update(ChartDay.Daily(growth));
    }

    private void ReleaseOthers(ChartPick picked)
    {
        foreach (var pick in new[] { PowerPick, LevelPick, GrowthPick }.Where(pick => pick != picked)) pick.Release();
    }

    private void ApplyPreset()
    {
        PowerRecords = Presets.Selected is { } preset ? [.. Records.Where(record => record.Preset == preset)] : Records;
        PowerSummary = PresetPowerText.From(PowerRecords);
        PowerPick.Update(ChartDay.Power(PowerRecords));
    }

    private async Task UpdatePlanAsync()
    {
        var range = Range;
        BackfillPlan? plan = null;
        try
        {
            plan = await store.BackfillPlanAsync(ocid, FirstDay, LastDay);
        }
        catch (Exception)
        {
            // 세지 못했으면 채우기 버튼을 두지 않는다.
        }
        // 그사이 기간을 바꿨으면 그쪽이 다시 센다.
        if (range == Range) Plan = plan;
    }

    private async void OnRunnerChanged(object? sender, PropertyChangedEventArgs change)
    {
        if (runner.Run is null)
        {
            // 끝나면 다시 센 뒤에 한 번에 바꾼다. 앞의 계획으로 채우기 버튼이 잠깐 보였다 사라지지 않게 한다.
            if (change.PropertyName == nameof(BackfillRunner.Run)) await LoadAsync();
            return;
        }
        SyncRunnerState();
        UpdateNotice();
    }

    private void OnAccessChanged(object? sender, PropertyChangedEventArgs change) => SyncRunnerState();

    private void UpdateNotice()
    {
        // 기록 탭에서 하루만 받은 결과는 그 탭에 적는다.
        Notice = runner.Notice is { } notice && notice.Ocid == ocid && notice.OnlyDay == Plan?.OnlyDay ? notice.Text : null;
    }

    private void SyncRunnerState()
    {
        if (runner.Run is { } run)
        {
            IsBackfillingThis = run.Ocid == ocid;
            IsBackfillingOther = run.Ocid != ocid;
            ShowsStartButton = false;
            CanStartBackfill = false;
            if (IsBackfillingThis)
            {
                var progress = runner.Progress;
                // 빈 날을 다 채운 뒤에 심볼·HEXA 를 받는다. 채울 빈 날이 없으면 처음부터 그 차례다.
                var (finished, total, label) = progress.DetailTotal > 0 || run.Plan.Days.Count == 0
                    ? (progress.DetailFinished, Math.Max(progress.DetailTotal, run.Plan.DetailDays), "심볼·HEXA ")
                    : (progress.Finished, run.Plan.Days.Count, "");
                ProgressMaximum = Math.Max(total, 1);
                ProgressValue = finished;
                ProgressText = $"{label}{finished} / {total}일";
                StatusText = null;
            }
            else
            {
                StatusText = "다른 캐릭터의 기록을 채우는 중입니다.";
                ProgressText = null;
            }
            return;
        }

        IsBackfillingThis = false;
        IsBackfillingOther = false;
        ProgressText = null;
        if (Plan is { } plan)
        {
            if (plan.IsEmpty)
            {
                StatusText = "이 기간의 기록이 모두 있습니다.";
                ShowsStartButton = false;
                CanStartBackfill = false;
            }
            else
            {
                // 빈 날을 채우다 전투력이 달라진 날이 나오면 그날의 심볼·HEXA 도 받으므로 더 들 수 있다.
                StatusText = (plan.Days.Count > 0
                    ? $"빈 날 {plan.Days.Count}일, 호출 {plan.CallCount}건 이상"
                    : $"심볼·HEXA 기록이 없는 날 {plan.DetailDays}일, 호출 {plan.CallCount}건")
                    + (access.Client is null ? "" : LimitText.For(access.LeftToday, plan));
                ShowsStartButton = true;
                CanStartBackfill = access.Client is not null;
            }
        }
        else
        {
            StatusText = null;
            ShowsStartButton = false;
            CanStartBackfill = false;
        }
    }
}
