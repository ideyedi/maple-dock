using System.Diagnostics.CodeAnalysis;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MapleDock.App.Shared;
using MapleDock.Core.Bosses;
using MapleDock.Core.Models;

namespace MapleDock.App.Hexa;

public enum BossFilter
{
    All,
    Completed,
    Weekly,
    Monthly,
    Daily,
    /// <summary>적어 둔 기록으로 보아 어림한 시간이 제한 시간 안인 보스. 빠듯한 것도 들어간다.</summary>
    Clearable,
}

internal sealed record BossFilterTab(BossFilter Filter, string Title, bool IsSelected);

/// <param name="Name">칸에 보일 이름. 되풀이되는 말머리는 뗀다.</param>
/// <param name="FullName">받은 그대로의 이름. 툴팁에 보인다.</param>
internal sealed record SchedulerEntryRow(
    string Name,
    string FullName,
    string? Detail,
    string? CountText,
    bool IsComplete,
    IBrush NameBrush,
    IBrush CountBrush,
    BossCutCell? Cut = null)
{
    public bool HasDetail => Detail is not null;
    public bool HasCount => CountText is not null;

    public static SchedulerEntryRow From(SchedulerEntry entry, IReadOnlyDictionary<string, string> names, BossCutCell? cut)
    {
        var detailParts = new List<string>();
        if (entry.DifficultyLabel is { Length: > 0 } difficulty) detailParts.Add(difficulty);
        if (entry.CycleLabel is { } cycle) detailParts.Add(cycle);
        if (cut?.Shortage is { } shortage) detailParts.Add(shortage);
        return new SchedulerEntryRow(
            names.GetValueOrDefault(entry.Name, entry.Name),
            entry.Name,
            detailParts.Count > 0 ? string.Join(" · ", detailParts) : null,
            entry.CountText,
            entry.IsComplete,
            entry.IsComplete ? ThemeBrushes.Secondary : ThemeBrushes.Primary,
            entry.IsComplete ? ThemeBrushes.Maple : ThemeBrushes.Secondary,
            cut);
    }
}

internal sealed record SchedulerSectionModel(
    string Title,
    string Summary,
    IBrush SummaryBrush,
    int Done,
    int Total,
    bool ShowsBossFilters,
    IReadOnlyList<BossFilterTab> BossFilters,
    IReadOnlyList<SchedulerEntryRow> Entries,
    BossCutModel? Cut = null)
{
    /// <summary>레벨이 낮은 캐릭터는 보스가 있어도 전체가 0 으로 온다.</summary>
    public bool HasProgress => Total > 0;
    public bool IsEmpty => Entries.Count == 0;
}

internal sealed partial class SchedulerModel : ObservableObject
{
    private CharacterScheduler scheduler;
    private BossCutModel? cut;

    [ObservableProperty]
    public partial bool RegisteredOnly { get; set; }

    [ObservableProperty]
    public partial BossFilter BossFilter { get; private set; } = BossFilter.All;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasCrystalSummary))]
    public partial string? CrystalSummary { get; private set; }

    [ObservableProperty]
    public partial IReadOnlyList<SchedulerSectionModel> Sections { get; private set; } = [];

    [ObservableProperty]
    public partial bool IsEmpty { get; private set; }

    /// <param name="cut">보스컷에 쓰는 스탯과 적어 둔 기록. 스탯을 받지 않았으면 null 이고 보스컷을 보이지 않는다.</param>
    public SchedulerModel(CharacterScheduler scheduler, BossCutModel? cut = null)
    {
        Update(scheduler, cut);
    }

    /// <summary>일정이나 스탯을 새로 받았을 때. 고른 필터와 적다 만 기록은 그대로 둔다.</summary>
    [MemberNotNull(nameof(scheduler))]
    public void Update(CharacterScheduler scheduler, BossCutModel? cut)
    {
        if (this.cut is { } old)
        {
            old.Changed -= CutChanged;
            foreach (var (form, before) in (cut?.Forms ?? []).Zip(old.Forms)) form.KeepEdits(before);
        }
        this.scheduler = scheduler;
        this.cut = cut;
        if (cut is not null) cut.Changed += CutChanged;
        OnPropertyChanged(nameof(HasBossCut));
        CrystalSummary = scheduler.WeeklyBossClearCount is { } cleared && scheduler.WeeklyBossClearLimitCount is { } limit and > 0
            ? $"주간 보스 결정석 {cleared} / {limit}"
            : null;
        CutChanged();
    }

    public bool HasCrystalSummary => CrystalSummary is not null;

    public IReadOnlyList<Boss> PickedBosses => cut?.Picked ?? [];

    public bool HasBossCut => cut is not null && scheduler.Boss.Count > 0;

    partial void OnRegisteredOnlyChanged(bool value) => Rebuild();

    [RelayCommand]
    private void SelectBossFilter(BossFilter filter)
    {
        BossFilter = filter;
        Rebuild();
    }

    private void CutChanged()
    {
        // 기록을 모두 지우면 "가능" 버튼이 사라지므로 전체로 돌아간다.
        if (BossFilter == BossFilter.Clearable && cut is not { HasReference: true }) BossFilter = BossFilter.All;
        Rebuild();
    }

    private void Rebuild()
    {
        var sections = new List<SchedulerSectionModel>();
        var daily = FilterRegistered(scheduler.Daily);
        var weekly = FilterRegistered(scheduler.Weekly);
        var bossBase = FilterRegistered(scheduler.Boss);
        var boss = BossFilter switch
        {
            BossFilter.Completed => [.. bossBase.Where(entry => entry.IsComplete)],
            BossFilter.Weekly => [.. bossBase.Where(entry => entry.Cycle == "bossWeekly")],
            BossFilter.Monthly => [.. bossBase.Where(entry => entry.Cycle == "bossMonthly")],
            BossFilter.Daily => [.. bossBase.Where(entry => entry.Cycle == "bossDaily")],
            BossFilter.Clearable => [.. bossBase.Where(entry => cut?.Cell(entry) is { IsClearable: true })],
            _ => bossBase,
        };

        if (daily.Count > 0) sections.Add(BuildSection("일일 콘텐츠", daily, scheduler.Daily, null, null, false));
        if (weekly.Count > 0) sections.Add(BuildSection("주간 콘텐츠", weekly, scheduler.Weekly, null, null, false));
        if (scheduler.Boss.Count > 0)
        {
            sections.Add(BuildSection("보스", boss, scheduler.Boss, scheduler.WeeklyBossClearCount, scheduler.WeeklyBossClearLimitCount, true));
        }

        Sections = sections;
        IsEmpty = sections.Count == 0;
    }

    /// <param name="all">거르기 전의 묶음. 말머리가 되풀이되는지를 여기서 봐야 거르는 조건을 바꿔도 이름이 그대로다.</param>
    private SchedulerSectionModel BuildSection(
        string title,
        List<SchedulerEntry> entries,
        IReadOnlyList<SchedulerEntry> all,
        int? doneOverride,
        int? totalOverride,
        bool showsBossFilters)
    {
        var names = SchedulerNames.Shorten(all.Select(entry => entry.Name));
        var done = doneOverride ?? entries.Count(entry => entry.IsComplete);
        var total = totalOverride ?? entries.Count;
        var summaryBrush = done == total ? ThemeBrushes.Maple : ThemeBrushes.Secondary;
        IReadOnlyList<BossFilterTab> filterTabs = showsBossFilters
            ?
            [
                new BossFilterTab(BossFilter.All, "전체", BossFilter == BossFilter.All),
                .. cut is { HasReference: true } ? [new BossFilterTab(BossFilter.Clearable, "가능", BossFilter == BossFilter.Clearable)] : (BossFilterTab[])[],
                new BossFilterTab(BossFilter.Completed, "완료", BossFilter == BossFilter.Completed),
                new BossFilterTab(BossFilter.Weekly, "주간", BossFilter == BossFilter.Weekly),
                new BossFilterTab(BossFilter.Monthly, "월간", BossFilter == BossFilter.Monthly),
                new BossFilterTab(BossFilter.Daily, "일간", BossFilter == BossFilter.Daily),
            ]
            : [];
        return new SchedulerSectionModel(
            title,
            $"{done} / {total} 완료",
            summaryBrush,
            done,
            total,
            showsBossFilters,
            filterTabs,
            [.. entries.Select(entry => SchedulerEntryRow.From(entry, names, showsBossFilters ? cut?.Cell(entry) : null))],
            showsBossFilters ? cut : null);
    }

    private List<SchedulerEntry> FilterRegistered(IReadOnlyList<SchedulerEntry> entries) =>
        RegisteredOnly ? [.. entries.Where(entry => entry.IsRegistered)] : [.. entries];
}
