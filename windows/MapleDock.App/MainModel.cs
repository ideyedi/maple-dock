using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MapleDock.App.Auction;
using MapleDock.App.Characters;
using MapleDock.App.Compare;
using MapleDock.App.Dummy;
using MapleDock.App.Enhancement;
using MapleDock.App.Growth;
using MapleDock.App.Listing;
using MapleDock.App.News;
using MapleDock.App.Settings;
using MapleDock.App.Shared;
using MapleDock.App.Update;
using MapleDock.App.WeeklyBoss;
using MapleDock.Core.Bosses;
using MapleDock.Core.Models;
using MapleDock.Core.OpenApi;
using MapleDock.Core.Storage;
using MapleDock.Core.Sync;

namespace MapleDock.App;

/// <summary>사이드바에서 고른 것과 그 내용.</summary>
internal sealed partial class MainModel : ObservableObject
{
    private readonly ApiAccess access;
    private readonly SnapshotStore store;
    private readonly AppSettings settings;
    private readonly AuctionModel auction;
    private readonly BackfillRunner backfill;
    private readonly CompareModel compare;
    private readonly DummyModel dummy;
    private readonly EnhancementModel enhancement;
    private readonly ListingModel listing = new();
    private readonly NewsModel news;
    private readonly WeeklyBossModel weeklyBoss;
    private readonly CharacterPickerModel picker;
    private SidebarItem? selected;
    private bool showsHidden;
    private bool isRebuilding;
    private string? lastOcid;
    /// <summary>보던 캐릭터까지 이만큼 남겨, 돌아오면 보던 탭과 자리, 고른 것을 그대로 보인다.</summary>
    private const int MaxKept = 5;
    /// <summary>떠난 캐릭터. 뒤의 것이 나중에 떠났다.</summary>
    private readonly List<CharacterModel> left = [];
    /// <summary>마지막으로 보던 캐릭터를 일정 탭에서 떠났다. 그사이 고르기나 다른 화면을 거쳐도 남는다.</summary>
    private bool leftOnSchedule;
    /// <summary>하루 한 번 갱신이 실패하면 이만큼 뒤에 다시 해 본다. 하루에 해 보는 횟수도 묶어 호출을 아낀다.</summary>
    private static readonly TimeSpan RefreshRetryGap = TimeSpan.FromHours(1);
    private const int MaxDailyRefreshAttempts = 4;
    /// <summary>이보다 레벨이 낮은 캐릭터는 처음부터 숨긴다.</summary>
    private const int LowLevel = 250;

    // 갱신을 끝낸 날, 그리고 마지막으로 해 본 때와 그날 해 본 횟수.
    private GameDate? refreshedOn;
    private DateTimeOffset attemptedAt;
    private GameDate? attemptedOn;
    private int refreshAttempts;
    private bool isOpened;
    private bool isRefreshingOutdated;
    /// <summary>버튼을 눌러 연, 키를 넣는 화면과 그때 보던 탭.</summary>
    private KeyForm? asking;
    private CharacterPage? askedFrom;
    /// <summary>ocid 가 바뀐 캐릭터를 보고 있었다. 목록을 새로 읽은 뒤에 보던 탭으로 다시 연다.</summary>
    private (string Ocid, CharacterPage Page)? reopening;

    public MainModel(
        ApiAccess access,
        SnapshotStore store,
        CharacterLibrary library,
        AppSettings settings,
        AuctionModel auction,
        UpdateModel update,
        BackfillRunner? backfill = null,
        EnhancementModel? enhancement = null,
        ErrorNotice? errors = null)
    {
        this.access = access;
        this.store = store;
        this.settings = settings;
        this.auction = auction;
        this.backfill = backfill ?? new BackfillRunner(access, store);
        this.enhancement = enhancement ?? new EnhancementModel(access, store, settings);
        news = new NewsModel(access, settings);
        Library = library;
        weeklyBoss = new WeeklyBossModel(access, store, settings) { NoCharacters = NoCharacters };
        dummy = new DummyModel(access, store, settings) { OpenOverview = ShowOverview, Changed = ReloadShown, NoCharacters = NoCharacters };
        // 기본 정보를 받으면 목록의 이름과 레벨도 맞춘다.
        compare = new CompareModel(access, store) { Received = () => _ = Library.ReloadQuietlyAsync(), NoCharacters = NoCharacters, AddAsync = AddComparedAsync, CanAdd = () => !Library.IsLoading };
        picker = new CharacterPickerModel(access, store, library);
        Update = update;
        Errors = errors ?? new ErrorNotice(null);
        // 나란히 열어 두고 껐으면 그대로 다시 연다.
        if (settings.IsAuctionSplit)
        {
            Auction = auction;
            IsAuctionSplit = true;
        }
        Rebuild();
        Library.PropertyChanged += OnLibraryChanged;
        Library.Renamed += OnRenamed;
        access.KeyAsked += AskKey;
        access.Forgetting = store.ClearSymbolDailyAsync;
        access.PropertyChanged += OnAccessChanged;
        AddCommand.PropertyChanged += (_, change) =>
        {
            if (change.PropertyName != nameof(AddCommand.IsRunning)) return;
            OnPropertyChanged(nameof(AddText));
            OnPropertyChanged(nameof(LookupText));
        };
    }

    public CharacterLibrary Library { get; }

    public UpdateModel Update { get; }

    /// <summary>넘긴 오류의 알림. 사이드바 아래의 줄과 설정의 오류 기록 칸이 함께 본다.</summary>
    public ErrorNotice Errors { get; }

    /// <summary>오른쪽에 보일 것. 웹 옥션은 따로 둔다.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsListError), nameof(ShowsWorlds))]
    public partial object? Detail { get; private set; }

    partial void OnDetailChanged(object? oldValue, object? newValue)
    {
        // 설정에 돌아와도 칸이 비어 있어, 알리지 않으면 바뀐 줄 안다.
        if (oldValue is SettingsModel { Key: var key } && key.DropUnchecked()) Library.Error = KeyForm.Dropped;
    }

    /// <summary>목록을 받거나 닉네임으로 찾지 못한 까닭을 사이드바에 적는다. 안내에 적었으면 되풀이하지 않는다. 첫 화면은 닉네임 칸 아래에 적고, 키를 넣는 화면에서는 이미 지난 일이다.</summary>
    public bool ShowsListError => Library.Error is { } error && Detail is not (LookupForm or KeyForm { CanClose: true }) && (Detail as Guide)?.Text != error;

    /// <summary>고른 월드의 캐릭터. 숨긴 캐릭터는 펼쳤을 때만 뒤에 붙는다.</summary>
    public IReadOnlyList<CharacterItem> Items { get; private set; } = [];

    /// <summary>
    /// 사이드바에는 캐릭터 대신 월드를 둔다. 유니온을 키우면 월드마다 마흔 명이 넘어 다 늘어놓으면 찾기 어렵다.
    /// </summary>
    [ObservableProperty]
    public partial IReadOnlyList<WorldItem> Worlds { get; private set; } = [];

    /// <summary>월드는 캐릭터를 바꿀 때만 써서, 고르는 동안에만 도구 아래에 보인다.</summary>
    public bool ShowsWorlds => Detail == picker && HasCharacters;

    /// <summary>캐릭터가 아닌 화면. 월드가 나타나도 자리가 그대로이게 그 위에 둔다.</summary>
    public IReadOnlyList<PageItem> Pages { get; } =
    [
        new(Destination.News, "소식"),
        new(Destination.WeeklyBoss, WeeklyBossText.Title),
        new(Destination.Enhancement, "강화 통계"),
        new(Destination.Compare, CharacterComparison.Title),
        new(Destination.DummyDamage, DummyDamageText.Title),
        new(Destination.Listing, ListingText.Title),
        new(Destination.Auction, "웹 옥션"),
        new(Destination.Settings, "설정"),
    ];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AddCommand))]
    public partial string? NewName { get; set; }

    /// <summary>처음 열 때 만들고, 다른 화면에 다녀와도 거래 중이던 상태가 남도록 계속 둔다.</summary>
    [ObservableProperty]
    public partial AuctionModel? Auction { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSplitActive))]
    public partial bool IsAuctionOpen { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSplitActive))]
    public partial bool IsAuctionSplit { get; private set; }

    public bool IsSplitActive => IsAuctionSplit && !IsAuctionOpen;

    /// <summary>창을 닫을 때의 자리. 창이 읽고 쓴다.</summary>
    public WindowPlacement? Placement
    {
        get => settings.Window;
        set
        {
            if (value is null || value == settings.Window) return;
            settings.Window = value;
            settings.Save();
        }
    }

    public SavedCharacter? ActiveCharacter
    {
        get
        {
            if (selected is CharacterItem item) return item.Character;
            var visible = SortedVisible();
            // 옥션이나 설정을 보는 동안에는 마지막으로 보던 캐릭터를 이어 간다. 고르기가 아니면 숨긴 캐릭터도 이어 간다.
            return (Detail == picker ? visible : Characters).FirstOrDefault(character => character.Ocid == lastOcid)
                ?? visible.FirstOrDefault(character => character.Ocid == settings.MainCharacterOcid)
                ?? visible.FirstOrDefault();
        }
    }

    public string SwitcherName => ActiveCharacter?.Name ?? "캐릭터 선택";

    public string SwitcherSubtitle => ActiveCharacter is { } active
        ? $"{active.World} · Lv.{active.Level}"
        : "";

    public Uri? SwitcherWorldImage => ActiveCharacter is { } active ? MapleImage.World(active.World) : null;

    /// <summary>즐겨찾기인지. 이름 옆에 별을 둔다.</summary>
    public bool SwitcherIsFavorite => ActiveCharacter is { } active && settings.FavoriteOcids.Contains(active.Ocid);

    public bool HasCharacters => Characters.Any(character => !character.IsHidden);

    /// <summary>닉네임으로 추가를 마쳤다.</summary>
    public event Action? Added;

    public SidebarItem? Selected
    {
        get => selected;
        set
        {
            // 목록을 새로 만드는 동안 ListBox 가 비우는 것은 사용자의 선택이 아니다.
            if (isRebuilding || value is null || value == selected) return;
            selected = value;
            if (value is WorldItem world && settings.World != world.Name)
            {
                settings.World = world.Name;
                settings.Save();
            }
            Show(value);
            OnPropertyChanged();
            NotifySwitcher();
        }
    }

    /// <summary>카드로 놓을 월드. 골라 둔 월드의 캐릭터가 모두 없어졌으면 전체다.</summary>
    private WorldItem? World => Worlds.FirstOrDefault(world => world.Name == settings.World) ?? Worlds.FirstOrDefault();

    /// <summary>키 없이 보는 중이면 불러오기는 키를 넣는 화면을 연다.</summary>
    private bool CanSync => !Library.IsLoading && (access.Client is not null || access.IsKeyless);

    /// <summary>불러오는 버튼의 글. 키 없이 보는 중이면 키를 넣는 화면을 여는 버튼이다.</summary>
    public string SyncText => access.IsKeyless ? "내 캐릭터 모두 보기" : "불러오기";

    public string SyncTip => access.IsKeyless ? "내 API 키를 넣으면 계정의 캐릭터를 모두 불러옵니다" : "API 키의 계정에 있는 캐릭터를 불러옵니다";

    /// <summary>불러오기와 추가를 놓는 줄 수.</summary>
    public int ActionRows => access.IsKeyless ? 2 : 1;

    public string AddText => AddCommand.IsRunning ? Finding : "추가";

    /// <summary>첫 화면의 닉네임 칸 옆 버튼.</summary>
    public string LookupText => AddCommand.IsRunning ? Finding : "보기";

    private const string Finding = "찾는 중";

    private bool CanAdd => access.Viewer is not null && !Library.IsLoading && !string.IsNullOrWhiteSpace(NewName);

    /// <param name="at">시험에서 시각을 정해 줄 때만 쓴다.</param>
    public async Task OpenAsync(DateTimeOffset? at = null)
    {
        _ = Update.CheckAutomaticallyAsync();
        await Library.LoadAsync();
        await access.LoadAsync();
        // 키를 읽기 전에 열었으면 이제 보인다.
        if (Detail == enhancement) _ = enhancement.LoadAsync();
        if (Detail == news) _ = news.LoadAsync();
        if (access.KeyState == KeyState.Ready && Library.Characters.Count == 0) await Library.SyncAccountAsync();
        // 키를 넣을 때 다시 찾지 못한 캐릭터가 남았으면 마저 찾는다.
        else await Library.UnsealAsync();
        _ = RebuildSummariesAsync();
        if (selected is null)
        {
            // 즐겨찾기 가운데 마지막에 본 것, 없으면 맨 앞의 즐겨찾기다.
            var favorites = SortedVisible().Select(Row).Where(item => item.IsFavorite).ToList();
            Selected = favorites.FirstOrDefault(item => item.Character.Ocid == settings.MainCharacterOcid)
                ?? favorites.FirstOrDefault()
                ?? Items.FirstOrDefault(item => !item.Character.IsHidden);
        }
        await RefreshOutdatedAsync(at);
    }

    /// <summary>앱이 새로워져 다시 만들 요약이 있으면 뒤에서 만들어 둔다.</summary>
    private async Task RebuildSummariesAsync()
    {
        try
        {
            await store.RebuildSummariesAsync();
        }
        catch (Exception)
        {
            // 남은 것은 성장·기록을 열 때 이어서 하고, 그때도 실패하면 거기서 알린다.
        }
    }

    /// <summary>켜 둔 채 날짜가 바뀌었거나 오늘 갱신을 끝내지 못했으면 다시 한다. 창이 가끔 부른다.</summary>
    public async Task RefreshIfDayChangedAsync(DateTimeOffset? at = null)
    {
        // 날이 바뀌면 부르지 않고도 오늘 것인지, 이번 주 것인지를 다시 본다.
        if (Detail == weeklyBoss) _ = weeklyBoss.LoadAsync();
        var now = at ?? DateTimeOffset.UtcNow;
        Recount(now);
        var today = GameDate.Containing(now);
        // 아직 켜는 중이면 켜는 쪽이 한다.
        if (!isOpened || refreshedOn == today) return;
        // 네트워크가 끊겼거나 점검 중이었으면 한 시간 뒤에, 하루 몇 번까지만 다시 해 본다.
        if (attemptedOn == today && (refreshAttempts >= MaxDailyRefreshAttempts || now - attemptedAt < RefreshRetryGap)) return;
        await RefreshOutdatedAsync(now);
    }

    /// <summary>날이 바뀌면 달라지는 숫자를 받아 둔 것으로 다시 센다. 넥슨은 부르지 않는다.</summary>
    private void Recount(DateTimeOffset now)
    {
        if (Detail is CharacterModel model) model.Recount(now);
        else if (Detail == news) news.Recount(now);
        else if (Detail == enhancement) _ = enhancement.RecountAsync(now);
    }

    /// <summary>보고 있는 캐릭터나 소식, 견주는 둘을 새로 받는다(F5). 받을 수 없는 화면이면 false.</summary>
    public bool RefreshShown()
    {
        var refresh = Detail switch
        {
            CharacterModel model => model.RefreshCommand,
            NewsModel => news.RefreshCommand,
            CompareModel => compare.FetchCommand,
            _ => null,
        };
        if (IsAuctionOpen || refresh is null || !refresh.CanExecute(null)) return false;
        refresh.Execute(null);
        return true;
    }

    /// <summary>창으로 돌아왔을 때 부른다. 일정 탭을 보고 있었으면 게임에서 달라진 것을 받는다. 나머지는 받지 않고 받아 둔 것만 다시 센다.</summary>
    public Task RefreshOldScheduleAsync()
    {
        if (IsAuctionOpen) return Task.CompletedTask;
        Recount(DateTimeOffset.UtcNow);
        return Detail switch
        {
            CharacterModel model => model.RefreshOldScheduleAsync(),
            WeeklyBossModel => weeklyBoss.LoadAsync(),
            _ => Task.CompletedTask,
        };
    }

    /// <summary>저장된 최신 값을 하루에 한 번 뒤에서 다시 받는다. 사용자가 부른 일이 아니라 실패해도 알리지 않는다.</summary>
    private async Task RefreshOutdatedAsync(DateTimeOffset? at = null)
    {
        isOpened = true;
        // 키가 없으면 부를 수 없다. 해 본 것으로 세지 않아, 키를 넣은 뒤의 확인에서 받는다.
        if (isRefreshingOutdated) return;
        var now = at ?? DateTimeOffset.UtcNow;
        var today = GameDate.Containing(now);
        if (access.Client is not { } client)
        {
            if (access.KeyState == KeyState.Missing) await DiscardKeylessAsync(today);
            return;
        }
        refreshAttempts = attemptedOn == today ? refreshAttempts + 1 : 1;
        (attemptedOn, attemptedAt) = (today, now);
        isRefreshingOutdated = true;
        // 받은 소식은 화면 밖 스레드에서 온다. Progress 가 만든 곳인 화면 스레드로 넘긴다.
        var refreshed = new Progress<string>(ReloadShown);
        try
        {
            await new SnapshotLoader(client, store).RefreshOutdatedAsync(refreshed, today);
            refreshedOn = today;
        }
        catch (Exception)
        {
            // 남은 것은 한 시간 뒤의 확인이나 다음에 켤 때 이어진다.
        }
        finally
        {
            isRefreshingOutdated = false;
        }
        // 보고 있지 않은 캐릭터의 레벨도 새로 받은 값으로 맞춘다.
        await Library.ReloadQuietlyAsync();
    }

    /// <summary>키 없이 받은 것은 저절로 갱신하지 않아, 오래 묵으면 지운다.</summary>
    private async Task DiscardKeylessAsync(GameDate today)
    {
        try
        {
            await store.DiscardKeylessAsync(today);
        }
        catch (Exception)
        {
            // 다음에 켤 때 지운다.
        }
    }

    /// <summary>보고 있는 캐릭터의 저장된 값이 뒤에서 바뀌었으면 다시 읽는다.</summary>
    private void ReloadShown(string ocid)
    {
        if (Detail is CharacterModel model && model.Ocid == ocid) _ = model.ReloadAsync();
        else if (Detail == compare) _ = compare.ReloadAsync(ocid);
    }

    [RelayCommand(CanExecute = nameof(CanSync))]
    private Task Sync()
    {
        if (access.Client is not null) return Library.SyncAccountAsync();
        AskKey();
        return Task.CompletedTask;
    }

    /// <summary>키를 넣는 화면을 연다. 닫거나 키를 넣으면 보던 화면으로 돌아간다.</summary>
    private void AskKey()
    {
        // 이미 열려 있으면 쓰던 입력을 둔다.
        if (asking is not null && Detail == asking) return;
        askedFrom = (Detail as CharacterModel)?.ActivePage;
        asking = new KeyForm(access) { CloseCommand = CloseKeyCommand };
        Close();
    }

    [RelayCommand]
    private void CloseKey()
    {
        var page = askedFrom;
        (asking, askedFrom) = (null, null);
        if (selected is null)
        {
            Detail = EmptyGuide();
            return;
        }
        Show(selected);
        if (page is { } asked) ReturnTo(asked);
    }

    private void ReturnTo(CharacterPage page)
    {
        if (Detail is CharacterModel model) _ = model.SelectPageCommand.ExecuteAsync(page);
    }

    /// <summary>키 없이 추가한 캐릭터를 내 키로 다시 찾았다. ocid 로 적어 둔 설정과 보던 캐릭터를 옮긴다.</summary>
    private void OnRenamed(IReadOnlyDictionary<string, string> renamed)
    {
        foreach (var (from, to) in renamed)
        {
            foreach (var picks in new[] { settings.FavoriteOcids, settings.ShownOcids, settings.WeeklyBossPicks }) if (picks.Remove(from)) picks.Add(to);
            if (settings.MainCharacterOcid == from) settings.MainCharacterOcid = to;
            if (lastOcid == from) lastOcid = to;
            if (selected is CharacterItem item && item.Character.Ocid == from) selected = item with { Character = item.Character with { Ocid = to } };
            if (Detail is CharacterModel model && model.Ocid == from) reopening = (to, model.ActivePage);
        }
        settings.Save();
    }

    [RelayCommand]
    private void ToggleHidden()
    {
        showsHidden = !showsHidden;
        Rebuild();
    }

    /// <summary>캐릭터 화면 옆에 웹 옥션을 나란히 연다.</summary>
    [RelayCommand]
    private void ToggleAuctionSplit()
    {
        if (IsAuctionOpen)
        {
            // 옥션만 보고 있었으면 보던 캐릭터 옆으로 옮긴다.
            if (ActiveCharacter is not { } active || RowFor(active.Ocid) is not { } row) return;
            IsAuctionSplit = true;
            RememberSplit();
            Selected = row;
            return;
        }
        if (!IsAuctionSplit) Auction = auction;
        IsAuctionSplit = !IsAuctionSplit;
        RememberSplit();
    }

    private void RememberSplit()
    {
        if (settings.IsAuctionSplit == IsAuctionSplit) return;
        settings.IsAuctionSplit = IsAuctionSplit;
        settings.Save();
    }

    /// <summary>사이드바의 오류 알림 줄을 눌렀다. 설정을 열고 오류 기록 칸이 보이게 한다.</summary>
    [RelayCommand]
    private void ShowErrors()
    {
        if (Detail is SettingsModel shown) shown.ShowErrors();
        else Selected = Pages.First(page => page.Destination == Destination.Settings);
    }

    /// <summary>보고 있는 캐릭터의 월드를 펼친다. 사이드바 위의 캐릭터를 누르면 부른다.</summary>
    [RelayCommand]
    private void ShowPicker()
    {
        var world = ActiveCharacter?.World;
        Selected = Worlds.FirstOrDefault(item => item.Name == world) ?? World;
    }

    [RelayCommand]
    private void PickCharacter(string ocid)
    {
        if (RowFor(ocid) is { } row) Selected = row;
        else Show(ocid);
    }

    /// <summary>주간 보스에서 줄을 누르면 그 캐릭터의 일정을 보스부터 보이게 연다.</summary>
    [RelayCommand]
    private void ShowSchedule(string ocid)
    {
        PickCharacter(ocid);
        if (Detail is CharacterModel model) _ = model.ShowBossesCommand.ExecuteAsync(null);
    }

    /// <summary>허수딜 기록에서 개요를 연다. 앞서 일정 탭에서 떠났어도 일정으로 가지 않는다.</summary>
    private void ShowOverview(string ocid)
    {
        leftOnSchedule = false;
        PickCharacter(ocid);
        ReturnTo(CharacterPage.Overview);
    }

    /// <summary>개요의 도움말에서 허수딜 기록을 연다. 보던 캐릭터를 고른 채 열린다.</summary>
    [RelayCommand]
    private void ShowDummy() => Selected = Pages.First(page => page.Destination == Destination.DummyDamage);

    [RelayCommand]
    private void ToggleFavorite(string ocid)
    {
        if (settings.FavoriteOcids.Contains(ocid)) RemoveFavorite(ocid);
        else settings.FavoriteOcids.Add(ocid);
        // 보던 캐릭터에 별을 켰으면 다음에 그것을 연다.
        if (ocid == lastOcid) KeepLast(ocid);
        // 레벨이 낮은 캐릭터가 즐겨찾기에서 빠져도 사라지지 않게 한다.
        settings.ShownOcids.Add(ocid);
        settings.Save();
        Rebuild();
    }

    private void RemoveFavorite(string ocid)
    {
        settings.FavoriteOcids.Remove(ocid);
        if (settings.MainCharacterOcid == ocid) settings.MainCharacterOcid = "";
    }

    /// <summary>즐겨찾기를 보면 다음에 켤 때 그것을 연다.</summary>
    private void KeepLast(string ocid)
    {
        if (settings.MainCharacterOcid == ocid || !settings.FavoriteOcids.Contains(ocid)) return;
        settings.MainCharacterOcid = ocid;
        settings.Save();
    }

    [RelayCommand(CanExecute = nameof(CanAdd))]
    private async Task Add()
    {
        if (await AddListedAsync(NewName!.Trim()) is not { } ocid) return;
        NewName = null;
        Added?.Invoke();
        PickCharacter(ocid);
    }

    private async Task<string?> AddListedAsync(string name)
    {
        if (await Library.AddAsync(name) is not { } ocid) return null;
        // 레벨이 낮아 숨어 있던 캐릭터도 닉네임으로 찾았으면 다시 보인다.
        if (settings.ShownOcids.Add(ocid))
        {
            settings.Save();
            Rebuild();
        }
        return ocid;
    }

    /// <summary>비교의 칸에서 찾는다. 까닭은 그 칸 아래에 적으므로 사이드바에 되풀이하지 않는다. 그사이 다른 화면으로 갔으면 사이드바에 남긴다.</summary>
    private async Task<(string? Ocid, string? Error)> AddComparedAsync(string name)
    {
        if (await AddListedAsync(name) is { } ocid) return (ocid, null);
        var error = Library.Error;
        if (Detail == compare) Library.Error = null;
        return (null, error);
    }

    /// <summary>계정 캐릭터는 숨기고, 닉네임으로 추가한 캐릭터는 목록에서 뺀다. 숨긴 것은 다시 보인다. 다른 키의 계정에서 숨긴 캐릭터는 닉네임으로 추가한 것으로 돌아와도 숨은 채다.</summary>
    [RelayCommand]
    private Task ToggleListed(CharacterItem item)
    {
        var character = item.Character;
        if (character.IsHidden)
        {
            settings.ShownOcids.Add(character.Ocid);
            settings.Save();
            return Library.SetHiddenAsync(false, character);
        }
        settings.ShownOcids.Remove(character.Ocid);
        RemoveFavorite(character.Ocid);
        settings.Save();
        return character.Origin == CharacterOrigin.Manual ? Library.RemoveAsync(character) : Library.SetHiddenAsync(true, character);
    }

    /// <summary>
    /// 목록의 캐릭터. 직접 숨기지 않았어도 레벨이 낮으면 숨긴 것으로 본다. 즐겨찾기와 다시 보이게 한 캐릭터, 닉네임으로 추가한 캐릭터는 그러지 않는다.
    /// 계정에 낮은 것뿐이면 볼 것이 없어지므로 모두 보인다.
    /// </summary>
    private List<SavedCharacter> Characters
    {
        get
        {
            var hidesLow = Library.Characters.Any(character => character is { Origin: CharacterOrigin.Account, Level: >= LowLevel });
            return [.. Library.Characters.Select(character => character with { IsHidden = character.IsHidden || hidesLow && IsLow(character) })];

            bool IsLow(SavedCharacter character) => character is { Origin: CharacterOrigin.Account, IsAlsoAdded: false, Level: < LowLevel }
                && !settings.FavoriteOcids.Contains(character.Ocid) && !settings.ShownOcids.Contains(character.Ocid);
        }
    }

    /// <summary>즐겨찾기를 앞에 모은다. 그 안에서는 레벨 순서다.</summary>
    private List<SavedCharacter> SortedVisible() =>
    [
        .. Characters
            .Where(character => !character.IsHidden)
            .OrderByDescending(character => settings.FavoriteOcids.Contains(character.Ocid)),
    ];

    private CharacterItem Row(SavedCharacter character) => new(character, settings.FavoriteOcids.Contains(character.Ocid));

    private CharacterItem? RowFor(string ocid) => Characters.FirstOrDefault(character => character.Ocid == ocid) is { } character ? Row(character) : null;

    private bool IsManual(string ocid) => Library.Characters.Any(character => character.Ocid == ocid && character.Origin == CharacterOrigin.Manual);

    private void OnLibraryChanged(object? sender, PropertyChangedEventArgs change)
    {
        if (change.PropertyName == nameof(CharacterLibrary.Error)) OnPropertyChanged(nameof(ShowsListError));
        if (change.PropertyName == nameof(CharacterLibrary.Characters))
        {
            left.RemoveAll(model => !IsListed(model));
            Rebuild();
            if (reopening is { } moved)
            {
                reopening = null;
                Show(moved.Ocid);
                ReturnTo(moved.Page);
            }
            // 받는 중이면 끝난 뒤에 스스로 다시 센다. 계정을 모르면 넥슨에 물어야 하므로 세지 않는다.
            if (Detail == enhancement && access.Account is not null && !enhancement.IsFetching) _ = enhancement.LoadAsync();
        }
        if (change.PropertyName != nameof(CharacterLibrary.IsLoading)) return;
        NotifyCommands();
        if (selected is null) Detail = EmptyGuide();
        // 목록이 빈 까닭은 도구의 안내에도 적는다.
        if (Library.Characters.Count > 0) return;
        weeklyBoss.Show();
        FollowSeen();
    }

    private async void OnAccessChanged(object? sender, PropertyChangedEventArgs change)
    {
        NotifyCommands();
        OnPropertyChanged(nameof(SyncText));
        OnPropertyChanged(nameof(SyncTip));
        OnPropertyChanged(nameof(ActionRows));
        picker.ShowAccess();
        // 받을 수 있는 것이 달라지고, 다른 계정이면 같은 캐릭터의 것도 아니다.
        if (change.PropertyName is nameof(ApiAccess.KeyState) or nameof(ApiAccess.KeyRevision)) left.Clear();
        (Detail as CharacterModel)?.ShowAccess();
        if (Detail is SettingsModel settings) settings.ShowKey();
        // 설정에서 키를 지웠는데 볼 캐릭터도 없으면 키를 넣는 첫 화면으로 간다. 켜는 중에 연 설정과 키가 거절된 까닭을 적은 설정은 닫지 않는다.
        if (isOpened && change.PropertyName == nameof(ApiAccess.KeyState) && NeedsKey && Detail is SettingsModel { Key.Error: null })
        {
            selected = null;
            OnPropertyChanged(nameof(Selected));
        }
        if (selected is null) Detail = EmptyGuide();
        // 키를 넣거나 바꾸면 그 계정의 캐릭터로 다시 불러온다.
        if (change.PropertyName != nameof(ApiAccess.KeyRevision)) return;
        var (client, saving) = (access.Client, Detail as KeyForm ?? (Detail as SettingsModel)?.Key);
        saving?.IsChecking = true;
        await Library.SyncAccountAsync();
        if (saving is { KeepsOld: true } && access.Client == client && Library is { IsAccountFailed: true, Failure: OpenApiFailure.InvalidKey })
        {
            await saving.RejectAsync();
            // 칸 아래에 적은 까닭을 사이드바에 되풀이하지 않는다.
            if (Detail is SettingsModel shown && shown.Key == saving) Library.Error = null;
        }
        saving?.IsChecking = false;
        (Detail as SettingsModel)?.ShowKey();
        if (asking is not { } form || Detail != form) return;
        if (Library.Failure != OpenApiFailure.InvalidKey)
        {
            CloseKey();
            return;
        }
        // 틀린 키를 두면 키 없이 보던 것도 보지 못한다. 지우고 까닭을 보인다.
        if (access.CanLookUp) await access.DeleteKeyAsync();
        if (Detail != form) return;
        Detail = asking = new KeyForm(access, KeyForm.Rejected) { CloseCommand = CloseKeyCommand };
    }

    private void NotifyCommands()
    {
        SyncCommand.NotifyCanExecuteChanged();
        AddCommand.NotifyCanExecuteChanged();
        compare.FindCommand.NotifyCanExecuteChanged();
    }

    private void NotifySwitcher()
    {
        OnPropertyChanged(nameof(ActiveCharacter));
        OnPropertyChanged(nameof(SwitcherName));
        OnPropertyChanged(nameof(SwitcherSubtitle));
        OnPropertyChanged(nameof(SwitcherWorldImage));
        OnPropertyChanged(nameof(SwitcherIsFavorite));
        OnPropertyChanged(nameof(HasCharacters));
        OnPropertyChanged(nameof(ShowsWorlds));
        auction.Character = ActiveCharacter is { } active ? new AuctionCharacter(active.Name, active.World, active.Level) : null;
        FollowSeen();
    }

    /// <summary>도구가 보던 캐릭터를 따라가게 한다.</summary>
    private void FollowSeen()
    {
        if (Detail == listing) listing.Follow(ActiveCharacter);
        else if (Detail == dummy) _ = dummy.ShowAsync(Listed(), ActiveCharacter?.Ocid);
        else if (Detail == compare) _ = compare.ShowAsync(Listed(), ActiveCharacter?.Ocid);

        // 숨긴 캐릭터는 뒤에 둔다.
        List<SavedCharacter> Listed() => [.. SortedVisible(), .. Characters.Where(character => character.IsHidden)];
    }

    private void Rebuild()
    {
        var visible = SortedVisible();
        isRebuilding = true;
        // 캐릭터가 많은 월드부터 둔다. 숨긴 캐릭터까지 모두 한 월드면 전체와 같으므로 그것만 둔다.
        var worlds = visible.GroupBy(character => character.World, StringComparer.Ordinal)
            .Select(group => new WorldItem(group.Key, group.Count()))
            .OrderByDescending(item => item.Count).ThenBy(item => item.Name, StringComparer.Ordinal).ToList();
        IReadOnlyList<WorldItem> listed = worlds.Count > 0 && Library.Characters.All(character => character.World == worlds[0].Name) || Library.Characters.Count == 0 ? worlds : [new WorldItem("", visible.Count), .. worlds];
        // 월드를 고를 때마다 온다. 그대로인데 새로 놓으면 줄에 있던 초점을 잃어 화살표로 이어 갈 수 없다.
        if (!listed.SequenceEqual(Worlds)) Worlds = listed;
        var world = World?.Name ?? "";
        bool InWorld(SavedCharacter character) => world.Length == 0 || character.World == world;
        // 숨긴 캐릭터만 남은 월드는 줄이 없다. 그 캐릭터는 전체에서 다시 보일 수 있다.
        var hidden = Characters.Where(character => character.IsHidden && InWorld(character)).ToList();
        List<CharacterItem> shown = [.. visible.Where(InWorld).Select(Row)];
        List<CharacterItem> hiddenShown = showsHidden ? [.. hidden.Select(Row)] : [];
        Items = [.. shown, .. hiddenShown];
        picker.Update(World, shown, hiddenShown, hidden.Count, showsHidden, ActiveCharacter?.Ocid);
        weeklyBoss.Update(Worlds, visible);
        KeepSelection();
        // 닉네임으로 추가한 캐릭터가 계정의 캐릭터로 밝혀지면 일정을 볼 수 있다.
        if (Detail is CharacterModel model) model.IsManual = IsManual(model.Ocid);
        isRebuilding = false;
        if (Detail == picker) _ = picker.LoadImagesAsync();
        if (Detail == weeklyBoss) _ = weeklyBoss.LoadAsync();
        OnPropertyChanged(nameof(Selected));
        NotifySwitcher();
    }

    /// <summary>레벨이 바뀌어도 같은 캐릭터면 선택을 이어 간다. 숨기거나 뺀 캐릭터를 보고 있었으면 선택을 푼다. 레벨 때문에 숨거나 나타난 것으로는 풀지 않는다.</summary>
    private void KeepSelection()
    {
        if (selected is CharacterItem { Character: var old })
        {
            var isHiddenNow = !old.IsHidden && Library.Characters.Any(character => character.Ocid == old.Ocid && character.IsHidden);
            selected = isHiddenNow ? null : RowFor(old.Ocid);
        }
        // 캐릭터 수가 바뀌어도 같은 월드면 이어 간다.
        if (selected is WorldItem) selected = World;
        if (selected is null) Close();
    }

    private void Show(SidebarItem item)
    {
        (asking, askedFrom) = (null, null);
        if (item is CharacterItem { Character.Ocid: var ocid })
        {
            Show(ocid);
            return;
        }
        Close();
        if (item is WorldItem)
        {
            Detail = picker;
            Rebuild();
        }
        else if (item is PageItem { Destination: Destination.Auction })
        {
            Auction = auction;
            IsAuctionOpen = true;
            Detail = null;
        }
        else if (item is PageItem { Destination: Destination.News })
        {
            Detail = news;
            _ = news.LoadAsync();
        }
        else if (item is PageItem { Destination: Destination.WeeklyBoss })
        {
            Detail = weeklyBoss;
            _ = weeklyBoss.LoadAsync();
        }
        else if (item is PageItem { Destination: Destination.Enhancement })
        {
            Detail = enhancement;
            _ = enhancement.LoadAsync();
        }
        else if (item is PageItem { Destination: Destination.Listing })
        {
            Detail = listing;
        }
        else if (item is PageItem { Destination: Destination.Compare })
        {
            Detail = compare;
        }
        else if (item is PageItem { Destination: Destination.DummyDamage })
        {
            Detail = dummy;
        }
        else
        {
            Detail = new SettingsModel(access, auction, Update, Errors);
        }
    }

    private void Show(string ocid)
    {
        Close();
        lastOcid = ocid;
        KeepLast(ocid);
        var page = CharacterPage.Overview;
        if (left.Find(model => model.Ocid == ocid) is { } model)
        {
            left.Remove(model);
            page = model.Return();
            model.IsManual = IsManual(ocid);
        }
        else
        {
            if (left.Count == MaxKept) left.RemoveAt(0);
            model = new CharacterModel(ocid, access, store, backfill) { AuctionCommand = ToggleAuctionSplitCommand, DummyCommand = ShowDummyCommand, Settings = settings, IsManual = IsManual(ocid) };
            // 기본 정보를 새로 받으면 사이드바의 레벨·이름도 따라간다.
            model.PropertyChanged += (_, change) =>
            {
                if (change.PropertyName == nameof(CharacterModel.Basic)) _ = Library.ReloadQuietlyAsync();
            };
        }
        Detail = model;
        _ = model.OpenAsync();
        // 여러 캐릭터의 일정을 이어 볼 때 탭을 다시 누르지 않게 한다. 닉네임으로 추가한 캐릭터는 보스컷이 나온다.
        ReturnTo(leftOnSchedule ? CharacterPage.Scheduler : page);
    }

    /// <summary>목록에 있고, 목록의 이름과 레벨이 받아 둔 기본 정보와 같다. 다르면 그사이 달라진 것이라 새로 연다.</summary>
    private bool IsListed(CharacterModel model) => Library.Characters.Any(character => character.Ocid == model.Ocid
        && (model.Basic?.Value is not { } basic || (basic.Name, basic.Level) == (character.Name, character.Level)));

    private void Close()
    {
        picker.Stop();
        var model = Detail as CharacterModel;
        IsAuctionOpen = false;
        Detail = EmptyGuide();
        if (model is null) return;
        leftOnSchedule = model.ActivePage == CharacterPage.Scheduler;
        model.Leave();
        if (IsListed(model)) left.Add(model);
    }

    private bool NeedsKey => access.KeyState == KeyState.Missing && Library.Characters.Count == 0;

    private object EmptyGuide() => access.KeyState switch
    {
        // 목록이나 키의 상태가 바뀌어도 쓰던 입력을 잃지 않게 보이던 것을 이어 쓴다.
        _ when asking is not null => asking,
        _ when NeedsKey && access.IsKeyless => Detail as LookupForm ?? new LookupForm(this, access),
        _ when NeedsKey => Detail as KeyForm ?? new KeyForm(access),
        _ when !access.IsKeyless && Guide.ForKey(access) is { } guide => guide,
        _ when Library.Characters.Count > 0 => new Guide("캐릭터를 골라 주세요", Action: new GuideAction("캐릭터 고르기", ShowPickerCommand)),
        _ when !Library.IsLoading && Library.Failure == OpenApiFailure.InvalidKey => Detail as KeyForm ?? new KeyForm(access, KeyForm.Rejected),
        _ => NoCharacters(),
    };

    /// <summary>키가 있는데 목록이 비었을 때의 안내. 주간 보스와 허수딜도 쓴다.</summary>
    private Guide NoCharacters() => Library switch
    {
        _ when Library.IsLoading => new Guide("캐릭터를 불러오는 중"),
        _ when Library.Failure == OpenApiFailure.Network => Guide.Offline(SyncCommand),
        _ when Library.IsAccountFailed => Guide.Failed("캐릭터를 불러오지 못했습니다", SyncCommand, Library.AccountError),
        _ when Library.IsAccountEmpty => new Guide(
            "캐릭터가 없습니다", "키를 발급받은 넥슨 계정에 메이플스토리 캐릭터가 없습니다. 다른 계정에 있으면 그 계정에서 키를 발급받아 주세요.",
            GuideArt.Character, new GuideAction("계정 캐릭터 불러오기", SyncCommand)),
        _ => new Guide(
            "캐릭터가 없습니다", "계정의 캐릭터를 불러오거나 왼쪽 위 추가 버튼에서 닉네임으로 더하세요.", GuideArt.Character, new GuideAction("계정 캐릭터 불러오기", SyncCommand)),
    };
}
