using System.Diagnostics.CodeAnalysis;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MapleDock.App.Settings;
using MapleDock.App.Shared;
using MapleDock.Core.Bosses;
using MapleDock.Core.Models;

namespace MapleDock.App.Hexa;

/// <summary>설정에 번호로 저장되므로 순서를 바꾸지 않고, 새것은 끝에 더한다.</summary>
public enum BossFilter
{
    All,
    Completed,
    Weekly,
    Monthly,
    Daily,
    /// <summary>아직 잡지 않은 보스.</summary>
    Remaining,
    /// <summary>아직 잡지 않은 보스 가운데 흙도핑이면 필요 전투력이 되는 것.</summary>
    WorthTrying,
}

internal sealed record BossFilterTab(BossFilter Filter, string Title, bool IsSelected);

/// <param name="Name">칸에 보일 이름. 되풀이되는 말머리는 뗀다.</param>
/// <param name="Difficulty">보스의 난이도. 보스가 아니면 null.</param>
/// <param name="FullName">받은 그대로의 이름. 툴팁에 보인다.</param>
internal sealed record SchedulerEntryRow(
    string Name,
    string FullName,
    string? Difficulty,
    IBrush DifficultyBrush,
    string? Detail,
    string? CountText,
    bool IsComplete,
    IBrush NameBrush,
    IBrush CountBrush,
    BossCutCell? Cut = null)
{
    public bool HasDetail => Detail is not null;
    public bool HasDifficulty => Difficulty is not null;
    /// <summary>얼굴 그림이 없는 보스에 대신 둔다.</summary>
    public string Initial => FullName.Length > 0 ? FullName[..1] : "";
    /// <summary>끝낸 보스는 이름처럼 얼굴도 흐리게 한다.</summary>
    public double PortraitOpacity => IsComplete ? 0.45 : 1;
    public bool HasCount => CountText is not null;

    public static SchedulerEntryRow From(SchedulerEntry entry, IReadOnlyDictionary<string, string> names, BossCutCell? cut)
    {
        var detailParts = new List<string>();
        if (entry.CycleLabel is { } cycle) detailParts.Add(cycle);
        if (cut?.Shortage is { } shortage) detailParts.Add(shortage);
        return new SchedulerEntryRow(
            names.GetValueOrDefault(entry.Name, entry.Name),
            entry.Name,
            entry.DifficultyLabel is { Length: > 0 } difficulty ? difficulty : null,
            ThemeBrushes.Difficulty(entry.Difficulty),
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
    BossCutModel? Cut = null,
    string? HuntingText = null)
{
    /// <summary>레벨이 낮은 캐릭터는 보스가 있어도 전체가 0 으로 온다.</summary>
    public bool HasProgress => Total > 0;
    public bool IsEmpty => Entries.Count == 0;
    /// <summary>보스는 얼굴이 있는 큰 칸으로 그린다.</summary>
    public IReadOnlyList<SchedulerEntryRow> Bosses => ShowsBossFilters ? Entries : [];
    public IReadOnlyList<SchedulerEntryRow> Contents => ShowsBossFilters ? [] : Entries;
}

internal sealed partial class SchedulerModel : ObservableObject
{
    private static readonly (BossFilter Filter, string Title)[] AllFilters =
    [
        (BossFilter.All, "전체"), (BossFilter.Remaining, "남은 보스"), (BossFilter.WorthTrying, "해볼 만"), (BossFilter.Completed, "완료"),
        (BossFilter.Weekly, "주간"), (BossFilter.Monthly, "월간"), (BossFilter.Daily, "일간"),
    ];

    private readonly AppSettings settings;
    private CharacterScheduler scheduler;
    private BossCutModel? cut;
    private string? huntingText;

    public bool RegisteredOnly
    {
        get => settings.RegisteredOnly;
        set
        {
            if (value == settings.RegisteredOnly) return;
            settings.RegisteredOnly = value;
            settings.Save();
            OnPropertyChanged();
            Rebuild();
        }
    }

    /// <summary>스탯이 없으면 "해볼 만"을 가릴 수 없다.</summary>
    private IEnumerable<(BossFilter Filter, string Title)> Filters => AllFilters.Where(item => item.Filter != BossFilter.WorthTrying || cut is not null);

    /// <summary>지금 거르는 것. 저장한 필터를 이 캐릭터에서 쓸 수 없으면 전체로 보이고, 저장한 값은 그대로 둔다.</summary>
    public BossFilter BossFilter => Filters.Any(item => item.Filter == settings.BossFilter) ? settings.BossFilter : BossFilter.All;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasCrystalSummary))]
    public partial string? CrystalSummary { get; private set; }

    [ObservableProperty]
    public partial IReadOnlyList<SchedulerSectionModel> Sections { get; private set; } = [];

    [ObservableProperty]
    public partial bool IsEmpty { get; private set; }

    /// <param name="cut">보스컷에 쓰는 스탯. 스탯을 받지 않았으면 null 이고 보스컷을 보이지 않는다.</param>
    /// <param name="settings">고른 필터를 두는 곳. 캐릭터를 옮기거나 앱을 다시 켜도 이어진다.</param>
    /// <param name="huntingText">어빌리티가 사냥 세팅일 수 있다고 보스컷에 적는 한 줄. 없으면 null.</param>
    public SchedulerModel(CharacterScheduler scheduler, BossCutModel? cut, AppSettings settings, string? huntingText = null)
    {
        this.settings = settings;
        Update(scheduler, cut, huntingText);
    }

    /// <summary>일정이나 스탯, 어빌리티를 새로 받았을 때.</summary>
    [MemberNotNull(nameof(scheduler))]
    public void Update(CharacterScheduler scheduler, BossCutModel? cut, string? huntingText = null)
    {
        this.scheduler = scheduler;
        this.cut = cut;
        this.huntingText = huntingText;
        OnPropertyChanged(nameof(HasBossCut));
        CrystalSummary = scheduler.WeeklyBossClearCount is { } cleared && scheduler.WeeklyBossClearLimitCount is { } limit and > 0
            ? $"주간 보스 결정석 {cleared} / {limit}"
            : null;
        Rebuild();
    }

    public bool HasCrystalSummary => CrystalSummary is not null;

    public bool HasBossCut => cut is not null && scheduler.Boss.Count > 0;

    [RelayCommand]
    private void SelectBossFilter(BossFilter filter)
    {
        settings.BossFilter = filter;
        settings.Save();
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
            BossFilter.Remaining => FilterRegistered(scheduler.RemainingBosses()),
            BossFilter.WorthTrying => [.. FilterRegistered(scheduler.RemainingBosses()).Where(entry => cut?.Cell(entry) is { IsWorthTrying: true })],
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
            ? [.. Filters.Select(item => new BossFilterTab(item.Filter, item.Title, item.Filter == BossFilter))]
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
            showsBossFilters ? cut : null,
            showsBossFilters ? huntingText : null);
    }

    private List<SchedulerEntry> FilterRegistered(IReadOnlyList<SchedulerEntry> entries) =>
        RegisteredOnly ? [.. entries.Where(entry => entry.IsRegistered)] : [.. entries];
}
