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
    public partial bool IsLoading { get; private set; } = true;

    [ObservableProperty]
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
    public partial bool IsBackfillingThis { get; private set; }

    [ObservableProperty]
    public partial bool IsBackfillingOther { get; private set; }

    [ObservableProperty]
    public partial bool CanStartBackfill { get; private set; }

    [ObservableProperty]
    public partial bool ShowsStartButton { get; private set; }

    [ObservableProperty]
    public partial bool HasRecords { get; private set; }

    [ObservableProperty]
    public partial bool HasGrowth { get; private set; }

    [ObservableProperty]
    public partial bool IsEmpty { get; private set; }

    public Guide EmptyGuide { get; } = new("저장된 과거 기록이 없습니다", "위의 기록 채우기를 누르면 어제까지의 기록을 받아 옵니다.", GuideArt.History);

    public PresetChoice Presets { get; }

    /// <summary>전투력 차트에 그릴 기록. 프리셋을 골랐으면 그 프리셋을 적용한 날만.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<DailyRecord> PowerRecords { get; private set; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPower))]
    public partial IReadOnlyList<PresetPowerText> PowerSummary { get; private set; } = [];

    public bool HasPower => PowerSummary.Count > 0;

    [ObservableProperty]
    public partial string LevelSummary { get; private set; } = "";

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
        BuildRangeTabs();
        this.runner.PropertyChanged += OnRunnerChanged;
        this.access.PropertyChanged += OnAccessChanged;
        SyncRunnerState();
    }

    public async Task LoadAsync()
    {
        try
        {
            history = await store.HistoryAsync(ocid, earliest);
            Error = null;
        }
        catch (Exception error)
        {
            Error = ErrorMessage.For(error);
        }
        ApplyRange();
        await UpdatePlanAsync();
        IsLoading = false;
        // 범위를 적용할 때는 아직 불러오는 중이라 빈 화면 안내가 꺼져 있었다.
        // 읽지 못한 것은 없는 것과 다르므로 오류만 보인다.
        IsEmpty = Error is null && !HasRecords;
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

    [RelayCommand]
    private void StartBackfill()
    {
        if (Plan is { IsEmpty: false } plan) runner.Start(plan, ocid);
    }

    [RelayCommand]
    private void StopBackfill() => runner.Stop();

    public void Dispose()
    {
        runner.PropertyChanged -= OnRunnerChanged;
        access.PropertyChanged -= OnAccessChanged;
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
        IsEmpty = !IsLoading && Error is null && filtered.Count == 0;

        Presets.Update(PresetPower.Choices(filtered));
        ApplyPreset();

        var levels = filtered.Where(r => DailyGrowth.Height(r) is not null).ToList();
        LevelSummary = levels.Count > 0
            ? $"Lv.{levels[0].Level} {GameDateText.DecimalOne(levels[0].ExperienceRate ?? 0)}% → Lv.{levels[^1].Level} {GameDateText.DecimalOne(levels[^1].ExperienceRate ?? 0)}%"
            : "기록 없음";

        GrowthSummary = growth.Count > 0
            ? $"하루 평균 +{GameDateText.DecimalOne(growth.Average(g => g.Levels) * 100)}% (기간 합계 +{GameDateText.DecimalOne(growth.Sum(g => g.Levels) * 100)}%)"
            : "";
    }

    private void ApplyPreset()
    {
        PowerRecords = Presets.Selected is { } preset ? [.. Records.Where(record => record.Preset == preset)] : Records;
        PowerSummary = PresetPowerText.From(PowerRecords);
    }

    private async Task UpdatePlanAsync()
    {
        try
        {
            Plan = await store.BackfillPlanAsync(ocid, FirstDay, LastDay);
        }
        catch (Exception)
        {
            Plan = null;
        }
    }

    private async void OnRunnerChanged(object? sender, PropertyChangedEventArgs change)
    {
        SyncRunnerState();
        UpdateNotice();
        if (change.PropertyName == nameof(BackfillRunner.Run) && runner.Run is null)
        {
            await LoadAsync();
        }
    }

    private void OnAccessChanged(object? sender, PropertyChangedEventArgs change) => SyncRunnerState();

    private void UpdateNotice()
    {
        Notice = Error ?? (runner.Notice is { } notice && notice.Ocid == ocid ? notice.Text : null);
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
                StatusText = plan.Days.Count > 0
                    ? $"빈 날 {plan.Days.Count}일, 호출 {plan.CallCount}건 이상"
                    : $"심볼·HEXA 기록이 없는 날 {plan.DetailDays}일, 호출 {plan.CallCount}건";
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
