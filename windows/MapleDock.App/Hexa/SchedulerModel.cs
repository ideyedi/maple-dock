using System.Diagnostics.CodeAnalysis;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MapleDock.App.Potions;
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
    /// <summary>아직 잡지 않은 보스 가운데 고른 물약이면 필요 전투력이 되는 것.</summary>
    WorthTrying,
}

internal sealed record BossFilterTab(BossFilter Filter, string Title, bool IsSelected);

/// <param name="Name">칸에 보일 이름. 되풀이되는 말머리는 뗀다.</param>
/// <param name="Difficulty">보스의 난이도. 보스가 아니면 null.</param>
/// <param name="FullName">받은 그대로의 이름. 툴팁에 보인다.</param>
/// <param name="CrystalText">보스의 결정 값. 보스가 아니거나 모르면 null.</param>
internal sealed record SchedulerEntryRow(
    string Name,
    string FullName,
    string? Difficulty,
    IBrush DifficultyBrush,
    string? Detail,
    string? CountText,
    bool IsComplete,
    bool IsUnknown,
    IBrush NameBrush,
    IBrush CountBrush,
    BossCutCell? Cut = null,
    string? CrystalText = null)
{
    public bool HasDetail => Detail is not null;
    public bool HasDifficulty => Difficulty is not null;
    /// <summary>얼굴 그림이 없는 보스에 대신 둔다.</summary>
    public string Initial => FullName.Length > 0 ? FullName[..1] : "";
    /// <summary>끝낸 보스는 이름처럼 얼굴도 흐리게 한다.</summary>
    public double PortraitOpacity => IsComplete ? 0.45 : 1;
    public bool HasCount => CountText is not null;
    /// <summary>빈 동그라미를 둔다. 끝냈는지 모르는 것에는 두지 않는다.</summary>
    public bool IsUndone => !IsComplete && !IsUnknown;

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
            entry.IsUnknown,
            entry.IsComplete ? ThemeBrushes.Secondary : ThemeBrushes.Primary,
            entry.IsComplete ? ThemeBrushes.Maple : ThemeBrushes.Secondary,
            cut,
            CrystalPrice.Current.TextOf(entry));
    }
}

/// <summary>항목 하나와 그 칸. 거르는 조건을 바꿔도 칸은 그대로 두고 보이기만 바꾼다. 다시 만들면 보스 수십 칸을 모두 새로 그린다.</summary>
internal sealed partial class SchedulerCell(SchedulerEntry entry, SchedulerEntryRow row) : ObservableObject
{
    public SchedulerEntry Entry => entry;

    /// <summary>물약을 바꾸면 보스컷만 다른 줄로 바뀐다.</summary>
    [ObservableProperty]
    public partial SchedulerEntryRow Row { get; set; } = row;

    [ObservableProperty]
    public partial bool IsShown { get; set; }

    /// <summary>개요의 다음 목표 보스에서 보러 온 보스.</summary>
    [ObservableProperty]
    public partial bool IsSought { get; set; }
}

internal sealed partial class SchedulerSectionModel : ObservableObject
{
    public required string Title { get; init; }
    /// <summary>거르기 전의 모든 칸.</summary>
    public required IReadOnlyList<SchedulerCell> Cells { get; init; }
    public bool ShowsBossFilters { get; init; }
    public BossCutModel? Cut { get; init; }
    public string? HuntingText { get; init; }
    /// <summary>일정의 보스 대신 표의 보스를 보이는 까닭. 아니면 null.</summary>
    public string? FilledText { get; init; }
    /// <summary>칸의 결정 값이 무엇인지. 값을 아는 보스가 없으면 null.</summary>
    public string? CrystalNote { get; init; }
    /// <summary>물약을 고르는 칸. 스탯을 읽지 못했으면 null 이고 흙도핑으로 보인다.</summary>
    public PotionPickerModel? Picker { get; init; }
    public string DopingText => Picker is not null ? BossCutText.PickedDoping : BossCutText.Doping;

    [ObservableProperty]
    public partial string? PotionText { get; set; }

    [ObservableProperty]
    public partial IReadOnlyList<BossFilterTab> BossFilters { get; set; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Summary), nameof(SummaryBrush))]
    public partial int Done { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Summary), nameof(SummaryBrush), nameof(HasProgress))]
    public partial int Total { get; private set; }

    [ObservableProperty]
    public partial bool IsEmpty { get; private set; }

    public string Summary => $"{Done} / {Total} 완료";
    public IBrush SummaryBrush => Done == Total ? ThemeBrushes.Maple : ThemeBrushes.Secondary;
    /// <summary>레벨이 낮은 캐릭터는 보스가 있어도 전체가 0 으로 온다.</summary>
    public bool HasProgress => Total > 0;
    /// <summary>보스는 얼굴이 있는 큰 칸으로 그린다.</summary>
    public IReadOnlyList<SchedulerCell> Bosses => ShowsBossFilters ? Cells : [];
    public IReadOnlyList<SchedulerCell> Contents => ShowsBossFilters ? [] : Cells;
    /// <summary>지금 보이는 칸.</summary>
    public IEnumerable<SchedulerEntryRow> Entries => Cells.Where(cell => cell.IsShown).Select(cell => cell.Row);

    /// <summary>조건에 맞는 칸만 보인다. 서버가 센 수(done, total)가 없으면 보이는 칸을 세고, 끝냈는지 모르는 칸은 뺀다.</summary>
    public void Show(Func<SchedulerCell, bool> isWanted, int? done = null, int? total = null)
    {
        foreach (var cell in Cells) cell.IsShown = isWanted(cell);
        Done = done ?? Entries.Count(row => row.IsComplete);
        Total = total ?? Entries.Count(row => !row.IsUnknown);
        IsEmpty = !Entries.Any();
    }
}

internal sealed partial class SchedulerModel : ObservableObject
{
    private static readonly (BossFilter Filter, string Title)[] AllFilters =
    [
        (BossFilter.All, "전체"), (BossFilter.Remaining, "남은 보스"), (BossFilter.WorthTrying, "해볼 만"), (BossFilter.Completed, "완료"),
        (BossFilter.Weekly, "주간"), (BossFilter.Monthly, "월간"), (BossFilter.Daily, "일간"),
    ];

    private readonly AppSettings settings;
    private readonly PotionPickerModel picker;
    private CharacterScheduler scheduler;
    private BossCutModel? cut;
    /// <summary>일정에 보스가 빠져 와 표의 보스로 보스컷만 보인다.</summary>
    private bool isFilled;
    /// <summary>거르기 전의 묶음.</summary>
    private IReadOnlyList<SchedulerSectionModel> sections = [];

    /// <summary>보스를 보러 왔을 때 이번만 쓰는 거르기. 풀지 않은 것은 null 이고 저장한 값을 쓴다.</summary>
    private (BossFilter? Filter, bool? RegisteredOnly) loosened;
    private bool isSeeking;
    private Boss? sought;

    public bool RegisteredOnly
    {
        get => loosened.RegisteredOnly ?? settings.RegisteredOnly;
        set
        {
            if (value == RegisteredOnly) return;
            Forget();
            settings.RegisteredOnly = value;
            settings.Save();
            OnPropertyChanged();
            Filter();
        }
    }

    /// <summary>스탯이 없으면 "해볼 만"을 가릴 수 없다.</summary>
    private IEnumerable<(BossFilter Filter, string Title)> Filters => AllFilters.Where(item =>
        (item.Filter != BossFilter.WorthTrying || cut is not null) && (!ShowsTable || item.Filter is BossFilter.All or BossFilter.WorthTrying));

    /// <summary>일정이 오지 않는 캐릭터라 표의 보스로 보스컷만 보인다.</summary>
    public bool IsCutOnly { get; }

    /// <summary>보스가 모두 표의 것이다. 끝냈는지도 주간인지도 몰라 그것으로 거르지도 세지도 않는다.</summary>
    private bool ShowsTable => IsCutOnly || isFilled;

    private bool HasContents => scheduler.Daily.Count > 0 || scheduler.Weekly.Count > 0;

    /// <summary>등록한 것만 보는 칸을 둔다. 표의 보스는 등록한 것인지 몰라 걸리지 않는다.</summary>
    public bool CanPickRegistered => !ShowsTable || HasContents;

    /// <summary>지금 거르는 것. 저장한 필터를 이 캐릭터에서 쓸 수 없으면 전체로 보이고, 저장한 값은 그대로 둔다.</summary>
    public BossFilter BossFilter => loosened.Filter ?? (Filters.Any(item => item.Filter == settings.BossFilter) ? settings.BossFilter : BossFilter.All);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasCrystalSummary))]
    public partial string? CrystalSummary { get; private set; }

    [ObservableProperty]
    public partial IReadOnlyList<SchedulerSectionModel> Sections { get; private set; } = [];

    [ObservableProperty]
    public partial bool IsEmpty { get; private set; }

    /// <summary>숫자 보는 법을 펼쳐 두었다. 일정을 새로 받거나 다른 탭에 다녀와도 남는다.</summary>
    [ObservableProperty]
    public partial bool IsHelpOpen { get; set; }

    /// <summary>개요나 주간 보스에서 열었다. 화면이 보스로 내려간 뒤 지운다.</summary>
    internal bool IsToBosses { get; set; }

    /// <summary>보스를 보러 왔다. 그 보스를 가리는 거르기는 이번만 풀고 저장한 값은 그대로 둔다.</summary>
    /// <param name="boss">개요의 다음 목표 보스. 주간 보스에서 왔으면 null.</param>
    internal void Seek(Boss? boss)
    {
        (isSeeking, sought, loosened, IsToBosses) = (true, boss, default, true);
        Filter();
        OnPropertyChanged(nameof(RegisteredOnly));
    }

    /// <summary>탭을 떠났다. 골라 둔 거르기로 돌아간다.</summary>
    internal void StopSeeking()
    {
        if (!isSeeking) return;
        Forget();
        Filter();
        OnPropertyChanged(nameof(RegisteredOnly));
    }

    private void Forget() => (isSeeking, sought, loosened) = (false, null, default);

    /// <summary>보러 온 보스를 가리는 것만 푼다. 목표 보스가 없으면 훑으러 온 것이라, 끝낸 것만 보일 때만 푼다.</summary>
    private void Loosen(HashSet<SchedulerEntry> remaining)
    {
        if (!isSeeking) return;
        var target = sections.Single(section => section.ShowsBossFilters).Cells.FirstOrDefault(IsSought);
        if (target is null ? BossFilter == BossFilter.Completed : !IsWanted(target, remaining)) loosened.Filter = BossFilter.All;
        // 푼 것은 그대로 둔다. 물약을 바꿔 목표가 "해볼 만"에 들어도 보던 목록이 바뀌지 않는다.
        if (target is { Entry.IsRegistered: false } && RegisteredOnly) loosened.RegisteredOnly = false;
    }

    private bool IsSought(SchedulerCell cell) => sought?.Is(cell.Entry.Name, cell.Entry.Difficulty) == true;

    /// <param name="cut">보스컷에 쓰는 스탯. 스탯을 받지 않았으면 null 이고 보스컷을 보이지 않는다.</param>
    /// <param name="settings">고른 필터를 두는 곳. 캐릭터를 옮기거나 앱을 다시 켜도 이어진다.</param>
    /// <param name="huntingText">어빌리티가 사냥 세팅일 수 있다고 보스컷에 적는 한 줄. 없으면 null.</param>
    /// <param name="isCutOnly">scheduler 가 받은 일정이 아니라 <see cref="BossTable.Schedule"/> 다.</param>
    public SchedulerModel(CharacterScheduler scheduler, BossCutModel? cut, AppSettings settings, string? huntingText = null, bool isCutOnly = false)
    {
        IsCutOnly = isCutOnly;
        this.settings = settings;
        picker = new PotionPickerModel(settings, BossCutText.PotionRules, BossCutText.PotionSource, ShowPicked);
        Update(scheduler, cut, huntingText);
    }

    /// <summary>일정이나 스탯, 어빌리티를 새로 받았을 때.</summary>
    [MemberNotNull(nameof(scheduler))]
    public void Update(CharacterScheduler scheduler, BossCutModel? cut, string? huntingText = null)
    {
        isFilled = cut is not null && scheduler.LacksBosses;
        this.scheduler = scheduler = isFilled ? BossTable.Fill(scheduler) : scheduler;
        cut = cut?.With(settings.PickedPotions);
        this.cut = cut;
        if (cut is { CanPickPotions: true }) picker.Show(cut.GainOf, cut.GainNote, cut.AttackPercentText, cut.GearHint);
        OnPropertyChanged(nameof(HasBossCut));
        OnPropertyChanged(nameof(CanPickRegistered));
        CrystalSummary = scheduler.WeeklyBossClearCount is { } cleared && scheduler.WeeklyBossClearLimitCount is { } limit and > 0
            ? $"주간 보스 결정석 {cleared} / {limit}"
            : null;
        sections =
        [
            Section("일일 콘텐츠", scheduler.Daily),
            Section("주간 콘텐츠", scheduler.Weekly),
            new SchedulerSectionModel
            {
                Title = ShowsTable ? "보스컷" : "보스", FilledText = isFilled ? BossCutText.Filled : null, CrystalNote = CrystalPrice.Current.NoteFor(scheduler.Boss), Cells = Cells(scheduler.Boss, cut), ShowsBossFilters = true, Cut = cut, HuntingText = huntingText,
                Picker = cut is { CanPickPotions: true } ? picker : null, PotionText = cut?.PotionText,
            },
        ];
        Filter();
    }

    /// <summary>켠 물약이 바뀌면 보스컷만 다시 센다.</summary>
    private void ShowPicked()
    {
        cut = cut?.With(settings.PickedPotions);
        var boss = sections.Single(section => section.ShowsBossFilters);
        boss.PotionText = cut?.PotionText;
        var names = SchedulerNames.Shorten(boss.Cells.Select(cell => cell.Entry.Name));
        foreach (var cell in boss.Cells) cell.Row = SchedulerEntryRow.From(cell.Entry, names, cut?.Cell(cell.Entry));
        Filter();
    }

    public bool HasCrystalSummary => CrystalSummary is not null;

    /// <summary>아래의 보스로 내려가는 버튼을 둔다. 보스컷만 보이면 내려갈 것이 없다.</summary>
    public bool HasBossCut => cut is not null && scheduler.Boss.Count > 0 && (!ShowsTable || HasContents);

    [RelayCommand]
    private void SelectBossFilter(BossFilter filter)
    {
        var wasRegisteredOnly = RegisteredOnly;
        Forget();
        settings.BossFilter = filter;
        settings.Save();
        Filter();
        if (RegisteredOnly != wasRegisteredOnly) OnPropertyChanged(nameof(RegisteredOnly));
    }

    private void Filter()
    {
        var remaining = scheduler.RemainingBosses().ToHashSet();
        Loosen(remaining);
        foreach (var section in sections)
        {
            if (section.ShowsBossFilters)
            {
                foreach (var cell in section.Cells) cell.IsSought = IsSought(cell);
                section.BossFilters = [.. Filters.Select(item => new BossFilterTab(item.Filter, item.Title, item.Filter == BossFilter))];
                section.Show(cell => IsRegisteredEnough(cell) && IsWanted(cell, remaining), ShowsTable ? null : scheduler.WeeklyBossClearCount, ShowsTable ? null : scheduler.WeeklyBossClearLimitCount);
            }
            else section.Show(IsRegisteredEnough);
        }
        // 보스는 걸러 남은 것이 없어도 필터를 바꿀 수 있게 남긴다.
        IReadOnlyList<SchedulerSectionModel> shown = [.. sections.Where(section => section.ShowsBossFilters ? section.Cells.Count > 0 : !section.IsEmpty)];
        if (!shown.SequenceEqual(Sections)) Sections = shown;
        IsEmpty = shown.Count == 0;

        bool IsRegisteredEnough(SchedulerCell cell) => IsCutOnly || !RegisteredOnly || cell.Entry.IsRegistered;
    }

    private bool IsWanted(SchedulerCell cell, HashSet<SchedulerEntry> remaining) => BossFilter switch
    {
        BossFilter.Completed => cell.Entry.IsComplete,
        BossFilter.Weekly => cell.Entry.Cycle == "bossWeekly",
        BossFilter.Monthly => cell.Entry.Cycle == "bossMonthly",
        BossFilter.Daily => cell.Entry.Cycle == "bossDaily",
        BossFilter.Remaining => remaining.Contains(cell.Entry),
        BossFilter.WorthTrying => remaining.Contains(cell.Entry) && cell.Row.Cut is { IsWorthTrying: true },
        _ => true,
    };

    private static SchedulerSectionModel Section(string title, IReadOnlyList<SchedulerEntry> entries) => new() { Title = title, Cells = Cells(entries, null) };

    /// <summary>말머리가 되풀이되는지는 거르기 전의 묶음에서 봐야 거르는 조건을 바꿔도 이름이 그대로다.</summary>
    private static IReadOnlyList<SchedulerCell> Cells(IReadOnlyList<SchedulerEntry> entries, BossCutModel? cut)
    {
        var names = SchedulerNames.Shorten(entries.Select(entry => entry.Name));
        return [.. entries.Select(entry => new SchedulerCell(entry, SchedulerEntryRow.From(entry, names, cut?.Cell(entry))))];
    }
}
