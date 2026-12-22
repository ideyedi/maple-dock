using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MapleDock.App.Auction;
using MapleDock.App.Characters;
using MapleDock.App.Enhancement;
using MapleDock.App.Growth;
using MapleDock.App.Settings;
using MapleDock.App.Shared;
using MapleDock.App.Update;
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

    public MainModel(
        ApiAccess access,
        SnapshotStore store,
        CharacterLibrary library,
        AppSettings settings,
        AuctionModel auction,
        UpdateModel update,
        BackfillRunner? backfill = null,
        EnhancementModel? enhancement = null)
    {
        this.access = access;
        this.store = store;
        this.settings = settings;
        this.auction = auction;
        this.backfill = backfill ?? new BackfillRunner(access, store);
        this.enhancement = enhancement ?? new EnhancementModel(access, store);
        Library = library;
        Update = update;
        Rebuild();
        Library.PropertyChanged += OnLibraryChanged;
        access.PropertyChanged += OnAccessChanged;
    }

    public CharacterLibrary Library { get; }

    public UpdateModel Update { get; }

    /// <summary>오른쪽에 보일 것. 웹 옥션은 따로 둔다.</summary>
    [ObservableProperty]
    public partial object? Detail { get; private set; }

    [ObservableProperty]
    public partial IReadOnlyList<SidebarItem> Items { get; private set; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<WorldChoice> Worlds { get; private set; } = [];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AddCommand))]
    public partial string? NewName { get; set; }

    /// <summary>처음 열 때 만들고, 다른 화면에 다녀와도 거래 중이던 상태가 남도록 계속 둔다.</summary>
    [ObservableProperty]
    public partial AuctionModel? Auction { get; private set; }

    [ObservableProperty]
    public partial bool IsAuctionOpen { get; private set; }

    /// <summary>닉네임으로 추가를 마쳤다.</summary>
    public event Action? Added;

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

    public async Task OpenAsync()
    {
        _ = Update.CheckAutomaticallyAsync();
        await Library.LoadAsync();
        await access.LoadAsync();
        if (access.KeyState == KeyState.Ready && Library.Characters.Count == 0) await Library.SyncAccountAsync();
        if (selected is null) Selected = Items.OfType<CharacterItem>().FirstOrDefault();
        await RefreshOutdatedAsync();
    }

    /// <summary>저장된 최신 값을 하루에 한 번 뒤에서 다시 받는다. 사용자가 부른 일이 아니라 실패해도 알리지 않는다.</summary>
    private async Task RefreshOutdatedAsync()
    {
        if (access.Client is not { } client) return;
        // 받은 소식은 화면 밖 스레드에서 온다. Progress 가 만든 곳인 화면 스레드로 넘긴다.
        var refreshed = new Progress<string>(ocid =>
        {
            if (Detail is CharacterModel model && model.Ocid == ocid) _ = model.ReloadAsync();
        });
        try
        {
            await new SnapshotLoader(client, store).RefreshOutdatedAsync(refreshed);
        }
        catch (Exception)
        {
            // 남은 것은 다음에 켤 때 이어진다.
        }
    }

    [RelayCommand(CanExecute = nameof(CanFetch))]
    private Task Sync() => Library.SyncAccountAsync();

    [RelayCommand]
    private void ToggleHidden()
    {
        showsHidden = !showsHidden;
        Rebuild();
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
    private Task ToggleListed(CharacterItem item) => item.Character.Origin == CharacterOrigin.Manual
        ? Library.RemoveAsync(item.Character)
        : Library.SetHiddenAsync(!item.Character.IsHidden, item.Character);

    private void OnLibraryChanged(object? sender, PropertyChangedEventArgs change)
    {
        if (change.PropertyName == nameof(CharacterLibrary.Characters)) Rebuild();
        if (change.PropertyName == nameof(CharacterLibrary.IsLoading)) NotifyCommands();
    }

    private async void OnAccessChanged(object? sender, PropertyChangedEventArgs change)
    {
        NotifyCommands();
        (Detail as CharacterModel)?.RefreshCommand.NotifyCanExecuteChanged();
        if (selected is null) Detail = EmptyGuide();
        // 키를 넣거나 바꾸면 그 계정의 캐릭터로 다시 불러온다.
        if (change.PropertyName == nameof(ApiAccess.KeyRevision)) await Library.SyncAccountAsync();
    }

    private void NotifyCommands()
    {
        SyncCommand.NotifyCanExecuteChanged();
        AddCommand.NotifyCanExecuteChanged();
    }

    private void Rebuild()
    {
        var visible = Library.Characters.Where(character => !character.IsHidden).ToList();
        var hidden = Library.Characters.Where(character => character.IsHidden).ToList();
        isRebuilding = true;
        Worlds =
        [
            new WorldChoice("", $"{AllWorlds} ({visible.Count})"),
            .. visible.GroupBy(character => character.World).OrderBy(world => world.Key, StringComparer.Ordinal)
                .Select(world => new WorldChoice(world.Key, $"{world.Key} ({world.Count()})")),
        ];
        // 골라 둔 월드의 캐릭터가 모두 없어졌으면 전체를 보인다.
        var world = World?.Name ?? "";
        List<SidebarItem> items = [new HeaderItem("캐릭터"), .. visible.Where(item => world.Length == 0 || item.World == world).Select(item => new CharacterItem(item))];
        if (hidden.Count > 0)
        {
            items.Add(new HiddenHeaderItem(hidden.Count, showsHidden));
            if (showsHidden) items.AddRange(hidden.Select(item => new CharacterItem(item)));
        }
        items.AddRange([
            new HeaderItem("계정"), new PageItem(Destination.Enhancement, "강화 통계"),
            new HeaderItem("거래"), new PageItem(Destination.Auction, "웹 옥션"),
            new HeaderItem("앱"), new PageItem(Destination.Settings, "설정"),
        ]);
        Items = items;
        KeepSelection();
        isRebuilding = false;
        OnPropertyChanged(nameof(World));
        OnPropertyChanged(nameof(ShowsWorlds));
        OnPropertyChanged(nameof(Selected));
    }

    /// <summary>레벨이 바뀌어도 같은 캐릭터면 선택을 이어 간다. 숨기거나 뺀 캐릭터를 보고 있었으면 선택을 푼다.</summary>
    private void KeepSelection()
    {
        if (selected is CharacterItem { Character: var old })
        {
            var current = Library.Characters.FirstOrDefault(character => character.Ocid == old.Ocid);
            selected = current is null || current.IsHidden != old.IsHidden ? null : new CharacterItem(current);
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
            Detail = new SettingsModel(access, auction, Update);
        }
    }

    private void Show(string ocid)
    {
        Close();
        var model = new CharacterModel(ocid, access, store, backfill);
        Detail = model;
        _ = model.OpenAsync();
    }

    private void Close()
    {
        (Detail as IDisposable)?.Dispose();
        IsAuctionOpen = false;
        Detail = EmptyGuide();
    }

    private Guide EmptyGuide() => access.KeyState switch
    {
        KeyState.Loading => new Guide("불러오는 중"),
        KeyState.Missing => new Guide("API 키를 넣어 주세요", "왼쪽 설정에서 NEXON Open API 키를 넣으면 계정의 캐릭터를 불러옵니다."),
        KeyState.Unavailable => new Guide("저장된 키를 읽지 못했습니다", "설정에서 키를 다시 저장해 보세요."),
        _ when Library.Characters.Count == 0 => new Guide("캐릭터가 없습니다", "왼쪽 위 버튼으로 계정 캐릭터를 불러오거나 닉네임으로 추가하세요."),
        _ => new Guide("캐릭터를 골라 주세요"),
    };
}

/// <param name="Name">비어 있으면 전체.</param>
public sealed record WorldChoice(string Name, string Label);
