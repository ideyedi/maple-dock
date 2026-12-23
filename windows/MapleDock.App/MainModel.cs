using System.ComponentModel;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MapleDock.App.Auction;
using MapleDock.App.Characters;
using MapleDock.App.Enhancement;
using MapleDock.App.Growth;
using MapleDock.App.Settings;
using MapleDock.App.Shared;
using MapleDock.App.Update;
using MapleDock.Core.Models;
using MapleDock.Core.OpenApi;
using MapleDock.Core.Storage;
using MapleDock.Core.Sync;

namespace MapleDock.App;

/// <summary>사이드바에서 고른 것과 그 내용.</summary>
internal sealed partial class MainModel : ObservableObject
{
    private const string AllWorlds = "전체 월드";

    private readonly ApiAccess access;
    private readonly SnapshotStore store;
    private readonly AppSettings settings;
    private readonly AuctionModel auction;
    private readonly BackfillRunner backfill;
    private readonly EnhancementModel enhancement;
    private SidebarItem? selected;
    private bool showsHidden;
    private bool isRebuilding;
    private string? lastOcid;
    /// <summary>하루 한 번 갱신이 실패하면 이만큼 뒤에 다시 해 본다. 하루에 해 보는 횟수도 묶어 호출을 아낀다.</summary>
    private static readonly TimeSpan RefreshRetryGap = TimeSpan.FromHours(1);
    private const int MaxDailyRefreshAttempts = 4;

    // 갱신을 끝낸 날, 그리고 마지막으로 해 본 때와 그날 해 본 횟수.
    private GameDate? refreshedOn;
    private DateTimeOffset attemptedAt;
    private GameDate? attemptedOn;
    private int refreshAttempts;
    private bool isOpened;
    private bool isRefreshingOutdated;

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
        this.enhancement = enhancement ?? new EnhancementModel(access, store);
        Library = library;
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
        access.PropertyChanged += OnAccessChanged;
    }

    public CharacterLibrary Library { get; }

    public UpdateModel Update { get; }

    /// <summary>넘긴 오류의 알림. 사이드바 아래의 줄과 설정의 오류 기록 칸이 함께 본다.</summary>
    public ErrorNotice Errors { get; }

    /// <summary>오른쪽에 보일 것. 웹 옥션은 따로 둔다.</summary>
    [ObservableProperty]
    public partial object? Detail { get; private set; }

    [ObservableProperty]
    public partial IReadOnlyList<SidebarItem> Items { get; private set; } = [];

    /// <summary>
    /// 캐릭터가 아닌 화면. 캐릭터 목록 아래에 늘 보이게 따로 둔다.
    /// 목록 끝에 붙이면 캐릭터가 수십 개인 계정에서 한참 내려야 나온다.
    /// </summary>
    public IReadOnlyList<PageItem> Pages { get; } =
    [
        new(Destination.Enhancement, "강화 통계"),
        new(Destination.Auction, "웹 옥션"),
        new(Destination.Settings, "설정"),
    ];

    [ObservableProperty]
    public partial IReadOnlyList<WorldChoice> Worlds { get; private set; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<PickerWorldChip> PickerWorlds { get; private set; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<PickerCharacterRow> PickerCharacters { get; private set; } = [];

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

    public string MainCharacterOcid => settings.MainCharacterOcid;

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
            // 옥션이나 설정을 보는 동안에는 마지막으로 보던 캐릭터를 이어 간다.
            var visible = SortedVisible();
            return visible.FirstOrDefault(character => character.Ocid == lastOcid)
                ?? visible.FirstOrDefault(character => character.Ocid == settings.MainCharacterOcid)
                ?? visible.FirstOrDefault();
        }
    }

    public string SwitcherName => ActiveCharacter?.Name ?? "캐릭터 선택";

    public string SwitcherSubtitle => ActiveCharacter is { } active
        ? $"{active.World} · Lv.{active.Level}"
        : "";

    public Uri? SwitcherWorldImage => ActiveCharacter is { } active ? MapleImage.World(active.World) : null;

    public bool SwitcherIsMain => ActiveCharacter is { } active && active.Ocid == settings.MainCharacterOcid;

    public bool HasCharacters => Library.Characters.Any(character => !character.IsHidden);

    /// <summary>닉네임으로 추가를 마쳤다.</summary>
    public event Action? Added;

    /// <summary>캐릭터 선택 팝오버에서 캐릭터를 골랐다.</summary>
    public event Action? CharacterPicked;

    public SidebarItem? Selected
    {
        get => selected;
        set
        {
            // 목록을 새로 만드는 동안 ListBox 가 비우는 것은 사용자의 선택이 아니다.
            if (isRebuilding || value is not { IsSelectable: true } || value == selected) return;
            selected = value;
            Show(value);
            OnPropertyChanged();
            NotifySwitcher();
        }
    }

    public WorldChoice? World
    {
        get => Worlds.FirstOrDefault(world => world.Name == settings.World) ?? Worlds.FirstOrDefault();
        set
        {
            if (isRebuilding || value is null || value.Name == settings.World) return;
            settings.World = value.Name;
            settings.Save();
            Rebuild();
        }
    }

    public bool ShowsWorlds => Worlds.Count > 2;

    private bool CanFetch => access.Client is not null && !Library.IsLoading;

    private bool CanAdd => CanFetch && !string.IsNullOrWhiteSpace(NewName);

    /// <param name="at">시험에서 시각을 정해 줄 때만 쓴다.</param>
    public async Task OpenAsync(DateTimeOffset? at = null)
    {
        _ = Update.CheckAutomaticallyAsync();
        await Library.LoadAsync();
        await access.LoadAsync();
        if (access.KeyState == KeyState.Ready && Library.Characters.Count == 0) await Library.SyncAccountAsync();
        if (selected is null)
        {
            Selected = Items.OfType<CharacterItem>().FirstOrDefault(item => item.Character.Ocid == settings.MainCharacterOcid)
                ?? Items.OfType<CharacterItem>().FirstOrDefault();
        }
        await RefreshOutdatedAsync(at);
    }

    /// <summary>켜 둔 채 날짜가 바뀌었거나 오늘 갱신을 끝내지 못했으면 다시 한다. 창이 가끔 부른다.</summary>
    public async Task RefreshIfDayChangedAsync(DateTimeOffset? at = null)
    {
        var now = at ?? DateTimeOffset.UtcNow;
        var today = GameDate.Containing(now);
        // 아직 켜는 중이면 켜는 쪽이 한다.
        if (!isOpened || refreshedOn == today) return;
        // 네트워크가 끊겼거나 점검 중이었으면 한 시간 뒤에, 하루 몇 번까지만 다시 해 본다.
        if (attemptedOn == today && (refreshAttempts >= MaxDailyRefreshAttempts || now - attemptedAt < RefreshRetryGap)) return;
        await RefreshOutdatedAsync(now);
    }

    /// <summary>보고 있는 캐릭터를 새로 받는다(F5). 받을 수 없는 화면이면 false.</summary>
    public bool RefreshShown()
    {
        if (IsAuctionOpen || Detail is not CharacterModel model || !model.RefreshCommand.CanExecute(null)) return false;
        model.RefreshCommand.Execute(null);
        return true;
    }

    /// <summary>저장된 최신 값을 하루에 한 번 뒤에서 다시 받는다. 사용자가 부른 일이 아니라 실패해도 알리지 않는다.</summary>
    private async Task RefreshOutdatedAsync(DateTimeOffset? at = null)
    {
        isOpened = true;
        // 키가 없으면 부를 수 없다. 해 본 것으로 세지 않아, 키를 넣은 뒤의 확인에서 받는다.
        if (isRefreshingOutdated || access.Client is not { } client) return;
        var now = at ?? DateTimeOffset.UtcNow;
        var today = GameDate.Containing(now);
        refreshAttempts = attemptedOn == today ? refreshAttempts + 1 : 1;
        (attemptedOn, attemptedAt) = (today, now);
        isRefreshingOutdated = true;
        // 받은 소식은 화면 밖 스레드에서 온다. Progress 가 만든 곳인 화면 스레드로 넘긴다.
        var refreshed = new Progress<string>(ocid =>
        {
            if (Detail is CharacterModel model && model.Ocid == ocid) _ = model.ReloadAsync();
        });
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

    [RelayCommand(CanExecute = nameof(CanFetch))]
    private Task Sync() => Library.SyncAccountAsync();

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
            if (ActiveCharacter is not { } active || Items.OfType<CharacterItem>().FirstOrDefault(item => item.Character.Ocid == active.Ocid) is not { } row) return;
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

    [RelayCommand]
    private void SelectWorld(string worldName)
    {
        if (settings.World == worldName) return;
        settings.World = worldName;
        settings.Save();
        Rebuild();
    }

    [RelayCommand]
    private void PickCharacter(string ocid)
    {
        var row = Items.OfType<CharacterItem>().FirstOrDefault(item => item.Character.Ocid == ocid);
        if (row is not null) Selected = row;
        else Show(ocid);
        CharacterPicked?.Invoke();
    }

    [RelayCommand]
    private void ToggleMainCharacter(string ocid)
    {
        settings.MainCharacterOcid = settings.MainCharacterOcid == ocid ? "" : ocid;
        settings.Save();
        Rebuild();
        NotifySwitcher();
    }

    [RelayCommand(CanExecute = nameof(CanAdd))]
    private async Task Add()
    {
        if (await Library.AddAsync(NewName!.Trim()) is not { } ocid) return;
        NewName = null;
        Added?.Invoke();
        if (Items.OfType<CharacterItem>().FirstOrDefault(item => item.Character.Ocid == ocid) is { } item) Selected = item;
        else Show(ocid);
    }

    /// <summary>계정 캐릭터는 숨기거나 다시 보이고, 닉네임으로 추가한 캐릭터는 목록에서 뺀다.</summary>
    [RelayCommand]
    private Task ToggleListed(CharacterItem item)
    {
        if (item.Character.Ocid == settings.MainCharacterOcid && (!item.Character.IsHidden || item.Character.Origin == CharacterOrigin.Manual))
        {
            settings.MainCharacterOcid = "";
            settings.Save();
        }
        return item.Character.Origin == CharacterOrigin.Manual
            ? Library.RemoveAsync(item.Character)
            : Library.SetHiddenAsync(!item.Character.IsHidden, item.Character);
    }

    private List<SavedCharacter> SortedVisible() =>
    [
        .. Library.Characters
            .Where(character => !character.IsHidden)
            .OrderByDescending(character => character.Ocid == settings.MainCharacterOcid),
    ];

    private void OnLibraryChanged(object? sender, PropertyChangedEventArgs change)
    {
        if (change.PropertyName == nameof(CharacterLibrary.Characters)) Rebuild();
        if (change.PropertyName != nameof(CharacterLibrary.IsLoading)) return;
        NotifyCommands();
        if (selected is null) Detail = EmptyGuide();
    }

    private async void OnAccessChanged(object? sender, PropertyChangedEventArgs change)
    {
        NotifyCommands();
        (Detail as CharacterModel)?.RefreshCommand.NotifyCanExecuteChanged();
        // 설정에서 키를 지웠는데 볼 캐릭터도 없으면 키를 넣는 첫 화면으로 간다. 켜는 중에 연 설정은 닫지 않는다.
        if (isOpened && change.PropertyName == nameof(ApiAccess.KeyState) && NeedsKey && Detail is SettingsModel)
        {
            selected = null;
            OnPropertyChanged(nameof(Selected));
        }
        if (selected is null) Detail = EmptyGuide();
        // 키를 넣거나 바꾸면 그 계정의 캐릭터로 다시 불러온다.
        if (change.PropertyName == nameof(ApiAccess.KeyRevision)) await Library.SyncAccountAsync();
    }

    private void NotifyCommands()
    {
        SyncCommand.NotifyCanExecuteChanged();
        AddCommand.NotifyCanExecuteChanged();
    }

    private void NotifySwitcher()
    {
        OnPropertyChanged(nameof(ActiveCharacter));
        OnPropertyChanged(nameof(SwitcherName));
        OnPropertyChanged(nameof(SwitcherSubtitle));
        OnPropertyChanged(nameof(SwitcherWorldImage));
        OnPropertyChanged(nameof(SwitcherIsMain));
        OnPropertyChanged(nameof(HasCharacters));
        OnPropertyChanged(nameof(MainCharacterOcid));
        auction.Character = ActiveCharacter is { } active ? new AuctionCharacter(active.Name, active.World, active.Level) : null;
    }

    private void Rebuild()
    {
        var visible = SortedVisible();
        var hidden = Library.Characters.Where(character => character.IsHidden).ToList();
        isRebuilding = true;
        var worldNames = visible.Select(character => character.World).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
        Worlds =
        [
            new WorldChoice("", $"{AllWorlds} ({visible.Count})"),
            .. worldNames.Select(name => new WorldChoice(name, $"{name} ({visible.Count(character => character.World == name)})")),
        ];
        // 골라 둔 월드의 캐릭터가 모두 없어졌으면 전체를 보인다.
        var world = World?.Name ?? "";
        var filtered = visible.Where(item => world.Length == 0 || item.World == world).ToList();
        PickerWorlds =
        [
            new PickerWorldChip("", $"전체 {visible.Count}", null, world.Length == 0),
            .. worldNames.Select(name => new PickerWorldChip(name, $"{name} {visible.Count(c => c.World == name)}", MapleImage.World(name), world == name)),
        ];
        var activeOcid = ActiveCharacter?.Ocid;
        PickerCharacters =
        [
            .. filtered.Select(character => new PickerCharacterRow(
                character.Ocid,
                character.Name,
                $"{character.World} · {character.Job}",
                $"Lv.{character.Level}",
                MapleImage.World(character.World),
                character.Ocid == activeOcid,
                character.Ocid == settings.MainCharacterOcid)),
        ];

        List<SidebarItem> items = [new HeaderItem("캐릭터"), .. filtered.Select(item => new CharacterItem(item, item.Ocid == settings.MainCharacterOcid))];
        if (hidden.Count > 0)
        {
            items.Add(new HiddenHeaderItem(hidden.Count, showsHidden));
            if (showsHidden) items.AddRange(hidden.Select(item => new CharacterItem(item, item.Ocid == settings.MainCharacterOcid)));
        }
        Items = items;
        KeepSelection();
        isRebuilding = false;
        OnPropertyChanged(nameof(World));
        OnPropertyChanged(nameof(ShowsWorlds));
        OnPropertyChanged(nameof(Selected));
        NotifySwitcher();
    }

    /// <summary>레벨이 바뀌어도 같은 캐릭터면 선택을 이어 간다. 숨기거나 뺀 캐릭터를 보고 있었으면 선택을 푼다.</summary>
    private void KeepSelection()
    {
        if (selected is CharacterItem { Character: var old })
        {
            var current = Library.Characters.FirstOrDefault(character => character.Ocid == old.Ocid);
            selected = current is null || current.IsHidden != old.IsHidden
                ? null
                : new CharacterItem(current, current.Ocid == settings.MainCharacterOcid);
        }
        if (selected is null) Close();
    }

    private void Show(SidebarItem item)
    {
        if (item is CharacterItem { Character.Ocid: var ocid })
        {
            Show(ocid);
            return;
        }
        Close();
        if (item is PageItem { Destination: Destination.Auction })
        {
            Auction = auction;
            IsAuctionOpen = true;
            Detail = null;
        }
        else if (item is PageItem { Destination: Destination.Enhancement })
        {
            Detail = enhancement;
            _ = enhancement.LoadAsync();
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
        var model = new CharacterModel(ocid, access, store, backfill) { AuctionCommand = ToggleAuctionSplitCommand };
        // 기본 정보를 새로 받으면 사이드바의 레벨·이름도 따라간다.
        model.PropertyChanged += (_, change) =>
        {
            if (change.PropertyName == nameof(CharacterModel.Basic)) _ = Library.ReloadQuietlyAsync();
        };
        Detail = model;
        _ = model.OpenAsync();
    }

    private void Close()
    {
        (Detail as IDisposable)?.Dispose();
        IsAuctionOpen = false;
        Detail = EmptyGuide();
    }

    private bool NeedsKey => access.KeyState == KeyState.Missing && Library.Characters.Count == 0;

    private object EmptyGuide() => access.KeyState switch
    {
        KeyState.Loading => new Guide("불러오는 중"),
        // 목록이나 키의 상태가 바뀌어도 쓰던 입력을 잃지 않게 보이던 것을 이어 쓴다.
        _ when NeedsKey => Detail as KeyForm ?? new KeyForm(access),
        KeyState.Missing => new Guide("API 키를 넣어 주세요", "왼쪽 설정에서 NEXON Open API 키를 넣으면 계정의 캐릭터를 불러옵니다."),
        KeyState.Unavailable => new Guide("저장된 키를 읽지 못했습니다", "설정에서 키를 다시 저장해 보세요."),
        _ when Library.Characters.Count > 0 => new Guide("캐릭터를 골라 주세요"),
        _ when Library.IsLoading => new Guide("캐릭터를 불러오는 중"),
        _ when Library.Failure == OpenApiFailure.Network => Guide.Offline(SyncCommand),
        _ when Library.Failure == OpenApiFailure.InvalidKey => Detail as KeyForm ?? new KeyForm(access, KeyForm.Rejected),
        _ => new Guide(
            "캐릭터가 없습니다", "계정의 캐릭터를 불러오거나 왼쪽 위 추가 버튼에서 닉네임으로 더하세요.", GuideArt.Character, new GuideAction("계정 캐릭터 불러오기", SyncCommand)),
    };
}

/// <param name="Name">비어 있으면 전체.</param>
public sealed record WorldChoice(string Name, string Label);

internal sealed record PickerWorldChip(string Name, string Label, Uri? Icon, bool IsSelected)
{
    public bool HasIcon => Icon is not null;
}

internal sealed record PickerCharacterRow(
    string Ocid,
    string Name,
    string Subtitle,
    string LevelText,
    Uri? WorldImage,
    bool IsActive,
    bool IsMain)
{
    public IBrush Background => IsActive ? ThemeBrushes.Raised : Brushes.Transparent;
    public IBrush StarBrush => IsMain ? ThemeBrushes.Maple : ThemeBrushes.Secondary;
    public string StarGlyph => IsMain ? "★" : "☆";
    public string StarTip => IsMain ? "대표 캐릭터 해제" : "대표 캐릭터로 설정";
}
