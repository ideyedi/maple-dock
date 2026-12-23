using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MapleDock.App.Shared;
using MapleDock.Core.Models;

namespace MapleDock.App.Hexa;

public enum BossFilter
{
    All,
    Completed,
    Weekly,
    Monthly,
    Daily,
}

internal sealed record BossFilterTab(BossFilter Filter, string Title, bool IsSelected)
{
    public IBrush Background => IsSelected ? ThemeBrushes.Raised : ThemeBrushes.Surface;
    public IBrush BorderBrush => IsSelected ? ThemeBrushes.Maple : ThemeBrushes.Line;
}

/// <param name="Name">칸에 보일 이름. 되풀이되는 말머리는 뗀다.</param>
/// <param name="FullName">받은 그대로의 이름. 툴팁에 보인다.</param>
internal sealed record SchedulerEntryRow(
    string Name,
    string FullName,
    string? Detail,
    string? CountText,
    string IconGlyph,
    IBrush IconBrush,
    IBrush NameBrush,
    IBrush CountBrush)
{
    public bool HasDetail => Detail is not null;
    public bool HasCount => CountText is not null;

    public static SchedulerEntryRow From(SchedulerEntry entry, IReadOnlyDictionary<string, string> names)
    {
        var detailParts = new List<string>();
        if (!string.IsNullOrEmpty(entry.Difficulty)) detailParts.Add(entry.Difficulty);
        if (entry.CycleLabel is { } cycle) detailParts.Add(cycle);
        return new SchedulerEntryRow(
            names.GetValueOrDefault(entry.Name, entry.Name),
            entry.Name,
            detailParts.Count > 0 ? string.Join(" · ", detailParts) : null,
            entry.CountText,
            entry.IsComplete ? "✓" : "○",
            entry.IsComplete ? ThemeBrushes.Maple : ThemeBrushes.Secondary,
            entry.IsComplete ? ThemeBrushes.Secondary : ThemeBrushes.Primary,
            entry.IsComplete ? ThemeBrushes.Maple : ThemeBrushes.Secondary);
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
    IReadOnlyList<SchedulerEntryRow> Entries)
{
    public double ProgressMaximum => Math.Max(Total, 1);
    public double ProgressValue => Math.Min(Done, Math.Max(Total, 1));
    public bool IsEmpty => Entries.Count == 0;
}

internal sealed partial class SchedulerModel : ObservableObject
{
    private readonly CharacterScheduler scheduler;

    [ObservableProperty]
    public partial bool RegisteredOnly { get; set; }

    [ObservableProperty]
    public partial BossFilter BossFilter { get; private set; } = BossFilter.All;

    [ObservableProperty]
    public partial string? CrystalSummary { get; private set; }

    [ObservableProperty]
    public partial IReadOnlyList<SchedulerSectionModel> Sections { get; private set; } = [];

    [ObservableProperty]
    public partial bool IsEmpty { get; private set; }

    public SchedulerModel(CharacterScheduler scheduler)
    {
        this.scheduler = scheduler;
        CrystalSummary = scheduler.WeeklyBossClearCount is { } cleared && scheduler.WeeklyBossClearLimitCount is { } limit
            ? $"주간 보스 결정석 {cleared} / {limit}"
            : null;
        Rebuild();
    }

    public bool HasCrystalSummary => CrystalSummary is not null;

    partial void OnRegisteredOnlyChanged(bool value) => Rebuild();

    [RelayCommand]
    private void SelectBossFilter(BossFilter filter)
    {
        BossFilter = filter;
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
        var summaryBrush = done == total && total > 0 ? ThemeBrushes.Maple : ThemeBrushes.Secondary;
        IReadOnlyList<BossFilterTab> filterTabs = showsBossFilters
            ?
            [
                new BossFilterTab(BossFilter.All, "전체", BossFilter == BossFilter.All),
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
            [.. entries.Select(entry => SchedulerEntryRow.From(entry, names))]);
    }

    private List<SchedulerEntry> FilterRegistered(IReadOnlyList<SchedulerEntry> entries) =>
        RegisteredOnly ? [.. entries.Where(entry => entry.IsRegistered)] : [.. entries];
}
