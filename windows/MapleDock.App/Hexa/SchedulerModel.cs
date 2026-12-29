using System.Diagnostics.CodeAnalysis;
using Avalonia.Media;
using Avalonia.Media.Imaging;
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
    /// <summary>아직 잡지 않은 보스 가운데 고른 물약이면 필요 전투력이 되는 것.</summary>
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
    bool IsUnknown,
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
            cut);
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
}

/// <summary>물약 하나의 칸. 하나를 켜면 다른 것이 꺼지기도 하므로 켜졌는지는 모델이 정한다.</summary>
internal sealed class PotionCheck(Potion potion, Action<string> toggle) : ObservableObject
{
    private bool isOn;
    private PotionGain? gain;

    public string Name => potion.Name;
    public bool TakesSlot => potion.TakesSlot;
    /// <summary>"+4.0%". 셈하지 않은 것이면 null 이고, 까닭은 <see cref="Detail"/> 에 있다.</summary>
    public string? GainText => gain is { IsCounted: true } ? gain.Text : null;
    /// <summary>효과. 셈하지 않은 것이면 까닭을 붙인다.</summary>
    public string Detail => gain is { IsCounted: false } ? $"{potion.Effect} · {gain.Text}" : potion.Effect;
    public string HelpText => GainText is { } text ? $"{text} {Detail}" : Detail;
    public Uri? Address => MapleImage.Potion(potion.Id);
    /// <summary>주소가 없는 물약의 그림.</summary>
    public Bitmap? Picture => Address is null ? AppAssets.Potion(potion.Id) : null;
    /// <summary>그림을 받지 못하면 대신 둔다. 앞말을 떼지 않으면 "반"과 "고"가 여럿이라 가리지 못한다.</summary>
    public string Initial => Name.Replace("반짝이는 ", "").Replace("고급 ", "")[..1];

    public bool IsOn
    {
        get => isOn;
        set
        {
            if (value != isOn) toggle(potion.Id);
        }
    }

    /// <param name="cut">증가율을 셈하는 스탯. 없으면 효과만 보인다.</param>
    public void Show(IReadOnlyList<string> picked, BossCutModel? cut)
    {
        SetProperty(ref isOn, picked.Contains(potion.Id), nameof(IsOn));
        if (!SetProperty(ref gain, cut?.GainOf(potion), nameof(GainText))) return;
        OnPropertyChanged(nameof(Detail));
        OnPropertyChanged(nameof(HelpText));
    }
}

internal sealed partial class SchedulerSectionModel : ObservableObject
{
    public required string Title { get; init; }
    /// <summary>거르기 전의 모든 칸.</summary>
    public required IReadOnlyList<SchedulerCell> Cells { get; init; }
    public bool ShowsBossFilters { get; init; }
    public BossCutModel? Cut { get; init; }
    public string? HuntingText { get; init; }
    /// <summary>고를 수 있는 물약. 스탯을 읽지 못했으면 비어 있고 흙도핑으로 보인다.</summary>
    public IReadOnlyList<PotionCheck> Potions { get; init; } = [];
    public IEnumerable<PotionCheck> FreePotions => Potions.Where(potion => !potion.TakesSlot);
    public IEnumerable<PotionCheck> SlotPotions => Potions.Where(potion => potion.TakesSlot);
    public bool HasPotions => Potions.Count > 0;
    /// <summary>물약을 고르는 칸을 펼쳐 두었다. 새로 받아도 남는다.</summary>
    public bool ShowsPotions { get; set; }
    public string DopingText => HasPotions ? BossCutText.PickedDoping : BossCutText.Doping;

    [ObservableProperty]
    public partial string? PotionText { get; set; }

    /// <summary>방금 누른 물약 때문에 저절로 꺼진 것과 그 까닭. 없으면 null.</summary>
    [ObservableProperty]
    public partial string? PotionNotice { get; set; }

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
    private readonly IReadOnlyList<PotionCheck> potions;
    private CharacterScheduler scheduler;
    private BossCutModel? cut;
    /// <summary>거르기 전의 묶음.</summary>
    private IReadOnlyList<SchedulerSectionModel> sections = [];

    public bool RegisteredOnly
    {
        get => settings.RegisteredOnly;
        set
        {
            if (value == settings.RegisteredOnly) return;
            settings.RegisteredOnly = value;
            settings.Save();
            OnPropertyChanged();
            Filter();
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

    /// <summary>주간 보스에서 열었다. 화면이 보스로 내려간 뒤 지운다.</summary>
    internal bool IsToBosses { get; set; }

    /// <param name="cut">보스컷에 쓰는 스탯. 스탯을 받지 않았으면 null 이고 보스컷을 보이지 않는다.</param>
    /// <param name="settings">고른 필터를 두는 곳. 캐릭터를 옮기거나 앱을 다시 켜도 이어진다.</param>
    /// <param name="huntingText">어빌리티가 사냥 세팅일 수 있다고 보스컷에 적는 한 줄. 없으면 null.</param>
    public SchedulerModel(CharacterScheduler scheduler, BossCutModel? cut, AppSettings settings, string? huntingText = null)
    {
        this.settings = settings;
        potions = [.. Potion.All.Select(potion => new PotionCheck(potion, Toggle))];
        Update(scheduler, cut, huntingText);
    }

    /// <summary>일정이나 스탯, 어빌리티를 새로 받았을 때.</summary>
    [MemberNotNull(nameof(scheduler))]
    public void Update(CharacterScheduler scheduler, BossCutModel? cut, string? huntingText = null)
    {
        this.scheduler = scheduler;
        cut = cut?.With(Potion.Of(Picked));
        this.cut = cut;
        foreach (var potion in potions) potion.Show(Picked, cut);
        OnPropertyChanged(nameof(HasBossCut));
        CrystalSummary = scheduler.WeeklyBossClearCount is { } cleared && scheduler.WeeklyBossClearLimitCount is { } limit and > 0
            ? $"주간 보스 결정석 {cleared} / {limit}"
            : null;
        sections =
        [
            Section("일일 콘텐츠", scheduler.Daily),
            Section("주간 콘텐츠", scheduler.Weekly),
            new SchedulerSectionModel
            {
                Title = "보스", Cells = Cells(scheduler.Boss, cut), ShowsBossFilters = true, Cut = cut, HuntingText = huntingText,
                Potions = cut is { CanPickPotions: true } ? potions : [], PotionText = cut?.PotionText,
                ShowsPotions = sections.Any(section => section.ShowsPotions),
            },
        ];
        Filter();
    }

    /// <summary>켠 물약. 모든 캐릭터가 함께 쓴다. 저장한 뒤에 함께 쓸 수 없게 된 것을 걸러, 체크가 셈과 같게 한다.</summary>
    private IReadOnlyList<string> Picked => [.. Potion.Of(settings.Potions ?? Potion.Cheap).Select(potion => potion.Id)];

    [RelayCommand]
    private void PickCheap() => Pick(Potion.Cheap);

    [RelayCommand]
    private void PickNone() => Pick([]);

    private void Toggle(string id)
    {
        var before = Picked;
        var after = Potion.Toggle(before, id);
        Pick(after, TurnedOff(id, before.Except(after)));
    }

    /// <summary>겹치는 것이 꺼지면 자리가 나므로 까닭은 하나다. 스스로 끈 것은 알리지 않는다.</summary>
    /// <param name="off">누른 뒤 꺼진 것.</param>
    private static string? TurnedOff(string id, IEnumerable<string> off)
    {
        List<Potion> others = [.. off.Where(other => other != id).Select(Find)];
        if (others.Count == 0) return null;
        var isOverlapping = others[0].Kinds.Intersect(Find(id).Kinds).Any();
        return $"{(isOverlapping ? "함께 먹을 수 없어 꺼졌습니다" : "둘까지라 먼저 고른 것이 꺼졌습니다")}: {string.Join(", ", others.Select(potion => potion.Name))}";

        static Potion Find(string id) => Potion.All.Single(potion => potion.Id == id);
    }

    private void Pick(IReadOnlyList<string> ids, string? notice = null)
    {
        settings.Potions = [.. ids];
        settings.Save();
        cut = cut?.With(Potion.Of(ids));
        foreach (var potion in potions) potion.Show(ids, cut);
        var boss = sections.Single(section => section.ShowsBossFilters);
        boss.PotionText = cut?.PotionText;
        boss.PotionNotice = notice;
        var names = SchedulerNames.Shorten(boss.Cells.Select(cell => cell.Entry.Name));
        foreach (var cell in boss.Cells) cell.Row = SchedulerEntryRow.From(cell.Entry, names, cut?.Cell(cell.Entry));
        Filter();
    }

    public bool HasCrystalSummary => CrystalSummary is not null;

    public bool HasBossCut => cut is not null && scheduler.Boss.Count > 0;

    [RelayCommand]
    private void SelectBossFilter(BossFilter filter)
    {
        settings.BossFilter = filter;
        settings.Save();
        Filter();
    }

    private void Filter()
    {
        var remaining = scheduler.RemainingBosses().ToHashSet();
        foreach (var section in sections)
        {
            if (section.ShowsBossFilters)
            {
                section.BossFilters = [.. Filters.Select(item => new BossFilterTab(item.Filter, item.Title, item.Filter == BossFilter))];
                section.Show(cell => IsRegisteredEnough(cell) && IsWantedBoss(cell), scheduler.WeeklyBossClearCount, scheduler.WeeklyBossClearLimitCount);
            }
            else section.Show(IsRegisteredEnough);
        }
        // 보스는 걸러 남은 것이 없어도 필터를 바꿀 수 있게 남긴다.
        IReadOnlyList<SchedulerSectionModel> shown = [.. sections.Where(section => section.ShowsBossFilters ? section.Cells.Count > 0 : !section.IsEmpty)];
        if (!shown.SequenceEqual(Sections)) Sections = shown;
        IsEmpty = shown.Count == 0;

        bool IsRegisteredEnough(SchedulerCell cell) => !RegisteredOnly || cell.Entry.IsRegistered;

        bool IsWantedBoss(SchedulerCell cell) => BossFilter switch
        {
            BossFilter.Completed => cell.Entry.IsComplete,
            BossFilter.Weekly => cell.Entry.Cycle == "bossWeekly",
            BossFilter.Monthly => cell.Entry.Cycle == "bossMonthly",
            BossFilter.Daily => cell.Entry.Cycle == "bossDaily",
            BossFilter.Remaining => remaining.Contains(cell.Entry),
            BossFilter.WorthTrying => remaining.Contains(cell.Entry) && cell.Row.Cut is { IsWorthTrying: true },
            _ => true,
        };
    }

    private static SchedulerSectionModel Section(string title, IReadOnlyList<SchedulerEntry> entries) => new() { Title = title, Cells = Cells(entries, null) };

    /// <summary>말머리가 되풀이되는지는 거르기 전의 묶음에서 봐야 거르는 조건을 바꿔도 이름이 그대로다.</summary>
    private static IReadOnlyList<SchedulerCell> Cells(IReadOnlyList<SchedulerEntry> entries, BossCutModel? cut)
    {
        var names = SchedulerNames.Shorten(entries.Select(entry => entry.Name));
        return [.. entries.Select(entry => new SchedulerCell(entry, SchedulerEntryRow.From(entry, names, cut?.Cell(entry))))];
    }
}
