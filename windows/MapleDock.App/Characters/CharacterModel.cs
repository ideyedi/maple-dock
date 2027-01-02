using System.ComponentModel;
using System.Runtime.ExceptionServices;
using Avalonia.Media;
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
using MapleDock.Core.Bosses;
using MapleDock.Core.Models;
using MapleDock.Core.OpenApi;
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
    Loadout,
    Growth,
    History,
    Expiration,
    Scheduler,
}

/// <summary>탭이나, 탭 안의 화면을 고르는 칸.</summary>
/// <param name="Page">탭이면 그 묶음을 대표하는 화면.</param>
internal sealed record CharacterPageTab(CharacterPage Page, string Title, bool IsSelected, string Badge = "")
{
    public bool HasBadge => Badge.Length > 0;
    public IImage Icon => AppAssets.Menu(Page.ToString().ToLowerInvariant());
    public string AccessibleName => Title + (HasBadge ? $", 곧 만료 {Badge}건" : "") + (IsSelected ? ", 선택됨" : "");
    public IBrush Foreground => IsSelected ? ThemeBrushes.Primary : ThemeBrushes.Secondary;
    public IBrush Background => IsSelected ? ThemeBrushes.Raised : Brushes.Transparent;
    public IBrush IndicatorBrush => IsSelected ? ThemeBrushes.Maple : Brushes.Transparent;
}

internal sealed record DayValues(GameDate Date, CharacterBasic? Basic, CharacterStat? Stat, ItemEquipment? Equipment)
{
    public bool IsComplete => (Basic, Stat, Equipment) is (not null, not null, not null);
}

/// <summary>한 캐릭터의 최신 값과 탭 화면. 저장된 것을 먼저 보여 주고, 없을 때만 저절로 받아 온다(일정은 오래됐을 때도).</summary>
internal sealed partial class CharacterModel : ObservableObject, IDisposable
{
    private readonly string ocid;
    private readonly ApiAccess access;
    private readonly SnapshotStore store;
    private readonly BackfillRunner backfill;
    // 다른 캐릭터로 옮겨 가면 취소하고, 돌아오면 아래 넷을 새로 둔다. 끊긴 받기가 늦게 끝나도 새 받기를 건드리지 않는다.
    private CancellationTokenSource closing = new();
    // 정리한 뒤에는 closing 에서 꺼낼 수 없어 미리 꺼내 둔다.
    private CancellationToken closed;
    // 받기는 한 번에 하나씩 한다. 차례를 기다리는 것과 받는 중인 것을 자료별로 하나씩만 둔다.
    private SemaphoreSlim turn = new(1, 1);
    private HashSet<CharacterPage> fetching = [];
    /// <summary>세팅 탭의 버튼으로 유니온을 기다리거나 받는 중이다. 탭이 여는 자료와 따로 센다.</summary>
    private bool isFetchingUnion;
    /// <summary>개요의 점검에서 빠진 자료를 기다리거나 받는 중이다.</summary>
    private bool isFetchingRest;
    private List<GameDate> recordedDays = [];
    private Dictionary<GameDate, DayValues> readyDays = [];
    /// <summary>Day 를 읽은 때의 RecordRevision.</summary>
    private int dayRevision;
    private bool hasAllSkills;
    private (DateTimeOffset? Oldest, DateTimeOffset? Newest) skillsFetchedAt;
    // 일정을 마지막으로 불러 본 때. 실패해도 창으로 돌아올 때마다 부르지 않게 한다.
    private DateTimeOffset scheduleTriedAt;
    /// <summary>일정이 보이는 대로 보스로 내려간다. 그 전에 다른 탭으로 가면 그만둔다.</summary>
    private bool isToBosses;
    /// <summary>내려갈 보스. null 이면 보스의 제목으로 간다.</summary>
    private Boss? soughtBoss;
    /// <summary>저절로 받은 일정이 비어 와서 앞날의 것을 저장소에 둔 때.</summary>
    private DateTimeOffset emptyScheduleAt;
    /// <summary>만료까지 남은 날을 센 때.</summary>
    private DateTimeOffset countedAt = DateTimeOffset.UtcNow;
    private readonly Dictionary<CharacterPage, (object Key, object Content)> pages = [];
    /// <summary>탭마다 마지막에 본 화면. 탭은 대표 화면으로 적는다.</summary>
    private readonly Dictionary<CharacterPage, CharacterPage> viewed = [];
    private GrowthModel? growthModel;
    private HistoryModel? historyModel;
    private EquipmentModel? equipmentModel;
    private HexaModel? hexaModel;
    private SymbolsPageModel? symbolsModel;
    /// <summary>심볼이 하루에 얻는 수. 한 번 읽은 뒤로는 적은 것이 늘 최신이다.</summary>
    private SymbolDaily? symbolDaily;
    private bool isSavingDaily;
    private ExpirationModel? expirationModel;
    private List<string?>? heldChanges;
    /// <summary>성장이나 기록을 읽지 못해 위의 알림에 적은 글.</summary>
    private string? readError;

    public CharacterModel(string ocid, ApiAccess access, SnapshotStore store, BackfillRunner? backfill = null)
    {
        this.ocid = ocid;
        this.access = access;
        this.store = store;
        this.backfill = backfill ?? new BackfillRunner(access, store);
        closed = closing.Token;
        BuildPageTabs();
    }

    public string Ocid => ocid;

    /// <summary>탭마다 보던 자리. 화면은 탭을 옮길 때마다 새로 만들어져 스스로 기억하지 못한다.</summary>
    public Dictionary<(CharacterPage Page, string Name), Avalonia.Vector> Scrolled { get; } = [];

    /// <summary>이 캐릭터 옆에 웹 옥션을 열거나 닫는다. 없으면 버튼을 보이지 않는다.</summary>
    public System.Windows.Input.ICommand? AuctionCommand { get; init; }

    public bool HasAuction => AuctionCommand is not null;

    /// <summary>허수딜 기록을 연다.</summary>
    public System.Windows.Input.ICommand? DummyCommand { get; init; }

    /// <summary>일정 탭에서 고른 필터를 두는 곳.</summary>
    public AppSettings Settings { get; init; } = new();

    /// <summary>닉네임으로 추가한 캐릭터. 일정은 키를 발급받은 계정의 캐릭터만 와서 부르지 않는다.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Overview), nameof(PageContent))]
    [NotifyCanExecuteChangedFor(nameof(RefreshCommand))]
    public partial bool IsManual { get; set; }

    /// <summary>받아 둔 일정도 없고 받을 수도 없어 일정 대신 보스컷만 보인다.</summary>
    private bool IsCutOnly => IsManual || access.KeyState == KeyState.Missing && Scheduler is null;

    /// <summary>날짜별 기록이 하나라도 있는지. 내 키가 없을 때 성장과 기록을 열며 센다.</summary>
    private bool hasRecords;

    /// <summary>그 탭의 자료를 부를 것. 넥슨을 많이 부르거나 계정의 것이면 내 키로만 부른다. 부를 수 없으면 null.</summary>
    private OpenApiClient? ClientOf(CharacterPage page) => page switch
    {
        CharacterPage.Skills or CharacterPage.Growth or CharacterPage.History => access.Client,
        CharacterPage.Scheduler when !IsCutOnly => access.Client,
        _ => access.Viewer,
    };

    /// <summary>내 키가 없어 받을 수 없고 받아 둔 것도 없는 탭의 안내. 볼 수 있으면 null.</summary>
    private Guide? LockedGuide => access.KeyState != KeyState.Missing ? null : ActivePage switch
    {
        CharacterPage.Skills when Skills is null => Locked("스킬은 캐릭터마다 넥슨을 열두 번 불러야 해 내 API 키로만 받습니다. 키를 넣으면 이 캐릭터의 스킬을 볼 수 있습니다."),
        CharacterPage.Growth when !hasRecords => Locked("성장은 날짜마다 넥슨을 불러야 해 내 API 키로만 받습니다. 키를 넣으면 이 캐릭터의 성장을 볼 수 있습니다."),
        CharacterPage.History when !hasRecords => Locked("기록은 날짜마다 넥슨을 불러야 해 내 API 키로만 받습니다. 키를 넣으면 이 캐릭터의 기록을 볼 수 있습니다."),
        _ => null,
    };

    private Guide Locked(string reason) => Guide.Locked(access, reason);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Subtitle), nameof(ActiveBasic), nameof(Overview), nameof(PageContent), nameof(Banner))]
    public partial LatestSnapshot<CharacterBasic>? Basic { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Subtitle), nameof(Overview), nameof(PageContent), nameof(Banner))]
    public partial LatestSnapshot<CharacterStat>? Stat { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Subtitle), nameof(PageContent), nameof(Banner))]
    public partial LatestSnapshot<ItemEquipment>? Equipment { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Subtitle), nameof(PageContent), nameof(Banner))]
    public partial IReadOnlyList<(string Title, IReadOnlyList<Skill> Skills)>? Skills { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Subtitle), nameof(PageContent), nameof(Banner))]
    public partial LatestSnapshot<SymbolEquipment>? Symbols { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Subtitle), nameof(PageContent), nameof(Banner))]
    public partial LatestSnapshot<HexaMatrix>? HexaMatrix { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Subtitle), nameof(PageContent), nameof(Banner))]
    public partial LatestSnapshot<HexaMatrixStat>? HexaStat { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Subtitle), nameof(PageContent), nameof(Banner))]
    public partial LatestSnapshot<HyperStat>? HyperStat { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Subtitle), nameof(PageContent), nameof(Banner))]
    public partial LatestSnapshot<Ability>? Ability { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Subtitle), nameof(PageContent), nameof(Banner))]
    public partial LatestSnapshot<SetEffect>? SetEffect { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PageContent))]
    public partial LatestSnapshot<Union>? Union { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PageContent))]
    public partial LatestSnapshot<UnionRaider>? UnionRaider { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PageContent))]
    public partial LatestSnapshot<UnionArtifact>? UnionArtifact { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PageContent))]
    public partial LatestSnapshot<UnionChampion>? UnionChampion { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Subtitle), nameof(PageContent), nameof(Banner))]
    public partial LatestSnapshot<PetEquipment>? Pets { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Subtitle), nameof(PageContent), nameof(Banner))]
    public partial LatestSnapshot<CashItemEquipment>? Cash { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PageContent), nameof(Banner))]
    public partial IReadOnlyList<ExpirationItem>? ExpirationItems { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Subtitle), nameof(PageContent), nameof(Banner))]
    public partial LatestSnapshot<CharacterScheduler>? Scheduler { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Subtitle), nameof(ActiveBasic), nameof(Overview), nameof(PageContent), nameof(Banner), nameof(ShowsDayBar), nameof(DayBarText), nameof(CanShowEarlierDay), nameof(CanShowLaterDay))]
    public partial DayValues? Day { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Subtitle), nameof(ActiveBasic), nameof(ShowsDayBar), nameof(PageContent), nameof(Banner))]
    [NotifyCanExecuteChangedFor(nameof(RefreshCommand))]
    public partial CharacterPage ActivePage { get; private set; } = CharacterPage.Overview;

    partial void OnActivePageChanged(CharacterPage value) => viewed[MainOf(CharacterTabs.Of(NameOf(value)))] = value;

    [ObservableProperty]
    public partial IReadOnlyList<CharacterPageTab> PageTabs { get; private set; } = [];

    /// <summary>고른 탭 안의 화면들. 하나뿐인 탭이면 비어 있다.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPageChoices))]
    public partial IReadOnlyList<CharacterPageTab> PageChoices { get; private set; } = [];

    public bool HasPageChoices => PageChoices.Count > 0;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Subtitle), nameof(PageContent), nameof(Banner), nameof(RefreshText))]
    [NotifyCanExecuteChangedFor(nameof(RefreshCommand), nameof(FetchUnionCommand), nameof(FetchRestCommand))]
    public partial bool IsRefreshing { get; private set; }

    /// <summary>오류나 알림. 없으면 null.</summary>
    [ObservableProperty]
    public partial string? Notice { get; private set; }

    /// <summary>알림 옆에 키를 넣는 버튼을 둔다. 키 없이 보는 한도를 다 썼을 때다.</summary>
    [ObservableProperty]
    public partial bool NoticeAsksKey { get; private set; }

    public System.Windows.Input.ICommand AskKeyCommand => access.AskKeyCommand;

    partial void OnNoticeChanged(string? value) => NoticeAsksKey = false;

    /// <summary>방금 받지 못했고 다시 받아 볼 만할 때, 저장된 값이 하나도 없는 화면에 보일 안내.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Overview), nameof(PageContent), nameof(Banner))]
    private partial Guide? RetryGuide { get; set; }

    /// <summary>이 캐릭터의 허수딜 기록. 개요의 DPS 한 줄에만 쓴다.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Overview), nameof(PageContent))]
    private partial SavedDummy? Dummy { get; set; }

    /// <summary>개요가 아닌 화면에 두는 얇은 배너. 개요는 제 배너가 있다.</summary>
    public BannerModel? Banner =>
        !HasOwnBanner && (ActiveBasic ?? Basic?.Value) is { } basic ? BannerModel.Thin(basic, Subtitle) : null;

    private bool HasOwnBanner => ActivePage == CharacterPage.Overview && ActiveBasic is not null && ActiveStat is not null;

    /// <summary>과거 기록은 개요와 장비에서만 본다. 성장과 기록은 늘 전체를 다룬다.</summary>
    public CharacterBasic? ActiveBasic =>
        Day is { } day && ActivePage is CharacterPage.Overview or CharacterPage.Equipment
            ? day.Basic
            : Basic?.Value;

    private CharacterStat? ActiveStat => Day is { } day ? day.Stat : Stat?.Value;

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
    public object Overview => ActiveBasic is { } basic && ActiveStat is { } stat
        ? new OverviewModel(
            basic,
            stat,
            Day is null ? FetchedText(Oldest(Basic?.FetchedAt, Stat?.FetchedAt)) : "",
            Day is null ? DiagnosticItem.Evaluate(
                Basic?.Value, Equipment?.Value, Symbols?.Value, HexaMatrix?.Value, ExpirationItems, TodayScheduler?.Value,
                MissingNames, countedAt) : null,
            Day is null ? CharacterSummaryText.Make(basic, stat, Equipment?.Value, TodayScheduler?.Value) : null,
            Day is null ? Dps(stat) : null,
            DummyCommand,
            // 지난 날짜를 볼 때는 지금의 목표를 섞지 않는다.
            Day is null ? NextBoss.Find(BossTable.Current, CombatState.From(basic, stat, Equipment?.Value), Settings.PickedPotions, basic.Job) : null,
            ShowBossesCommand,
            Ability?.Value.HuntingText,
            Day is null && access.Client is not null && MissingNames.Count is > 0 and var missing ? new RestButton(missing, FetchRestCommand) { IsFetching = isFetchingRest } : null)
        : EmptyGuide;

    /// <summary>점검에 쓰는 자료 가운데 받지 않은 것.</summary>
    private List<string> MissingNames =>
        DiagnosticItem.Missing(Equipment?.Value, Pets?.Value, Cash?.Value, Symbols?.Value, HexaMatrix?.Value, TodayScheduler?.Value, hasSchedule: !IsManual);

    /// <summary>허수딜 기록이 있으면 지금 전투력에 맞춘 그 값, 없으면 실전 예상 DPS.</summary>
    private DpsLine? Dps(CharacterStat stat) =>
        Dummy is { } dummy && dummy.Entry.Record(dummy.State) is { } record
            ? DpsLine.Measured(record, dummy.Date, stat, Equipment?.Value, Settings.PickedPotions, GameDate.Containing(DateTimeOffset.UtcNow))
            : DpsLine.Expected(stat.CombatPower);

    /// <summary>오늘 받은 일정. 일정은 날마다 새로 시작해, 지난 것으로는 남은 횟수를 말할 수 없다.</summary>
    private LatestSnapshot<CharacterScheduler>? TodayScheduler =>
        ShownScheduler is { } scheduler && GameDate.Containing(scheduler.FetchedAt) == GameDate.Containing(DateTimeOffset.UtcNow) ? scheduler : null;

    /// <summary>이 탭에 보이는 일정. 날이 바뀐 뒤 비어 온 일정은 저장하지 않지만(주간 보스가 이번 주에 받아 둔 것을 쓴다), 여기에는 어제의 완료 표시를 남기지 않고 빈 것으로 보인다.</summary>
    private LatestSnapshot<CharacterScheduler>? ShownScheduler =>
        Scheduler is { } saved && GameDate.Containing(saved.FetchedAt) < GameDate.Containing(emptyScheduleAt)
            ? new(new CharacterScheduler([], [], [], null, null), emptyScheduleAt)
            : Scheduler;

    private Loadout Loadout => new(HyperStat?.Value, Ability?.Value, SetEffect?.Value);

    private UnionCheck UnionCheck => new(Part(Union), Part(UnionRaider), Part(UnionArtifact), Part(UnionChampion));

    private static UnionPart<T>? Part<T>(LatestSnapshot<T>? saved) => saved is null ? null : new(saved.Value, saved.FetchedAt);

    /// <summary>지금 탭의 화면. 보이는 값이 그대로면 같은 것을 돌려줘, 새로고침하거나 다른 탭에 다녀와도 고른 칸·검색어가 남는다.</summary>
    public object PageContent
    {
        get
        {
            var key = PageKey;
            if (pages.TryGetValue(ActivePage, out var kept) && Equals(kept.Key, key)) return kept.Content;
            var content = BuildPage();
            // 잠긴 탭과 안내 문구는 받는 중인지에 따라 바뀌므로 들고 있지 않는다.
            if (content is Guide) pages.Remove(ActivePage);
            else pages[ActivePage] = (key, content);
            return content;
        }
    }

    /// <summary>탭이 그리는 값이 언제 받은 것인지. 같으면 화면도 같다.</summary>
    private object PageKey => ActivePage switch
    {
        CharacterPage.Overview => (Day, Basic?.FetchedAt, Stat?.FetchedAt, Equipment?.FetchedAt, Symbols?.FetchedAt, HexaMatrix?.FetchedAt, (IsManual, TodayScheduler?.FetchedAt, Ability?.FetchedAt, ExpirationKey, Dummy, PotionKey, access.Client is null)),
        CharacterPage.Equipment => (Day, Equipment?.FetchedAt),
        CharacterPage.Skills => (object?)skillsFetchedAt.Newest ?? ActivePage,
        CharacterPage.Symbols => (object?)Symbols?.FetchedAt ?? ActivePage,
        CharacterPage.Hexa => (HexaMatrix?.FetchedAt, HexaStat?.FetchedAt),
        CharacterPage.Loadout => (HyperStat?.FetchedAt, Ability?.FetchedAt, SetEffect?.FetchedAt, Union?.FetchedAt, UnionRaider?.FetchedAt, UnionArtifact?.FetchedAt, UnionChampion?.FetchedAt, isFetchingUnion, access.KeyState),
        CharacterPage.Expiration => ExpirationKey,
        CharacterPage.Scheduler => (IsCutOnly, ShownScheduler?.FetchedAt, Basic?.FetchedAt, Stat?.FetchedAt, Equipment?.FetchedAt, Ability?.FetchedAt),
        _ => ActivePage,
    };

    /// <summary>개요의 DPS 도움말과 다음 목표 보스에 쓴 켠 물약. 일정이나 허수딜에서 바꾼다.</summary>
    private string PotionKey => string.Join(',', Settings.PickedPotions.Select(potion => potion.Id));

    /// <summary>만료 목록을 만들 때 쓴 값들을 받은 시각과 남은 날을 센 때. 목록은 값이 올 때마다 새로 만들어져 그것만으로는 같은지 알 수 없다.</summary>
    private (DateTimeOffset?, DateTimeOffset?, DateTimeOffset?, (GameDate, DateTimeOffset?)) ExpirationKey => (Equipment?.FetchedAt, Pets?.FetchedAt, Cash?.FetchedAt, CountKey(countedAt));

    /// <summary>같으면 만료까지 남은 날도, 만료된 수도 같다.</summary>
    private (GameDate Day, DateTimeOffset? NextEnd) CountKey(DateTimeOffset at) => (GameDate.Containing(at), ExpirationItems is { } items ? ExpirationSummary.NextEnd(items, at) : null);

    private object BuildPage() => LockedGuide ?? ActivePage switch
    {
        CharacterPage.Overview => Overview,
        CharacterPage.Equipment => (Day is { } day ? day.Equipment : Equipment?.Value) is { } gear
            ? ShowEquipment(gear)
            : EmptyGuide,
        CharacterPage.Skills => Skills is { Count: > 0 } groups
            ? ShowSkills(groups)
            : IsRefreshing
                ? new Guide("스킬을 불러오는 중")
                : Skills is null ? Missing("아직 불러온 스킬이 없습니다") : new Guide("배운 스킬이 없습니다"),
        CharacterPage.Symbols => Symbols?.Value is { Symbols.Count: > 0 } symbols
            ? ShowSymbols(symbols)
            : IsRefreshing
                ? new Guide("심볼을 불러오는 중")
                : Symbols is null ? Missing("아직 불러온 심볼이 없습니다") : new Guide("장착한 심볼이 없습니다"),
        CharacterPage.Hexa => (HexaMatrix?.Value is { Cores.Count: > 0 } || HexaStat?.Value is { } hs && (hs.ActiveCores.Count > 0 || hs.PresetCores.Count > 0))
            ? ShowHexa()
            : IsRefreshing
                ? new Guide("HEXA 정보를 불러오는 중")
                : HexaMatrix is null || HexaStat is null ? Missing("아직 불러온 HEXA 정보가 없습니다") : new Guide("활성화된 HEXA 코어가 없습니다"),
        CharacterPage.Loadout => Loadout.HasContent || Loadout.IsComplete || UnionCheck.HasContent
            ? ShowLoadout()
            : IsRefreshing ? new Guide(Loadout.LoadingText) : Missing(Loadout.NotLoadedText),
        // 장비만 있어도 목록은 만들어진다. 펫과 캐시를 받기 전에는 비었다고 말하지 않는다.
        CharacterPage.Expiration => ExpirationItems is { Count: > 0 } items
            ? ShowExpiration(items)
            : IsRefreshing
                ? new Guide("만료일 정보를 불러오는 중")
                : ExpirationItems is null || Pets is null || Cash is null ? Missing("아직 불러온 만료일 정보가 없습니다") : new Guide("기간제 항목이 없습니다"),
        CharacterPage.Scheduler when IsCutOnly => BossCut() is not null
            ? ShowScheduler(BossTable.Schedule)
            : IsRefreshing
                ? new Guide("보스컷을 불러오는 중")
                : Stat is null ? Missing("아직 불러온 정보가 없습니다")
                : new Guide("스탯이 없어 보스컷을 계산할 수 없습니다", "오래 접속하지 않은 캐릭터는 스탯이 비어 있을 수 있습니다. 일정은 API 키를 발급받은 계정의 캐릭터만 나옵니다."),
        // 일정이 비어도 셈할 수 있으면 보스컷은 보인다.
        CharacterPage.Scheduler => ShownScheduler?.Value is { } sched && (!sched.IsEmpty || BossCut() is not null)
            ? ShowScheduler(sched)
            : IsRefreshing
                ? new Guide("스케줄러 정보를 불러오는 중")
                : Scheduler is null ? Missing("아직 불러온 스케줄러 정보가 없습니다") : new Guide("등록된 스케줄러 항목이 없습니다"),
        CharacterPage.Growth => EnsureGrowthModel() ?? (object)EmptyGuide,
        CharacterPage.History => EnsureHistoryModel(),
        _ => Overview,
    };

    /// <summary>장비가 비어 온 날을 지나 옮겨 가도 고른 칸과 프리셋이 남게, pages 와 따로 하나를 두고 내용만 바꾼다.</summary>
    private EquipmentModel ShowEquipment(ItemEquipment gear)
    {
        if (equipmentModel is null) return equipmentModel = new EquipmentModel(gear);
        equipmentModel.Update(gear);
        return equipmentModel;
    }

    /// <summary>새 값이 와도 적던 칸이 남게 내용만 바꾼다.</summary>
    private SymbolsPageModel ShowSymbols(SymbolEquipment symbols)
    {
        if (symbolsModel is null) return symbolsModel = new SymbolsPageModel(symbols, symbolDaily ?? SymbolDaily.Empty, daily => _ = SaveSymbolDailyAsync(daily));
        symbolsModel.Update(symbols);
        return symbolsModel;
    }

    /// <summary>저장소는 잇달아 부른 것을 부른 차례대로 쓰지 않을 때가 있다. 하나씩 저장해 마지막에 적은 것이 남게 한다.</summary>
    private async Task SaveSymbolDailyAsync(SymbolDaily daily)
    {
        symbolDaily = daily;
        if (isSavingDaily) return;
        isSavingDaily = true;
        try
        {
            do
            {
                daily = symbolDaily;
                await store.SaveSymbolDailyAsync(ocid, daily);
            }
            while (daily != symbolDaily);
        }
        catch (Exception)
        {
            Notice = "하루에 얻는 수를 저장하지 못했습니다.";
        }
        finally
        {
            isSavingDaily = false;
        }
    }

    /// <summary>새로 받아도 적어 둔 조각과 고른 목표가 남게 하나를 두고 내용만 바꾼다.</summary>
    private HexaModel ShowHexa()
    {
        if (hexaModel is null) return hexaModel = new HexaModel(HexaMatrix?.Value, HexaStat?.Value);
        hexaModel.Update(HexaMatrix?.Value, HexaStat?.Value);
        return hexaModel;
    }

    /// <summary>새 값이 와도 고른 종류가 남게 내용만 바꾼다.</summary>
    private ExpirationModel ShowExpiration(IReadOnlyList<ExpirationItem> items)
    {
        if (expirationModel is null) return expirationModel = new ExpirationModel(items, countedAt);
        expirationModel.Update(items, countedAt);
        return expirationModel;
    }

    /// <summary>차수가 하나씩 더해지는 동안 고른 스킬과 검색어가 남게, 보이던 화면이 있으면 내용만 바꾼다.</summary>
    private SkillsModel ShowSkills(IReadOnlyList<(string Title, IReadOnlyList<Skill> Skills)> groups)
    {
        if (!pages.TryGetValue(CharacterPage.Skills, out var kept) || kept.Content is not SkillsModel shown) return new SkillsModel(groups);
        shown.Update(groups);
        return shown;
    }

    /// <summary>유니온은 맨 아래에 있어, 받은 뒤에도 보던 자리가 남게 보이던 화면의 내용만 바꾼다.</summary>
    private LoadoutModel ShowLoadout()
    {
        var shown = pages.TryGetValue(CharacterPage.Loadout, out var kept) && kept.Content is LoadoutModel model ? model : new LoadoutModel(Loadout, UnionCheck, FetchUnionCommand, access.AskKeyCommand);
        shown.Update(Loadout, UnionCheck, isFetchingUnion, needsKey: access.KeyState == KeyState.Missing);
        return shown;
    }

    public string Subtitle => IsRefreshing ? Refreshing : FetchedText(ShownFetchedAt);

    public string RefreshText => IsRefreshing ? Refreshing : "새로고침";

    private const string Refreshing = "불러오는 중";

    private static string FetchedText(DateTimeOffset? fetchedAt) => fetchedAt is { } at ? $"{at.ToLocalTime():M월 d일 HH:mm} 조회" : "";

    /// <summary>보고 있는 탭의 자료를 받은 시각. 여럿이면 가장 오래된 것이고, 지난 기록을 보는 화면에는 없다.</summary>
    private DateTimeOffset? ShownFetchedAt => ActivePage switch
    {
        CharacterPage.Overview or CharacterPage.Equipment when Day is not null => null,
        CharacterPage.Overview => Oldest(Basic?.FetchedAt, Stat?.FetchedAt),
        CharacterPage.Equipment => Equipment?.FetchedAt,
        CharacterPage.Skills => skillsFetchedAt.Oldest,
        CharacterPage.Symbols => Symbols?.FetchedAt,
        CharacterPage.Hexa => Oldest(HexaMatrix?.FetchedAt, HexaStat?.FetchedAt),
        CharacterPage.Loadout => Oldest(HyperStat?.FetchedAt, Ability?.FetchedAt, SetEffect?.FetchedAt),
        CharacterPage.Expiration => Oldest(Equipment?.FetchedAt, Pets?.FetchedAt, Cash?.FetchedAt),
        CharacterPage.Scheduler when IsCutOnly => Oldest(Basic?.FetchedAt, Stat?.FetchedAt),
        CharacterPage.Scheduler => ShownScheduler?.FetchedAt,
        _ => null,
    };

    private static DateTimeOffset? Oldest(params IEnumerable<DateTimeOffset?> times) => times.Min();

    private Guide EmptyGuide => IsRefreshing ? new Guide(EmptyText) : Missing(EmptyText);

    /// <summary>아직 받지 못한 자료의 안내. 받지 못했고 저장된 값도 하나도 없으면 다시 받는 버튼을 보인다.</summary>
    private Guide Missing(string text) => HasNothing && RetryGuide is { } retry ? retry : new Guide(text);

    private bool HasNothing =>
        (Basic, Stat, Equipment) is (null, null, null) && (Skills, Symbols, HexaMatrix, HexaStat) is (null, null, null, null)
        && (HyperStat, Ability, SetEffect) is (null, null, null) && (Pets, Cash, Scheduler) is (null, null, null);

    private string EmptyText => (ActivePage, Day) switch
    {
        (CharacterPage.Overview or CharacterPage.Equipment, not null) => "이날의 값은 서버가 비워 보냈습니다",
        _ => IsRefreshing ? "정보를 불러오는 중" : "아직 불러온 정보가 없습니다",
    };

    private bool CanRefresh => !IsRefreshing && ClientOf(ActivePage) is not null;

    public async Task OpenAsync()
    {
        await Capture(() => ReadTogether([.. SavedReads, .. RestReads.Select(Leniently)]));
        // 이름과 성장 기록의 시작일은 어느 탭에서나 쓰므로 그사이 다른 탭으로 옮겨 갔어도 받는다.
        var data = DataOf(CharacterPage.Overview);
        if (data.IsMissing()) await FetchAsync(CharacterPage.Overview, data, isWanted: () => true);
    }

    /// <summary>뒤에서 갱신된 값을 다시 읽는다. 사용자가 부른 일이 아니라 실패해도 알리지 않는다.</summary>
    public async Task ReloadAsync()
    {
        try
        {
            await ReadEach(() => ReadTogether([.. SavedReads, .. RestReads]), ReadSkills);
        }
        catch (Exception)
        {
            // 읽지 못한 것은 보이던 값을 그대로 둔다.
        }
    }

    /// <summary>탭을 누르면 그 안에서 마지막에 본 화면을 연다.</summary>
    /// <param name="main">그 탭을 대표하는 화면.</param>
    [RelayCommand]
    private Task SelectTab(CharacterPage main) => SelectPageCommand.ExecuteAsync(viewed.GetValueOrDefault(main, main));

    [RelayCommand]
    private async Task SelectPage(CharacterPage page)
    {
        if (ActivePage == page) return;
        if (page != CharacterPage.Scheduler) StopSeeking();
        Notice = null;
        Recount(DateTimeOffset.UtcNow);
        if (page is CharacterPage.Growth or CharacterPage.History && access.Client is null) await CountRecordsAsync();
        ActivePage = page;
        BuildPageTabs();
        switch (page)
        {
            case CharacterPage.Overview or CharacterPage.Equipment when Day is { IsComplete: false } day && dayRevision != store.RecordRevision(ocid):
                // 기록 탭에서 그날을 마저 받았을 수 있다.
                await ShowDayAsync(day.Date);
                break;
            case CharacterPage.Overview:
            case CharacterPage.Equipment when Day is not null:
            case CharacterPage.Growth or CharacterPage.History when LockedGuide is not null:
                break;
            case CharacterPage.Growth:
                if (EnsureGrowthModel() is { } growth)
                {
                    await growth.LoadAsync();
                    TellReadError(page, growth.Error);
                }
                break;
            case CharacterPage.History:
                var history = EnsureHistoryModel();
                await history.LoadAsync();
                TellReadError(page, history.Error);
                break;
            default:
                var data = DataOf(page, isAutomatic: true);
                await Capture(data.Read);
                if (data.IsMissing()) await FetchAsync(page, data, isWanted: () => ActivePage == page);
                else await RefreshOldScheduleAsync();
                // 받아 보니 비었고 보스컷도 보이지 못하면 그만둔다. 나중에 보스가 온 때에 화면을 끌어 내리지 않는다.
                if (ShownScheduler?.Value.IsEmpty == true && BossCut() is null) isToBosses = false;
                break;
        }
    }

    /// <summary>성장과 기록을 읽지 못한 까닭도 다른 탭처럼 위의 알림 한 곳에 적는다. 읽었으면 지운다.</summary>
    private void TellReadError(CharacterPage page, string? error)
    {
        if (ActivePage != page) return;
        if (error is not null) Notice = error;
        else if (readError is not null && Notice == readError) Notice = null;
        readError = error;
    }

    /// <summary>세지 못했으면 있는 것으로 보고 그 탭이 알리게 한다.</summary>
    private async Task CountRecordsAsync()
    {
        try
        {
            hasRecords = (await store.HistoryAsync(ocid, GameDate.FirstRecorded)).Count > 0;
        }
        catch (Exception)
        {
            hasRecords = true;
        }
    }

    /// <summary>키를 읽었거나 넣거나 지웠다. 받을 수 있는 것과 잠긴 탭이 달라진다.</summary>
    public void ShowAccess()
    {
        RefreshCommand.NotifyCanExecuteChanged();
        FetchUnionCommand.NotifyCanExecuteChanged();
        FetchRestCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(PageContent));
    }

    /// <summary>일정을 보스부터 보이게 연다.</summary>
    /// <param name="boss">개요의 다음 목표 보스. 그 칸으로 바로 간다. 주간 보스에서 열면 null.</param>
    [RelayCommand]
    private Task ShowBosses(Boss? boss)
    {
        (isToBosses, soughtBoss) = (true, boss);
        foreach (var place in Scrolled.Keys.Where(place => place.Page == CharacterPage.Scheduler).ToList()) Scrolled.Remove(place);
        // 벌써 일정으로 열려 있거나 받은 것이 그대로면 있던 화면을 그대로 돌려줘 내려가지 않는다.
        if (pages.ContainsKey(CharacterPage.Scheduler)) RenewScheduler();
        return SelectPageCommand.ExecuteAsync(CharacterPage.Scheduler);
    }

    /// <summary>일정 탭을 떠나면 보스를 보러 온 것을 잊고, 이번만 푼 거르기를 되돌린다.</summary>
    private void StopSeeking()
    {
        isToBosses = false;
        if (pages.TryGetValue(CharacterPage.Scheduler, out var kept)) (kept.Content as SchedulerModel)?.StopSeeking();
    }

    /// <summary>날이 바뀌었거나 만료 시각이 지났으면 만료까지 남은 날과 탭의 배지를, 보고 있는 기록의 빠진 날을 다시 센다. 넥슨은 부르지 않는다.</summary>
    public void Recount(DateTimeOffset now)
    {
        // 조회할 수 있는 날은 자정이 아니라 02:00 에 늘어난다. 달라진 것이 없으면 읽지 않는다.
        if (ActivePage == CharacterPage.History) _ = historyModel?.LoadAsync(now);
        if (CountKey(now) == CountKey(countedAt)) return;
        countedAt = now;
        BuildPageTabs();
        OnPropertyChanged(nameof(PageContent));
    }

    /// <summary>
    /// 일정은 게임을 하는 동안 바뀐다. 일정 탭을 열거나 보고 있던 창으로 돌아왔을 때, 받은 지 15분이 지났으면 다시 받는다.
    /// 오늘 받은 것이 있으면 일정 한 건만 부른다.
    /// </summary>
    public async Task RefreshOldScheduleAsync()
    {
        if (ActivePage != CharacterPage.Scheduler || IsManual || access.Client is null) return;
        var now = DateTimeOffset.UtcNow;
        var data = DataOf(CharacterPage.Scheduler, isAutomatic: true);
        if (TodayScheduler is { } today)
        {
            // 앞선 시계로 적은 때도 시계를 바로잡은 뒤에 막지 않게 양쪽으로 잰다.
            if ((now - today.FetchedAt).Duration() < SnapshotLoader.UpdateInterval) return;
            data = data with { Refresh = Tried(loader => loader.RefreshStaleSchedulerAsync(ocid, cancellation: closed, keepsContent: true)) };
        }
        // 자정에 새로 시작하므로 어제 불러 본 것은 세지 않는다.
        if ((now - scheduleTriedAt).Duration() < SnapshotLoader.UpdateInterval && GameDate.Containing(scheduleTriedAt) == GameDate.Containing(now)) return;
        await FetchAsync(CharacterPage.Scheduler, data, isWanted: () => ActivePage == CharacterPage.Scheduler);
    }

    /// <summary>차례를 기다리다 다른 탭으로 가면 부르지 않으므로, 정말 부를 때 적는다.</summary>
    private Func<SnapshotLoader, Task<bool>> Tried(Func<SnapshotLoader, Task<bool>> refresh) => loader =>
    {
        scheduleTriedAt = DateTimeOffset.UtcNow;
        return refresh(loader);
    };

    /// <summary>오늘 받은 것이 없을 때 저절로 받는다.</summary>
    private Task<bool> RefreshScheduleAsync(SnapshotLoader loader) => KeepWeekAsync(keepsContent => loader.RefreshStaleBossCutAsync(ocid, cancellation: closed, keepsContent: keepsContent));

    /// <summary>일정이 비어 와도 이번 주에 받아 둔 것은 지우지 않는다.</summary>
    private async Task<bool> KeepWeekAsync(Func<bool, Task<bool>> refresh)
    {
        var at = DateTimeOffset.UtcNow;
        var fetched = await refresh(Scheduler is { } saved && WeeklyBossStatus.IsThisWeek(saved.FetchedAt, at));
        if (await store.LatestAsync(CharacterResource.Scheduler, ocid) is { } kept && GameDate.Containing(kept.FetchedAt) < GameDate.Containing(at)) emptyScheduleAt = at;
        return fetched;
    }

    [RelayCommand(CanExecute = nameof(CanRefresh))]
    private Task RefreshAsync() => FetchAsync(ActivePage, DataOf(ActivePage));

    private bool CanFetchUnion => !IsRefreshing && access.Client is not null;

    /// <summary>세팅 탭의 버튼. 새로고침이나 하루 한 번 갱신은 유니온을 부르지 않는다.</summary>
    [RelayCommand(CanExecute = nameof(CanFetchUnion))]
    private async Task FetchUnionAsync()
    {
        isFetchingUnion = true;
        var mine = fetching;
        try
        {
            await FetchAsync(new PageData(() => ReadTogether(UnionReads), () => true, loader => loader.RefreshStaleUnionAsync(ocid, cancellation: closed)), () => access.Client);
        }
        finally
        {
            if (mine == fetching)
            {
                isFetchingUnion = false;
                IsRefreshing = fetching.Count > 0;
                OnPropertyChanged(nameof(PageContent));
            }
        }
    }

    private bool CanFetchRest => !IsRefreshing && access.Client is not null;

    /// <summary>점검에서 빠진 자료만 받는다. 받지 못한 것이 있으면 이름과 까닭을 적는다. 글은 웹과 같다.</summary>
    [RelayCommand(CanExecute = nameof(CanFetchRest))]
    private async Task FetchRestAsync()
    {
        ShowFetchingRest(true);
        var mine = fetching;
        IReadOnlyList<(string Name, Exception Error)> failures = [];
        await FetchAsync(new PageData(() => ReadTogether([SymbolsRead, .. HexaReads, SchedulerRead, .. ExpirationReads]), () => true, async loader =>
        {
            failures = await SnapshotLoader.RefreshNamedAsync([.. MissingNames.Select(name => (name, (Func<Task>)(() => RefreshNamedAsync(loader, name))))]);
            return true;
        }), () => access.Client);
        if (mine != fetching) return;
        ShowFetchingRest(false);
        IsRefreshing = fetching.Count > 0;
        if (failures.Count > 0 && !closed.IsCancellationRequested) Notice = DiagnosticItem.FailureText(failures.Select(failure => (failure.Name, ErrorMessage.For(failure.Error))));
    }

    /// <param name="name">점검에 적는 이름(<see cref="DiagnosticItem.Missing"/>).</param>
    private Task RefreshNamedAsync(SnapshotLoader loader, string name) => name switch
    {
        "장비" => loader.RefreshIfStaleAsync(CharacterResource.ItemEquipment, ocid, cancellation: closed),
        "펫" => loader.RefreshIfStaleAsync(CharacterResource.PetEquipment, ocid, cancellation: closed),
        "캐시" => loader.RefreshIfStaleAsync(CharacterResource.CashItemEquipment, ocid, cancellation: closed),
        "심볼" => loader.RefreshIfStaleAsync(CharacterResource.SymbolEquipment, ocid, cancellation: closed),
        "HEXA" => loader.RefreshIfStaleAsync(CharacterResource.HexaMatrix, ocid, cancellation: closed),
        "오늘 일정" => Tried(loader => KeepWeekAsync(keepsContent => loader.RefreshStaleSchedulerAsync(ocid, cancellation: closed, keepsContent: keepsContent)))(loader),
        _ => throw new ArgumentOutOfRangeException(nameof(name), name, null),
    };

    /// <summary>개요를 새로 만들지 않고 버튼의 글만 바꾼다.</summary>
    private void ShowFetchingRest(bool value)
    {
        isFetchingRest = value;
        if (pages.TryGetValue(CharacterPage.Overview, out var kept) && kept.Content is OverviewModel { Rest: { } rest }) rest.IsFetching = value;
    }

    /// <summary>탭 하나가 쓰는 자료를 읽고, 모자란지 보고, 받는 방법.</summary>
    private sealed record PageData(Func<Task> Read, Func<bool> IsMissing, Func<SnapshotLoader, Task<bool>> Refresh);

    /// <param name="isAutomatic">사용자가 누른 새로고침이 아니다.</param>
    private PageData DataOf(CharacterPage page, bool isAutomatic = false) => page switch
    {
        CharacterPage.Skills => new(ReadSkills, () => Skills is null || !hasAllSkills, loader => loader.RefreshStaleSkillsAsync(ocid, received: SkillsReceived(), cancellation: closed)),
        CharacterPage.Symbols => new(ReadSymbols, () => Symbols is null, loader => loader.RefreshStaleSymbolsAsync(ocid, cancellation: closed)),
        CharacterPage.Hexa => new(ReadHexa, () => HexaMatrix is null || HexaStat is null, loader => loader.RefreshStaleHexaAsync(ocid, cancellation: closed)),
        CharacterPage.Loadout => new(ReadLoadout, () => !Loadout.IsComplete, loader => loader.RefreshStaleLoadoutAsync(ocid, cancellation: closed)),
        CharacterPage.Expiration => new(ReadExpiration, () => Equipment is null || Pets is null || Cash is null, loader => loader.RefreshStaleExpirationAsync(ocid, cancellation: closed)),
        CharacterPage.Scheduler when IsCutOnly => new(ReadSchedulerPage, () => Basic is null || Stat is null, loader => loader.RefreshStaleAsync(ocid, cancellation: closed)),
        CharacterPage.Scheduler => new(ReadSchedulerPage, () => TodayScheduler is null, Tried(isAutomatic ? RefreshScheduleAsync : loader => loader.RefreshStaleBossCutAsync(ocid, cancellation: closed))),
        _ => new(ReadSaved, () => Basic is null || Stat is null || Equipment is null, loader => loader.RefreshStaleAsync(ocid, cancellation: closed)),
    };

    /// <summary>처음 받을 때는 온 차수부터 보인다. 이미 다 있는 것을 새로고침할 때는 끝난 뒤에 한 번만 바꾼다.</summary>
    private Func<Task>? SkillsReceived()
    {
        if (hasAllSkills) return null;
        // 받는 일은 화면 밖 스레드에서 이어지므로 보이던 스레드로 돌아와 읽는다.
        var scheduler = SynchronizationContext.Current is null ? TaskScheduler.Default : TaskScheduler.FromCurrentSynchronizationContext();
        return () => Task.Factory.StartNew(Show, CancellationToken.None, TaskCreationOptions.None, scheduler).Unwrap();

        async Task Show()
        {
            if (closed.IsCancellationRequested) return;
            try
            {
                await ReadSkills();
            }
            catch (Exception)
            {
                // 읽지 못한 차수는 다 받은 뒤에 다시 읽으며 알린다.
            }
        }
    }

    /// <summary>앞의 받기가 끝나기를 기다렸다가 받는다. 도중에 실패해도 그때까지 받은 것은 보인다.</summary>
    /// <param name="isWanted">저절로 받을 때, 차례가 왔을 때 아직 필요한지. 사용자가 누른 새로고침이면 null.</param>
    private async Task FetchAsync(CharacterPage page, PageData data, Func<bool>? isWanted = null)
    {
        // 같은 자료를 기다리거나 받는 중이면 그것이 끝나며 보여 준다.
        var mine = fetching;
        if (ClientOf(page) is null || !mine.Add(page)) return;
        await FetchAsync(data, () => ClientOf(page), isWanted);
        mine.Remove(page);
        if (mine == fetching) IsRefreshing = fetching.Count > 0 || isFetchingUnion || isFetchingRest;
    }

    /// <param name="clientOf">차례가 왔을 때 부를 것. 그사이 키를 지웠을 수 있다.</param>
    private async Task FetchAsync(PageData data, Func<OpenApiClient?> clientOf, Func<bool>? isWanted = null)
    {
        IsRefreshing = true;
        var (turn, closed) = (this.turn, this.closed);
        await Capture(async () =>
        {
            await turn.WaitAsync(closed);
            try
            {
                if (isWanted?.Invoke() == false || clientOf() is not { } client) return;
                var fetched = false;
                try
                {
                    fetched = await data.Refresh(new SnapshotLoader(client, store));
                }
                finally
                {
                    if (!closed.IsCancellationRequested) await data.Read();
                }
                // 저절로 받을 때는 앞의 받기가 이미 채웠을 수 있다. 사용자가 누른 것이 아니니 알리지 않는다.
                if (!fetched && isWanted is null) _ = ShowBriefly($"{RecentText.For(client)} 서버 값도 평균 15분마다 바뀝니다.");
            }
            finally
            {
                turn.Release();
            }
        });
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
            dayRevision = store.RecordRevision(ocid);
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

    /// <summary>다른 캐릭터로 옮겨 간다. 받던 것을 끊고 소식도 듣지 않는다. 받아 둔 것과 고른 것은 <see cref="Return"/> 할 때까지 남긴다.</summary>
    public void Leave()
    {
        // 우리가 끊은 일정은 불러 본 것으로 치지 않는다. 그러지 않으면 돌아와도 15분 동안 옛 일정이 남는다.
        if (isFetchingRest || fetching.Contains(CharacterPage.Scheduler)) scheduleTriedAt = default;
        Dispose();
        StopSeeking();
        Day = null;
    }

    /// <summary>떠났던 캐릭터로 돌아온다. 개요로 돌려 두므로 보일 탭은 부른 쪽이 고르고, 그사이 바뀐 것은 OpenAsync 가 읽는다.</summary>
    /// <returns>떠날 때 보던 탭.</returns>
    public CharacterPage Return()
    {
        closing = new();
        closed = closing.Token;
        (turn, fetching, isFetchingUnion) = (new(1, 1), [], false);
        ShowFetchingRest(false);
        IsRefreshing = false;
        (Notice, RetryGuide, readError) = (null, null, null);
        growthModel?.Resume();
        historyModel?.Resume();
        var page = ActivePage;
        ActivePage = CharacterPage.Overview;
        BuildPageTabs();
        // 고른 물약과 필터는 다른 화면에서도 바뀐다.
        if (pages.ContainsKey(CharacterPage.Scheduler)) RenewScheduler();
        return page;
    }

    private async Task<DayValues> LoadDayValues(GameDate date)
    {
        // 덜 받은 날은 그사이 마저 받았을 수 있어 다시 읽는다.
        if (readyDays.TryGetValue(date, out var ready) && ready.IsComplete) return ready;
        return new DayValues(
            date,
            await store.RecordIfCompleteAsync(CharacterResource.Basic, ocid, date),
            await store.RecordIfCompleteAsync(CharacterResource.Stat, ocid, date),
            await store.RecordIfCompleteAsync(CharacterResource.ItemEquipment, ocid, date));
    }

    private Task ReadSaved() => ReadTogether(SavedReads);

    private Task ReadSymbols() => ReadTogether(Leniently(SymbolDailyRead), SymbolsRead);

    private Task ReadHexa() => ReadTogether(HexaReads);

    private Task ReadLoadout() => ReadTogether(LoadoutReads);

    private Task ReadExpiration() => ReadTogether(ExpirationReads);

    /// <summary>어빌리티는 보스컷에 한 줄 적는 데만, 장비는 물약에 쓰는 공격력% 에만 쓰므로 받아 둔 것만 읽는다. 장비는 없어도 셈하므로 읽지 못해도 알리지 않는다.</summary>
    private Task ReadSchedulerPage() => ReadTogether(SchedulerRead, AbilityRead, BasicRead, StatRead, Leniently(EquipmentRead));

    private SavedRead BasicRead => Read(CharacterResource.Basic, value => Basic = value);
    private SavedRead StatRead => Read(CharacterResource.Stat, value => Stat = value);
    private SavedRead EquipmentRead => Read(CharacterResource.ItemEquipment, value => Equipment = value);
    private SavedRead DummyRead => saved =>
    {
        var value = saved.Dummy();
        return () => Dummy = value;
    };
    private SavedRead SymbolDailyRead => saved =>
    {
        var value = saved.SymbolDaily();
        return () => symbolDaily ??= value;
    };
    private SavedRead SymbolsRead => Read(CharacterResource.SymbolEquipment, value => Symbols = value);
    private SavedRead AbilityRead => Read(CharacterResource.Ability, value => Ability = value);
    /// <summary>닉네임으로 추가한 캐릭터는 전에 받아 둔 것이 있어도 보이지 않는다. 읽는 사이에 계정의 캐릭터로 밝혀지기도 하므로 보일 때 가린다.</summary>
    private SavedRead SchedulerRead
    {
        get
        {
            var read = Read(CharacterResource.Scheduler, value => Scheduler = IsManual ? null : value);
            return IsManual ? Leniently(read) : read;
        }
    }
    /// <summary>허수딜은 없어도 실전 예상 DPS 가 나오므로 읽지 못해도 알리지 않는다.</summary>
    private SavedRead[] SavedReads => [BasicRead, StatRead, EquipmentRead, Leniently(DummyRead)];
    private SavedRead[] HexaReads => [Read(CharacterResource.HexaMatrix, value => HexaMatrix = value), Read(CharacterResource.HexaMatrixStat, value => HexaStat = value)];
    private SavedRead[] LoadoutReads => [Read(CharacterResource.HyperStat, value => HyperStat = value), AbilityRead, Read(CharacterResource.SetEffect, value => SetEffect = value)];
    private SavedRead[] UnionReads =>
    [
        Read(CharacterResource.Union, value => Union = value), Read(CharacterResource.UnionRaider, value => UnionRaider = value),
        Read(CharacterResource.UnionArtifact, value => UnionArtifact = value), Read(CharacterResource.UnionChampion, value => UnionChampion = value),
    ];
    private SavedRead[] ExpirationReads => [EquipmentRead, Read(CharacterResource.PetEquipment, value => Pets = value), Read(CharacterResource.CashItemEquipment, value => Cash = value)];

    /// <summary>개요에 곁들이는 자료와 나머지 탭의 자료.</summary>
    private SavedRead[] RestReads => [SymbolDailyRead, SymbolsRead, .. HexaReads, .. LoadoutReads, .. UnionReads, SchedulerRead, .. ExpirationReads];

    /// <summary>저장된 값 하나를 읽고, 그것을 보이는 일을 돌려준다. 읽기는 화면 밖 스레드에서, 보이기는 화면 스레드에서 한다.</summary>
    private delegate Action SavedRead(SnapshotStore.LatestReader saved);

    private static SavedRead Read<T>(CharacterResource<T> resource, Action<LatestSnapshot<T>?> show) => saved =>
    {
        var value = saved.Latest(resource);
        return () => show(value);
    };

    /// <summary>읽지 못해도 알리지 않는다.</summary>
    private static SavedRead Leniently(SavedRead read) => saved =>
    {
        try
        {
            return read(saved);
        }
        catch (Exception)
        {
            return () => { };
        }
    };

    /// <summary>여럿을 읽은 뒤 한 번에 보인다. 하나씩 보이면 그때마다 보던 화면을 새로 만든다. 하나를 읽지 못해도 나머지는 보이고, 끝에 그 오류를 던진다.</summary>
    private async Task ReadTogether(params IReadOnlyList<SavedRead> reads)
    {
        ExceptionDispatchInfo? failure = null;
        var shows = await store.ReadLatestAsync(ocid, saved =>
        {
            var shows = new List<Action>();
            foreach (var read in reads)
            {
                try
                {
                    shows.Add(read(saved));
                }
                catch (Exception error)
                {
                    failure ??= ExceptionDispatchInfo.Capture(error);
                }
            }
            return shows;
        });
        List<string?> changes = heldChanges = [];
        try
        {
            foreach (var show in shows) show();
        }
        finally
        {
            heldChanges = null;
        }
        foreach (var name in changes.Distinct()) OnPropertyChanged(name);
        failure?.Throw();
    }

    /// <summary>여러 값을 바꾸는 동안에는 달라진 이름을 모아 두었다가 다 바꾼 뒤에 하나씩만 알린다.</summary>
    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        if (heldChanges is null) base.OnPropertyChanged(e);
        else heldChanges.Add(e.PropertyName);
    }

    /// <summary>일정이나 스탯을 새로 받아도 보던 자리가 남게, 보이던 화면이 있으면 내용만 바꾼다.</summary>
    private SchedulerModel ShowScheduler(CharacterScheduler scheduler)
    {
        if (!pages.TryGetValue(CharacterPage.Scheduler, out var kept) || kept.Content is not SchedulerModel shown || shown.IsCutOnly != IsCutOnly)
        {
            var opened = new SchedulerModel(scheduler, BossCut(), Settings, Ability?.Value.HuntingText, IsCutOnly);
            if (isToBosses) opened.Seek(soughtBoss);
            isToBosses = false;
            return opened;
        }
        shown.Update(scheduler, BossCut(), Ability?.Value.HuntingText);
        if (isToBosses) shown.Seek(soughtBoss);
        isToBosses = false;
        return shown;
    }

    /// <summary>받은 것이 그대로여도 일정 탭의 내용을 다시 맞춘다. 펼친 것은 남는다.</summary>
    private void RenewScheduler()
    {
        pages[CharacterPage.Scheduler] = (new object(), pages[CharacterPage.Scheduler].Content);
        OnPropertyChanged(nameof(PageContent));
    }

    /// <summary>지난 날짜를 골랐어도 일정은 오늘 것이라 최신 스탯으로 견준다.</summary>
    private BossCutModel? BossCut() =>
        CombatState.From(Basic?.Value, Stat?.Value, Equipment?.Value) is { } state ? new BossCutModel(BossTable.Current, state, Basic!.Value.Job, Stat!.FetchedAt.ToLocalTime(), GameDate.Containing(DateTimeOffset.UtcNow)) : null;

    private async Task ReadSkills()
    {
        var groups = new List<(string Title, IReadOnlyList<Skill> Skills)>();
        var times = new List<DateTimeOffset?>();
        void Add(string title, DateTimeOffset fetchedAt, IReadOnlyList<Skill> skills)
        {
            times.Add(fetchedAt);
            if (skills.Count > 0) groups.Add((title, skills));
        }
        try
        {
            await ReadEach(
            [
                .. SnapshotLoader.AllSkillGradeKeys.Select(grade => (Func<Task>)(async () =>
                {
                    if (await store.LatestAsync(CharacterResource.Skills(grade), ocid) is not { } saved) return;
                    Add(SkillTitles.Of(grade), saved.FetchedAt, [.. saved.Value.Skills.Where(skill => skill.Level > 0)]);
                })),
                async () =>
                {
                    if (await store.LatestAsync(CharacterResource.LinkSkills, ocid) is not { } saved) return;
                    Add(SkillTitles.Link, saved.FetchedAt, [.. new[] { saved.Value.Own }.OfType<Skill>(), .. saved.Value.Received]);
                },
            ]);
        }
        finally
        {
            // 읽지 못한 차수가 있어도 나머지는 보인다.
            hasAllSkills = times.Count == SnapshotLoader.AllSkillGradeKeys.Count + 1;
            skillsFetchedAt = (times.Min(), times.Max());
            Skills = groups.Count == 0 && !hasAllSkills ? null : groups;
        }
    }

    /// <summary>하나를 읽지 못해도 나머지를 마저 읽고, 끝에 그 오류를 던진다.</summary>
    private static async Task ReadEach(params IReadOnlyList<Func<Task>> reads)
    {
        ExceptionDispatchInfo? failure = null;
        foreach (var read in reads)
        {
            try
            {
                await read();
            }
            catch (Exception error)
            {
                failure ??= ExceptionDispatchInfo.Capture(error);
            }
        }
        failure?.Throw();
    }

    partial void OnEquipmentChanged(LatestSnapshot<ItemEquipment>? value) => CollectExpiration();

    partial void OnPetsChanged(LatestSnapshot<PetEquipment>? value) => CollectExpiration();

    partial void OnCashChanged(LatestSnapshot<CashItemEquipment>? value) => CollectExpiration();

    /// <summary>만료 목록과 탭의 배지는 장비·펫·캐시 중 무엇이 바뀌어도 함께 바뀐다.</summary>
    private void CollectExpiration()
    {
        countedAt = DateTimeOffset.UtcNow;
        ExpirationItems = Equipment is null && Pets is null && Cash is null
            ? null
            : ExpirationItem.Collect(Equipment?.Value, Pets?.Value, Cash?.Value);
        BuildPageTabs();
    }

    /// <summary>일정 탭을 보는 동안 계정을 불러와 그 계정의 캐릭터로 밝혀졌으면 이제 받는다.</summary>
    partial void OnIsManualChanged(bool value)
    {
        if (!value) _ = RefreshOldScheduleAsync();
    }

    partial void OnBasicChanged(LatestSnapshot<CharacterBasic>? oldValue, LatestSnapshot<CharacterBasic>? newValue)
    {
        // 기본 정보가 없어 열지 못한 성장 탭을 보고 있었으면 이제 연다.
        if (oldValue is null && ActivePage == CharacterPage.Growth && EnsureGrowthModel() is { } growth) _ = growth.LoadAsync();
    }

    private GrowthModel? EnsureGrowthModel()
    {
        if (growthModel is not null) return growthModel;
        if (Basic?.Value is not { } basic) return null;
        growthModel = new GrowthModel(ocid, basic.CreatedOn, store, backfill, access) { OpenDay = date => _ = ShowDayAndSwitchAsync(date) };
        growthModel.PropertyChanged += (_, change) =>
        {
            if (change.PropertyName == nameof(GrowthModel.Error)) TellReadError(CharacterPage.Growth, growthModel.Error);
        };
        return growthModel;
    }

    private HistoryModel EnsureHistoryModel()
    {
        if (historyModel is not null) return historyModel;
        historyModel = new HistoryModel(ocid, store, backfill, date =>
        {
            _ = ShowDayAndSwitchAsync(date);
        }) { OpenGrowthCommand = OpenUnfilledCommand };
        historyModel.PropertyChanged += (_, change) =>
        {
            if (change.PropertyName == nameof(HistoryModel.Error)) TellReadError(CharacterPage.History, historyModel.Error);
        };
        return historyModel;
    }

    /// <summary>추이를 채울 것이 있는 기간으로 연다. 넥슨은 부르지 않는다.</summary>
    [RelayCommand]
    private async Task OpenUnfilled()
    {
        foreach (var place in Scrolled.Keys.Where(place => place.Page == CharacterPage.Growth).ToList()) Scrolled.Remove(place);
        await SelectPageCommand.ExecuteAsync(CharacterPage.Growth);
        if (ActivePage == CharacterPage.Growth && growthModel is { } growth) await growth.ShowUnfilledAsync();
    }

    private async Task ShowDayAndSwitchAsync(GameDate date)
    {
        await ShowDayAsync(date);
        ActivePage = CharacterPage.Overview;
        BuildPageTabs();
    }

    private void BuildPageTabs()
    {
        var urgent = ExpirationItems is { } items ? ExpirationSummary.From(items, countedAt).UrgentCount : 0;
        var active = CharacterTabs.Of(NameOf(ActivePage));
        List<CharacterPageTab> tabs = [.. CharacterTabs.All.Select(group => new CharacterPageTab(MainOf(group), group.Title, group == active, BadgeOf(group.Pages)))];
        List<CharacterPageTab> choices = active.HasChoices
            ? [.. active.Pages.Select(item => new CharacterPageTab(PageOf(item.Page), item.Title, PageOf(item.Page) == ActivePage, BadgeOf([item])))]
            : [];
        // 그대로인데 새로 놓으면 탭에 있던 초점을 잃는다.
        if (!tabs.SequenceEqual(PageTabs)) PageTabs = tabs;
        if (!choices.SequenceEqual(PageChoices)) PageChoices = choices;

        // 곧 만료하는 것은 만료가 든 탭과 만료에 함께 보인다.
        string BadgeOf(IReadOnlyList<TabPage> pages) => urgent > 0 && pages.Any(item => PageOf(item.Page) == CharacterPage.Expiration) ? urgent.ToString() : "";
    }

    private static CharacterPage PageOf(string name) => Enum.Parse<CharacterPage>(name, ignoreCase: true);

    private static string NameOf(CharacterPage page) => page.ToString().ToLowerInvariant();

    private static CharacterPage MainOf(TabGroup group) => PageOf(group.Main);

    private async Task ShowBriefly(string text)
    {
        Notice = text;
        await Task.Delay(TimeSpan.FromSeconds(5));
        if (Notice == text) Notice = null;
    }

    private async Task Capture(Func<Task> action)
    {
        var closed = this.closed;
        Notice = null;
        RetryGuide = null;
        try
        {
            await action();
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception) when (closed.IsCancellationRequested)
        {
            // 떠난 뒤의 일이라, 그사이 돌아왔어도 알리지 않는다.
        }
        catch (Exception error)
        {
            Notice = ErrorMessage.For(error);
            NoticeAsksKey = error is OpenApiException { SuggestsKey: true };
            RetryGuide = error switch
            {
                OpenApiException { Failure: OpenApiFailure.Network } => Guide.Offline(RefreshCommand),
                // 오래 접속하지 않았거나 없는 캐릭터, 거절된 키는 다시 받아도 같다.
                OpenApiException { Failure: OpenApiFailure.InvalidKey } => null,
                _ when SnapshotLoader.IsLimitedToCharacter(error) => null,
                _ => Guide.Failed("정보를 불러오지 못했습니다", RefreshCommand),
            };
        }
    }
}
