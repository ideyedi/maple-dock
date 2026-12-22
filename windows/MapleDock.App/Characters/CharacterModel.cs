using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MapleDock.App.Equipment;
using MapleDock.App.Growth;
using MapleDock.App.Hexa;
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
    Symbols,
    Hexa,
    Growth,
    History,
    Expiration,
    Scheduler,
}

internal sealed record CharacterPageTab(CharacterPage Page, string Title, bool IsSelected, string Badge = "")
{
    public bool HasBadge => Badge.Length > 0;
    public Avalonia.Media.IBrush Foreground => IsSelected ? ThemeBrushes.Primary : ThemeBrushes.Secondary;
    public Avalonia.Media.IBrush IndicatorBrush => IsSelected ? ThemeBrushes.Maple : Avalonia.Media.Brushes.Transparent;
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
    private bool hasAllSkills;
    private DateTimeOffset? skillsFetchedAt;
    // 만료 목록을 만들 때 쓴 값들을 받은 시각. 목록은 읽을 때마다 새로 만들어져 그것만으로는 같은지 알 수 없다.
    private (DateTimeOffset?, DateTimeOffset?, DateTimeOffset?) expirationKey;
    private readonly Dictionary<CharacterPage, (object Key, object Content)> pages = [];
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

    /// <summary>이 캐릭터 옆에 웹 옥션을 열거나 닫는다. 없으면 버튼을 보이지 않는다.</summary>
    public System.Windows.Input.ICommand? AuctionCommand { get; init; }

    public bool HasAuction => AuctionCommand is not null;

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
    [NotifyPropertyChangedFor(nameof(PageContent))]
    public partial LatestSnapshot<SymbolEquipment>? Symbols { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PageContent))]
    public partial LatestSnapshot<HexaMatrix>? HexaMatrix { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PageContent))]
    public partial LatestSnapshot<HexaMatrixStat>? HexaStat { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PageContent))]
    public partial LatestSnapshot<PetEquipment>? Pets { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PageContent))]
    public partial LatestSnapshot<CashItemEquipment>? Cash { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PageContent))]
    public partial IReadOnlyList<ExpirationItem>? ExpirationItems { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PageContent))]
    public partial LatestSnapshot<CharacterScheduler>? Scheduler { get; private set; }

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
        ? new OverviewModel(
            basic,
            stat,
            Day is null ? DiagnosticItem.Evaluate(Basic?.Value, Equipment?.Value, Symbols?.Value, HexaMatrix?.Value, ExpirationItems, Scheduler?.Value) : null,
            Day is null ? CharacterSummaryText.Make(basic, stat, Equipment?.Value, Symbols?.Value, Scheduler?.Value) : null)
        : new Guide(EmptyText);

    /// <summary>지금 탭의 화면. 보이는 값이 그대로면 같은 것을 돌려줘, 새로고침하거나 다른 탭에 다녀와도 고른 칸·검색어가 남는다.</summary>
    public object PageContent
    {
        get
        {
            var key = PageKey;
            if (pages.TryGetValue(ActivePage, out var kept) && Equals(kept.Key, key)) return kept.Content;
            var content = BuildPage();
            // 안내 문구는 받는 중인지에 따라 바뀌므로 들고 있지 않는다.
            if (content is Guide) pages.Remove(ActivePage);
            else pages[ActivePage] = (key, content);
            return content;
        }
    }

    /// <summary>탭이 그리는 값이 언제 받은 것인지. 같으면 화면도 같다.</summary>
    private object PageKey => ActivePage switch
    {
        CharacterPage.Overview => (Day, Basic?.FetchedAt, Stat?.FetchedAt, Equipment?.FetchedAt, Symbols?.FetchedAt, HexaMatrix?.FetchedAt, (Scheduler?.FetchedAt, expirationKey)),
        CharacterPage.Equipment => (Day, Equipment?.FetchedAt),
        CharacterPage.Skills => (object?)skillsFetchedAt ?? ActivePage,
        CharacterPage.Symbols => (object?)Symbols?.FetchedAt ?? ActivePage,
        CharacterPage.Hexa => (HexaMatrix?.FetchedAt, HexaStat?.FetchedAt),
        CharacterPage.Expiration => expirationKey,
        CharacterPage.Scheduler => (object?)Scheduler?.FetchedAt ?? ActivePage,
        _ => ActivePage,
    };

    private object BuildPage() => ActivePage switch
    {
        CharacterPage.Overview => Overview,
        CharacterPage.Equipment => (Day is { } day ? day.Equipment : Equipment?.Value) is { } gear
            ? new EquipmentModel(gear)
            : new Guide(EmptyText),
        CharacterPage.Skills => Skills is { Count: > 0 } groups
            ? new SkillsModel(groups)
            : IsRefreshing
                ? new Guide("스킬을 불러오는 중")
                : new Guide(Skills is null ? "아직 불러온 스킬이 없습니다" : "배운 스킬이 없습니다"),
        CharacterPage.Symbols => Symbols?.Value is { Symbols.Count: > 0 } symbols
            ? new SymbolsModel(symbols)
            : IsRefreshing
                ? new Guide("심볼을 불러오는 중")
                : new Guide(Symbols is null ? "아직 불러온 심볼이 없습니다" : "장착한 심볼이 없습니다"),
        CharacterPage.Hexa => (HexaMatrix?.Value is { Cores.Count: > 0 } || HexaStat?.Value is { } hs && (hs.ActiveCores.Count > 0 || hs.PresetCores.Count > 0))
            ? new HexaModel(HexaMatrix?.Value, HexaStat?.Value)
            : IsRefreshing
                ? new Guide("HEXA 정보를 불러오는 중")
                : new Guide(HexaMatrix is null && HexaStat is null ? "아직 불러온 HEXA 정보가 없습니다" : "활성화된 HEXA 코어가 없습니다"),
        CharacterPage.Expiration => ExpirationItems is { } items
            ? new ExpirationModel(items)
            : IsRefreshing
                ? new Guide("만료일 정보를 불러오는 중")
                : new Guide("아직 불러온 만료일 정보가 없습니다"),
        CharacterPage.Scheduler => Scheduler?.Value is { IsEmpty: false } sched
            ? new SchedulerModel(sched)
            : IsRefreshing
                ? new Guide("스케줄러 정보를 불러오는 중")
                : new Guide(Scheduler is null ? "아직 불러온 스케줄러 정보가 없습니다" : "등록된 스케줄러 항목이 없습니다"),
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
        await ReadPhase2Leniently();
        BuildPageTabs();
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
        await ReadPhase2Leniently();
    }

    [RelayCommand]
    private async Task SelectPage(CharacterPage page)
    {
        if (ActivePage == page) return;
        Notice = null;
        ActivePage = page;
        BuildPageTabs();
        switch (page)
        {
            case CharacterPage.Equipment when Equipment is null && Day is null && CanRefresh:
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
                break;
            case CharacterPage.Skills:
                await OpenSkillsAsync();
                break;
            case CharacterPage.Symbols:
                await Capture(async () => Symbols = await store.LatestAsync(CharacterResource.SymbolEquipment, ocid));
                if (Symbols is null && CanRefresh) await RefreshSymbolsAsync();
                break;
            case CharacterPage.Hexa:
                await Capture(async () =>
                {
                    HexaMatrix = await store.LatestAsync(CharacterResource.HexaMatrix, ocid);
                    HexaStat = await store.LatestAsync(CharacterResource.HexaMatrixStat, ocid);
                });
                if ((HexaMatrix is null || HexaStat is null) && CanRefresh) await RefreshHexaAsync();
                break;
            case CharacterPage.Expiration:
                await Capture(ReadExpiration);
                if ((Pets is null || Cash is null || Equipment is null) && CanRefresh) await RefreshExpirationAsync();
                break;
            case CharacterPage.Scheduler:
                await Capture(async () => Scheduler = await store.LatestAsync(CharacterResource.Scheduler, ocid));
                if (Scheduler is null && CanRefresh) await RefreshSchedulerAsync();
                break;
            case CharacterPage.Growth when EnsureGrowthModel() is { } growth:
                await growth.LoadAsync();
                break;
            case CharacterPage.History:
                await EnsureHistoryModel().LoadAsync();
                break;
        }
    }

    public async Task OpenSkillsAsync()
    {
        await Capture(ReadSkills);
        if ((Skills is null || !hasAllSkills) && CanRefresh) await RefreshSkillsAsync();
    }

    [RelayCommand(CanExecute = nameof(CanRefresh))]
    private Task RefreshAsync() => ActivePage switch
    {
        CharacterPage.Skills => RefreshSkillsAsync(),
        CharacterPage.Symbols => RefreshSymbolsAsync(),
        CharacterPage.Hexa => RefreshHexaAsync(),
        CharacterPage.Expiration => RefreshExpirationAsync(),
        CharacterPage.Scheduler => RefreshSchedulerAsync(),
        _ => FetchAsync(ReadSaved, loader => loader.RefreshStaleAsync(ocid, cancellation: closing.Token)),
    };

    private Task RefreshSkillsAsync() =>
        FetchAsync(ReadSkills, loader => loader.RefreshStaleSkillsAsync(ocid, cancellation: closing.Token));

    private Task RefreshSymbolsAsync() =>
        FetchAsync(async () => Symbols = await store.LatestAsync(CharacterResource.SymbolEquipment, ocid),
            loader => loader.RefreshStaleSymbolsAsync(ocid, cancellation: closing.Token));

    private Task RefreshHexaAsync() =>
        FetchAsync(async () =>
        {
            HexaMatrix = await store.LatestAsync(CharacterResource.HexaMatrix, ocid);
            HexaStat = await store.LatestAsync(CharacterResource.HexaMatrixStat, ocid);
        }, loader => loader.RefreshStaleHexaAsync(ocid, cancellation: closing.Token));

    private Task RefreshExpirationAsync() =>
        FetchAsync(async () =>
        {
            Equipment = await store.LatestAsync(CharacterResource.ItemEquipment, ocid);
            await ReadExpiration();
        }, loader => loader.RefreshStaleExpirationAsync(ocid, cancellation: closing.Token));

    private Task RefreshSchedulerAsync() =>
        FetchAsync(async () => Scheduler = await store.LatestAsync(CharacterResource.Scheduler, ocid),
            loader => loader.RefreshStaleSchedulerAsync(ocid, cancellation: closing.Token));

    private async Task FetchAsync(Func<Task> read, Func<SnapshotLoader, Task<bool>> action)
    {
        if (access.Client is not { } client || IsRefreshing) return;
        IsRefreshing = true;
        await Capture(async () =>
        {
            var fetched = await action(new SnapshotLoader(client, store));
            await read();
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
        var missing = false;
        DateTimeOffset? newest = null;
        foreach (var grade in SnapshotLoader.AllSkillGradeKeys)
        {
            var saved = await store.LatestAsync(CharacterResource.Skills(grade), ocid);
            if (saved is null)
            {
                missing = true;
                continue;
            }
            if (newest is null || saved.FetchedAt > newest) newest = saved.FetchedAt;
            var learned = saved.Value.Skills.Where(skill => skill.Level > 0).ToList();
            if (learned.Count > 0) groups.Add((SkillsModel.TitleForGradeKey(grade), learned));
        }
        var linkSkills = await store.LatestAsync(CharacterResource.LinkSkills, ocid);
        if (linkSkills is not null && (newest is null || linkSkills.FetchedAt > newest)) newest = linkSkills.FetchedAt;
        var links = linkSkills?.Value;
        if (links is null)
        {
            missing = true;
        }
        else
        {
            var linkList = new List<Skill>();
            if (links.Own is { } own) linkList.Add(own);
            linkList.AddRange(links.Received);
            if (linkList.Count > 0) groups.Add(("링크 스킬", linkList));
        }
        hasAllSkills = !missing;
        skillsFetchedAt = newest;
        Skills = groups.Count == 0 && missing ? null : groups;
    }

    private async Task ReadExpiration()
    {
        Pets = await store.LatestAsync(CharacterResource.PetEquipment, ocid);
        Cash = await store.LatestAsync(CharacterResource.CashItemEquipment, ocid);
        expirationKey = (Equipment?.FetchedAt, Pets?.FetchedAt, Cash?.FetchedAt);
        if (Equipment is not null || Pets is not null || Cash is not null)
        {
            ExpirationItems = ExpirationItem.Collect(Equipment?.Value, Pets?.Value, Cash?.Value);
        }
        else
        {
            ExpirationItems = null;
        }
    }

    private async Task ReadPhase2Leniently()
    {
        try { Symbols = await store.LatestAsync(CharacterResource.SymbolEquipment, ocid); } catch (Exception) { }
        try { HexaMatrix = await store.LatestAsync(CharacterResource.HexaMatrix, ocid); } catch (Exception) { }
        try { HexaStat = await store.LatestAsync(CharacterResource.HexaMatrixStat, ocid); } catch (Exception) { }
        try { Scheduler = await store.LatestAsync(CharacterResource.Scheduler, ocid); } catch (Exception) { }
        try { await ReadExpiration(); } catch (Exception) { }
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
        var urgent = ExpirationItems is { } items ? ExpirationSummary.From(items).UrgentCount : 0;
        PageTabs =
        [
            new CharacterPageTab(CharacterPage.Overview, "개요", ActivePage == CharacterPage.Overview),
            new CharacterPageTab(CharacterPage.Equipment, "장비", ActivePage == CharacterPage.Equipment),
            new CharacterPageTab(CharacterPage.Skills, "스킬", ActivePage == CharacterPage.Skills),
            new CharacterPageTab(CharacterPage.Symbols, "심볼", ActivePage == CharacterPage.Symbols),
            new CharacterPageTab(CharacterPage.Hexa, "HEXA", ActivePage == CharacterPage.Hexa),
            new CharacterPageTab(CharacterPage.Growth, "성장", ActivePage == CharacterPage.Growth),
            new CharacterPageTab(CharacterPage.History, "기록", ActivePage == CharacterPage.History),
            new CharacterPageTab(CharacterPage.Expiration, "만료", ActivePage == CharacterPage.Expiration, urgent > 0 ? urgent.ToString() : ""),
            new CharacterPageTab(CharacterPage.Scheduler, "일정", ActivePage == CharacterPage.Scheduler),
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
