using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MapleDock.App.Equipment;
using MapleDock.App.Growth;
using MapleDock.App.History;
using MapleDock.App.Overview;
using MapleDock.App.Settings;
using MapleDock.App.Shared;
using MapleDock.App.Skills;
using MapleDock.Core.Models;
using MapleDock.Core.Storage;
using MapleDock.Core.Sync;

namespace MapleDock.App.Characters;

public enum CharacterPage
{
    Overview,
    Equipment,
    Skills,
    Growth,
    History,
}

internal sealed record CharacterPageTab(CharacterPage Page, string Title, bool IsSelected)
{
    public Avalonia.Media.IBrush Background => IsSelected ? ThemeBrushes.Raised : ThemeBrushes.Surface;
    public Avalonia.Media.IBrush BorderBrush => IsSelected ? ThemeBrushes.Maple : ThemeBrushes.Line;
}

internal sealed record DayValues(GameDate Date, CharacterBasic? Basic, CharacterStat? Stat, ItemEquipment? Equipment);

/// <summary>한 캐릭터의 최신 값과 탭 화면. 저장된 것을 먼저 보여 주고, 없을 때만 저절로 받아 온다.</summary>
internal sealed partial class CharacterModel : ObservableObject, IDisposable
{
    private readonly string ocid;
    private readonly ApiAccess access;
    private readonly SnapshotStore store;
    private readonly BackfillRunner backfill;
    // 다른 캐릭터로 옮겨 가면 취소한다.
    private readonly CancellationTokenSource closing = new();
    private List<GameDate> recordedDays = [];
    private Dictionary<GameDate, DayValues> readyDays = [];
    private GrowthModel? growthModel;
    private HistoryModel? historyModel;

    public CharacterModel(string ocid, ApiAccess access, SnapshotStore store, BackfillRunner? backfill = null)
    {
        this.ocid = ocid;
        this.access = access;
        this.store = store;
        this.backfill = backfill ?? new BackfillRunner(access, store);
        BuildPageTabs();
    }

    public string Ocid => ocid;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Subtitle), nameof(HeaderName), nameof(ActiveBasic), nameof(Overview), nameof(PageContent))]
    public partial LatestSnapshot<CharacterBasic>? Basic { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Overview), nameof(PageContent))]
    public partial LatestSnapshot<CharacterStat>? Stat { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PageContent))]
    public partial LatestSnapshot<ItemEquipment>? Equipment { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PageContent))]
    public partial IReadOnlyList<(string Title, IReadOnlyList<Skill> Skills)>? Skills { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ActiveBasic), nameof(Overview), nameof(PageContent), nameof(ShowsDayBar), nameof(DayBarText), nameof(CanShowEarlierDay), nameof(CanShowLaterDay))]
    public partial DayValues? Day { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ActiveBasic), nameof(ShowsDayBar), nameof(PageContent))]
    public partial CharacterPage ActivePage { get; private set; } = CharacterPage.Overview;

    [ObservableProperty]
    public partial IReadOnlyList<CharacterPageTab> PageTabs { get; private set; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Subtitle), nameof(PageContent))]
    [NotifyCanExecuteChangedFor(nameof(RefreshCommand))]
    public partial bool IsRefreshing { get; private set; }

    /// <summary>오류나 알림. 없으면 null.</summary>
    [ObservableProperty]
    public partial string? Notice { get; private set; }

    public string HeaderName => Basic?.Value.Name ?? "";

    /// <summary>과거 기록은 개요와 장비에서만 본다. 성장과 기록은 늘 전체를 다룬다.</summary>
    public CharacterBasic? ActiveBasic =>
        Day is { } day && ActivePage is CharacterPage.Overview or CharacterPage.Equipment
            ? day.Basic
            : Basic?.Value;

    public bool ShowsDayBar => Day is not null && ActivePage is CharacterPage.Overview or CharacterPage.Equipment;

    public string DayBarText => Day is { } day ? $"{day.Date.LongText()} 기록" : "";

    public GameDate? EarlierDay => Day is { } day
        ? recordedDays.Where(date => date < day.Date).Select(date => (GameDate?)date).LastOrDefault()
        : null;

    public GameDate? LaterDay => Day is { } day
        ? recordedDays.Where(date => date > day.Date).Select(date => (GameDate?)date).FirstOrDefault()
        : null;

    public bool CanShowEarlierDay => EarlierDay is not null;
    public bool CanShowLaterDay => LaterDay is not null;

    /// <summary>개요 화면. 아직 받지 않았으면 안내.</summary>
    public object Overview => ActiveBasic is { } basic && (Day is { } day ? day.Stat : Stat?.Value) is { } stat
        ? new OverviewModel(basic, stat)
        : new Guide(EmptyText);

    public object PageContent => ActivePage switch
    {
        CharacterPage.Overview => Overview,
        CharacterPage.Equipment => (Day is { } day ? day.Equipment : Equipment?.Value) is { } gear
            ? new EquipmentModel(gear)
            : new Guide(EmptyText),
        CharacterPage.Skills => Skills is { Count: > 0 } groups
            ? new SkillsModel(groups)
            : IsRefreshing
                ? new Guide("스킬을 불러오는 중")
                : new Guide(Skills is null ? "아직 불러온 스킬이 없습니다" : "배운 4차 이상 스킬이 없습니다"),
        CharacterPage.Growth => EnsureGrowthModel() ?? (object)new Guide("아직 불러온 정보가 없습니다"),
        CharacterPage.History => EnsureHistoryModel(),
        _ => Overview,
    };

    public string Subtitle => IsRefreshing
        ? "불러오는 중"
        : Basic is { } basic ? $"{basic.FetchedAt.ToLocalTime():M월 d일 HH:mm} 조회" : "";

    private string EmptyText => Day is null ? "아직 불러온 정보가 없습니다" : "이날의 값은 서버가 비워 보냈습니다";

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
            await ReadSkills();
        }
        catch (Exception)
        {
            // 보이던 값을 그대로 둔다.
        }
    }

    [RelayCommand]
    private async Task SelectPage(CharacterPage page)
    {
        if (ActivePage == page) return;
        ActivePage = page;
        BuildPageTabs();
        if (page == CharacterPage.Equipment && Equipment is null && Day is null && CanRefresh)
        {
            await Capture(async () =>
            {
                if (access.Client is not { } client) return;
                IsRefreshing = true;
                try
                {
                    await new SnapshotLoader(client, store).RefreshAsync(CharacterResource.ItemEquipment, ocid, closing.Token);
                    await ReadSaved();
                }
                finally
                {
                    IsRefreshing = false;
                }
            });
        }
        else if (page == CharacterPage.Skills)
        {
            await OpenSkillsAsync();
        }
        else if (page == CharacterPage.Growth && EnsureGrowthModel() is { } growth)
        {
            await growth.LoadAsync();
        }
        else if (page == CharacterPage.History)
        {
            await EnsureHistoryModel().LoadAsync();
        }
    }

    public async Task OpenSkillsAsync()
    {
        await Capture(ReadSkills);
        if (Skills is null && CanRefresh) await RefreshSkillsAsync();
    }

    [RelayCommand(CanExecute = nameof(CanRefresh))]
    private async Task RefreshAsync()
    {
        if (ActivePage == CharacterPage.Skills)
        {
            await RefreshSkillsAsync();
            return;
        }
        await FetchAsync(loader => loader.RefreshStaleAsync(ocid, cancellation: closing.Token));
    }

    private Task RefreshSkillsAsync() =>
        FetchAsync(loader => loader.RefreshStaleSkillsAsync(ocid, cancellation: closing.Token));

    private async Task FetchAsync(Func<SnapshotLoader, Task<bool>> action)
    {
        if (access.Client is not { } client || IsRefreshing) return;
        IsRefreshing = true;
        await Capture(async () =>
        {
            var fetched = await action(new SnapshotLoader(client, store));
            await ReadSaved();
            await ReadSkills();
            if (!fetched) _ = ShowBriefly("받은 지 15분이 안 돼 다시 부르지 않았습니다. 서버 값도 평균 15분마다 바뀝니다.");
        });
        IsRefreshing = false;
    }

    [RelayCommand]
    private async Task ShowEarlierDay()
    {
        if (EarlierDay is { } target) await ShowDayAsync(target);
    }

    [RelayCommand]
    private async Task ShowLaterDay()
    {
        if (LaterDay is { } target) await ShowDayAsync(target);
    }

    [RelayCommand]
    private Task ShowLatest() => ShowDayAsync(null);

    public async Task ShowDayAsync(GameDate? date)
    {
        if (date is not { } target)
        {
            Day = null;
            return;
        }
        await Capture(async () =>
        {
            recordedDays = [.. (await store.HistoryAsync(ocid, GameDate.FirstRecorded)).Select(record => record.Date)];
            var current = await LoadDayValues(target);
            Day = current;
            var ready = new Dictionary<GameDate, DayValues> { [target] = current };
            if (EarlierDay is { } earlier) ready[earlier] = await LoadDayValues(earlier);
            if (LaterDay is { } later) ready[later] = await LoadDayValues(later);
            readyDays = ready;
            OnPropertyChanged(nameof(EarlierDay));
            OnPropertyChanged(nameof(LaterDay));
            OnPropertyChanged(nameof(CanShowEarlierDay));
            OnPropertyChanged(nameof(CanShowLaterDay));
        });
    }

    public void Dispose()
    {
        growthModel?.Dispose();
        historyModel?.Dispose();
        closing.Cancel();
        closing.Dispose();
    }

    private async Task<DayValues> LoadDayValues(GameDate date)
    {
        if (readyDays.TryGetValue(date, out var ready)) return ready;
        return new DayValues(
            date,
            await store.RecordIfCompleteAsync(CharacterResource.Basic, ocid, date),
            await store.RecordIfCompleteAsync(CharacterResource.Stat, ocid, date),
            await store.RecordIfCompleteAsync(CharacterResource.ItemEquipment, ocid, date));
    }

    private async Task ReadSaved()
    {
        Basic = await store.LatestAsync(CharacterResource.Basic, ocid);
        Stat = await store.LatestAsync(CharacterResource.Stat, ocid);
        Equipment = await store.LatestAsync(CharacterResource.ItemEquipment, ocid);
    }

    private async Task ReadSkills()
    {
        var groups = new List<(string Title, IReadOnlyList<Skill> Skills)>();
        foreach (var grade in SnapshotLoader.SkillGrades)
        {
            var saved = await store.LatestAsync(CharacterResource.Skills(grade), ocid);
            if (saved is null)
            {
                Skills = null;
                return;
            }
            var learned = saved.Value.Skills.Where(skill => skill.Level > 0).ToList();
            if (learned.Count > 0) groups.Add(($"{grade}차 스킬", learned));
        }
        var links = (await store.LatestAsync(CharacterResource.LinkSkills, ocid))?.Value;
        if (links is null)
        {
            Skills = null;
            return;
        }
        var linkList = new List<Skill>();
        if (links.Own is { } own) linkList.Add(own);
        linkList.AddRange(links.Received);
        if (linkList.Count > 0) groups.Add(("링크 스킬", linkList));
        Skills = groups;
    }

    private GrowthModel? EnsureGrowthModel()
    {
        if (growthModel is not null) return growthModel;
        if (Basic?.Value is not { } basic) return null;
        growthModel = new GrowthModel(ocid, basic.CreatedOn, store, backfill, access);
        return growthModel;
    }

    private HistoryModel EnsureHistoryModel()
    {
        historyModel ??= new HistoryModel(ocid, store, backfill, date =>
        {
            _ = ShowDayAndSwitchAsync(date);
        });
        return historyModel;
    }

    private async Task ShowDayAndSwitchAsync(GameDate date)
    {
        await ShowDayAsync(date);
        ActivePage = CharacterPage.Overview;
        BuildPageTabs();
    }

    private void BuildPageTabs()
    {
        PageTabs =
        [
            new CharacterPageTab(CharacterPage.Overview, "개요", ActivePage == CharacterPage.Overview),
            new CharacterPageTab(CharacterPage.Equipment, "장비", ActivePage == CharacterPage.Equipment),
            new CharacterPageTab(CharacterPage.Skills, "스킬", ActivePage == CharacterPage.Skills),
            new CharacterPageTab(CharacterPage.Growth, "성장", ActivePage == CharacterPage.Growth),
            new CharacterPageTab(CharacterPage.History, "기록", ActivePage == CharacterPage.History),
        ];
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
