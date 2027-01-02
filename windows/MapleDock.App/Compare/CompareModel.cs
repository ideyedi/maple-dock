using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MapleDock.App.Settings;
using MapleDock.App.Shared;
using MapleDock.Core.Models;
using MapleDock.Core.OpenApi;
using MapleDock.Core.Storage;
using MapleDock.Core.Sync;

namespace MapleDock.App.Compare;

internal sealed record CompareChoice(string Ocid, string Label)
{
    /// <summary>화면 읽기가 칸의 값으로 읽는다.</summary>
    public override string ToString() => Label;
}

/// <param name="FetchedText">견준 값을 받은 때. 여럿이면 가장 오래된 것이다.</param>
internal sealed record CompareName(string Name, string FetchedText);

internal sealed record CompareRow(ComparedRow Row)
{
    public const string Higher = " (더 높음)";

    public string Label => Row.Label;
    public string Left => Row.Left;
    public string Right => Row.Right;
    public bool IsLeftHigher => Row.Lead == ComparedLead.Left;
    public bool IsRightHigher => Row.Lead == ComparedLead.Right;
    /// <summary>굵은 글자로만 보이는 것을 화면 읽기에도 알린다.</summary>
    public string LeftName => Left + (IsLeftHigher ? Higher : "");
    public string RightName => Right + (IsRightHigher ? Higher : "");
}

internal sealed record CompareSection(string Title, IReadOnlyList<CompareRow> Rows);

internal sealed record ComparePart(ComparedPart Part)
{
    public string Text => Part.Text;
    public bool IsHigher => Part.IsHigher;
    public string Name => Text + (IsHigher ? CompareRow.Higher : "");
}

internal sealed record ComparePiece(string Name, IReadOnlyList<ComparePart> Parts)
{
    public bool IsEmpty => Name == GearComparison.Empty;

    public static ComparePiece From(ComparedPiece piece) => new(piece.Name, [.. piece.Parts.Select(part => new ComparePart(part))]);
}

internal sealed record CompareSlot(string Slot, ComparePiece Left, ComparePiece Right);

internal sealed record CompareGear(IReadOnlyList<string> Summaries, IReadOnlyList<CompareSlot> Slots)
{
    public static CompareGear? From(GearComparison? gear) => gear is null ? null
        : new(gear.Summaries, [.. gear.Slots.Select(slot => new CompareSlot(slot.Slot, ComparePiece.From(slot.Left), ComparePiece.From(slot.Right)))]);
}

/// <summary>캐릭터 둘을 견준다. 다른 화면으로 옮겨 가도 고른 것이 남도록 앱에서 하나만 둔다.</summary>
/// <remarks>받아 둔 것으로 견주고, 없거나 오래된 것은 버튼을 누를 때만 부른다.</remarks>
internal sealed partial class CompareModel : ObservableObject
{
    private readonly ApiAccess access;
    private readonly SnapshotStore store;
    private string? left, right;
    /// <summary>마지막으로 따라간, 보던 캐릭터.</summary>
    private string? followed;
    /// <summary>목록을 보인 뒤에 닉네임으로 추가하고 아직 보고 오지 않은 캐릭터. 처음 보고 돌아오면 왼쪽을 밀어내지 않고 오른쪽에 둔다.</summary>
    private readonly HashSet<string> added = [];
    /// <summary>저장소를 읽을 때마다 오른다. 늦게 온 앞의 답을 버린다.</summary>
    private int reading;
    /// <summary>목록을 새로 놓는 중. ComboBox 가 그사이 읽어 둔 것과 나중에 알린 것이 같으면 칸이 빈 채로 남아, 그동안은 고른 것이 없다고 한다.</summary>
    private bool isUpdatingChoices;
    /// <summary>받아 보았지만 다 받지는 못한 두 캐릭터. 받은 것만으로 견준다.</summary>
    private (string, string)? tried;
    /// <summary>마지막으로 읽은, 고른 둘의 받아 둔 것. 둘을 고르지 않았으면 비어 있다.</summary>
    private IReadOnlyList<Saved> shown = [];
    /// <summary>버튼에 센 것. 누르면 이것만 부른다.</summary>
    private IReadOnlyList<Call> due = [];
    /// <summary>불렀지만 받지 못한 것. 하나라도 그대로 남아 있는 동안 까닭을 보인다.</summary>
    private IReadOnlyList<Call> failed = [];

    public CompareModel(ApiAccess access, SnapshotStore store)
    {
        this.access = access;
        this.store = store;
        access.PropertyChanged += (_, _) =>
        {
            Failure = null;
            ShowGuide();
            // 키가 있고 없음에 따라 다시 부를 수 있는 때가 다르다.
            Recount();
            OnPropertyChanged(nameof(KeyHint));
            FetchCommand.NotifyCanExecuteChanged();
        };
        FindCommand.PropertyChanged += (_, _) => OnPropertyChanged(nameof(FindText));
    }

    /// <summary>닉네임으로 찾아 목록에 넣는다. 찾지 못하면 까닭을 돌려준다. 그사이 키가 바뀌었으면 둘 다 null.</summary>
    public Func<string, Task<(string? Ocid, string? Error)>> AddAsync { get; init; } = _ => Task.FromResult<(string?, string?)>((null, null));

    /// <summary>목록을 바꾸는 다른 일이 없다.</summary>
    public Func<bool> CanAdd { get; init; } = () => true;

    /// <summary>넥슨에서 받은 것을 저장했다. 화면 스레드에서 부른다.</summary>
    public Action? Received { get; init; }

    /// <summary>키가 있는데 목록이 비었을 때의 안내.</summary>
    public Func<Guide> NoCharacters { get; init; } = () => new Guide("캐릭터가 없습니다");

    [ObservableProperty]
    public partial IReadOnlyList<CompareChoice> Choices { get; private set; } = [];

    public CompareChoice? LeftChoice
    {
        get => isUpdatingChoices ? null : Find(left);
        set => Choose(value, isLeft: true);
    }

    public CompareChoice? RightChoice
    {
        get => isUpdatingChoices ? null : Find(right);
        set => Choose(value, isLeft: false);
    }

    /// <summary>목록에 없는 상대의 닉네임.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(FindCommand))]
    public partial string? NewName { get; set; }

    public string FindText => FindCommand.IsRunning ? "찾는 중" : CharacterComparison.FindText;

    /// <summary>닉네임으로 찾지 못한 까닭.</summary>
    [ObservableProperty]
    public partial string? FindError { get; private set; }

    /// <summary>목록이 비었을 때의 안내. 닉네임으로 상대를 넣을 수 있으면 null.</summary>
    [ObservableProperty]
    public partial Guide? EmptyGuide { get; private set; }

    /// <summary>캐릭터를 마저 고르라는 글. 둘을 골랐으면 null.</summary>
    [ObservableProperty]
    public partial string? PickText { get; private set; }

    /// <summary>받아 두지 않아 불러야 하는 수.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasMissing), nameof(HasDue), nameof(FetchText), nameof(KeyHint))]
    [NotifyCanExecuteChangedFor(nameof(FetchCommand))]
    public partial int MissingCount { get; private set; }

    /// <summary>받아 두었지만 다시 부를 만큼 오래된 수. 견줄 수 있을 때만 센다.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasDue), nameof(FetchText))]
    [NotifyCanExecuteChangedFor(nameof(FetchCommand))]
    public partial int StaleCount { get; private set; }

    public bool HasMissing => MissingCount > 0;

    /// <summary>부를 것이 있을 때만 버튼을 보인다.</summary>
    public bool HasDue => MissingCount + StaleCount > 0;

    public string FetchText => IsFetching ? "받는 중"
        : HasDue && !HasMissing ? CharacterComparison.RefreshText(StaleCount) : CharacterComparison.FetchText(MissingCount + StaleCount);

    /// <summary>키를 쓸 수 없어 받지 못하는 까닭. 받을 것이 없거나 받을 수 있으면 null.</summary>
    public string? KeyHint => !HasMissing ? null : access.KeyState switch
    {
        KeyState.Missing when !access.IsKeyless => "설정에서 API 키를 넣으면 받을 수 있습니다.",
        KeyState.Unavailable => "저장된 키를 읽지 못했습니다. 설정에서 키를 다시 저장해 보세요.",
        _ => null,
    };

    /// <summary>받지 못한 까닭.</summary>
    [ObservableProperty]
    public partial string? Failure { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FetchText))]
    [NotifyCanExecuteChangedFor(nameof(FetchCommand))]
    private partial bool IsFetching { get; set; }

    /// <summary>"가람의 전투력이 2배 높습니다". 전투력을 견줄 수 없으면 null.</summary>
    [ObservableProperty]
    public partial string? Headline { get; private set; }

    [ObservableProperty]
    public partial CompareName? LeftName { get; private set; }

    [ObservableProperty]
    public partial CompareName? RightName { get; private set; }

    /// <summary>두 캐릭터를 조회한 날이 다르다.</summary>
    [ObservableProperty]
    public partial bool HasOtherDays { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasResult))]
    public partial IReadOnlyList<CompareSection> Sections { get; private set; } = [];

    public bool HasResult => Sections.Count > 0;

    /// <summary>부위별 장비. 어느 쪽이든 장비를 받지 못했으면 null.</summary>
    [ObservableProperty]
    public partial CompareGear? Gear { get; private set; }

    private bool CanFetch => HasDue && !IsFetching && access.Viewer is not null;

    /// <summary>열 때와 목록이 바뀔 때 부른다. 왼쪽은 보던 캐릭터를 따라간다.</summary>
    /// <param name="active">보던 캐릭터의 ocid.</param>
    public Task ShowAsync(IReadOnlyList<SavedCharacter> characters, string? active)
    {
        if (Choices.Count > 0) added.UnionWith(characters.Where(character => character.Origin == CharacterOrigin.Manual && Find(character.Ocid) is null).Select(character => character.Ocid));
        List<CompareChoice> choices = [.. characters.Select(character => new CompareChoice(character.Ocid, $"{character.Name} · {character.World} Lv.{character.Level}"))];
        // 그대로인데 새로 놓으면 펼쳐 둔 목록이 닫힌다.
        if (!choices.SequenceEqual(Choices))
        {
            isUpdatingChoices = true;
            Choices = choices;
            isUpdatingChoices = false;
        }
        var isMoved = active != followed;
        followed = active;
        if (isMoved && active is not null && active != left && Find(left) is not null && added.Remove(active)) (right, isMoved) = (active, false);
        var next = ((isMoved ? null : Find(left)) ?? Find(active) ?? choices.FirstOrDefault())?.Ocid;
        // 견주던 상대를 보다가 돌아왔으면 둘의 자리를 바꿔 이어 견준다.
        var other = next == right ? left : right;
        (left, right) = (next, Find(other)?.Ocid);
        NotifyPicked();
        ShowGuide();
        return ReadAsync();
    }

    private CompareChoice? Find(string? ocid) => Choices.FirstOrDefault(choice => choice.Ocid == ocid);

    private void Choose(CompareChoice? choice, bool isLeft)
    {
        // 목록을 새로 놓는 동안 ComboBox 가 비우는 것은 사용자의 선택이 아니다.
        if (isUpdatingChoices || choice is null || choice.Ocid == (isLeft ? left : right)) return;
        if (isLeft) left = choice.Ocid;
        else right = choice.Ocid;
        NotifyPicked();
        _ = ReadAsync();
    }

    private void NotifyPicked()
    {
        OnPropertyChanged(nameof(LeftChoice));
        OnPropertyChanged(nameof(RightChoice));
    }

    private void ShowGuide() => EmptyGuide = Choices.Count > 0 || access.IsKeyless ? null : Guide.ForKey(access) ?? NoCharacters();

    private bool CanFind => access.Viewer is not null && CanAdd() && !string.IsNullOrWhiteSpace(NewName);

    /// <summary>찾은 캐릭터를 오른쪽에 둔다. 왼쪽이 비었으면 왼쪽이다. 이미 목록에 있으면 넥슨을 부르지 않는다.</summary>
    [RelayCommand(CanExecute = nameof(CanFind))]
    private async Task Find()
    {
        FindError = null;
        // 목록에 더하면 비어 있던 왼쪽이 먼저 채워진다.
        var isFirst = left is null;
        var (ocid, error) = await AddAsync(NewName!.Trim());
        FindError = error;
        if (ocid is null) return;
        NewName = null;
        if (isFirst) left = ocid;
        else right = ocid;
        NotifyPicked();
        await ReadAsync();
    }

    /// <summary>부를 것 하나.</summary>
    /// <param name="Resource">CharacterResource 가운데 하나.</param>
    /// <param name="FetchedAt">가진 것을 받은 때. 받지 않았으면 null 이다.</param>
    private sealed record Call(string Ocid, object Resource, DateTimeOffset? FetchedAt)
    {
        public bool IsStale(DateTimeOffset now, TimeSpan interval) => FetchedAt is { } at && (now - at).Duration() >= interval;

        public Task RefreshAsync(SnapshotLoader loader) => Resource switch
        {
            CharacterResource<CharacterBasic> basic => loader.RefreshAsync(basic, Ocid),
            CharacterResource<CharacterStat> stat => loader.RefreshAsync(stat, Ocid),
            CharacterResource<ItemEquipment> gear => loader.RefreshAsync(gear, Ocid),
            CharacterResource<HexaMatrix> hexa => loader.RefreshAsync(hexa, Ocid),
            _ => throw new InvalidOperationException(),
        };
    }

    /// <summary>받아 둔 것. 받지 않았거나 저장한 것을 풀지 못하면 null.</summary>
    private sealed record Saved(
        string Ocid, LatestSnapshot<CharacterBasic>? Basic, LatestSnapshot<CharacterStat>? Stat, LatestSnapshot<ItemEquipment>? Gear, LatestSnapshot<HexaMatrix>? Hexa)
    {
        /// <summary>부르는 차례다.</summary>
        public IEnumerable<Call> Calls =>
        [
            new(Ocid, CharacterResource.Basic, Basic?.FetchedAt), new(Ocid, CharacterResource.Stat, Stat?.FetchedAt),
            new(Ocid, CharacterResource.ItemEquipment, Gear?.FetchedAt), new(Ocid, CharacterResource.HexaMatrix, Hexa?.FetchedAt),
        ];

        /// <summary>견주는 것 가운데 가장 오래된 것을 받은 때.</summary>
        public DateTimeOffset? OldestAt => Calls.Min(call => call.FetchedAt)?.ToLocalTime();

        public CompareName? Name => Basic is null ? null : new(Basic.Value.Name, $"{OldestAt:M월 d일 HH:mm} 조회");

        public ComparedCharacter? Compared => Basic is null ? null : new(Basic.Value, Stat?.Value, Gear?.Value, Hexa?.Value);
    }

    private async Task<Saved> ReadSavedAsync(string ocid)
    {
        return await store.ReadLatestAsync(ocid, latest => new Saved(
            ocid, Leniently(() => latest.Latest(CharacterResource.Basic)), Leniently(() => latest.Latest(CharacterResource.Stat)),
            Leniently(() => latest.Latest(CharacterResource.ItemEquipment)), Leniently(() => latest.Latest(CharacterResource.HexaMatrix))));

        static T? Leniently<T>(Func<T?> read) where T : class
        {
            try
            {
                return read();
            }
            catch (Exception)
            {
                return null;
            }
        }
    }

    /// <summary>하루 한 번 갱신이 뒤에서 새로 받은 캐릭터를 견주고 있으면 다시 읽는다.</summary>
    public Task ReloadAsync(string ocid) => ocid == left || ocid == right ? ReadAsync() : Task.CompletedTask;

    /// <summary>받아 둔 것 가운데 부를 것을 다시 센다. 저장소도 읽지 않아 보고 있는 동안 가끔 불러도 된다.</summary>
    /// <param name="at">시험에서 시각을 정해 줄 때만 쓴다.</param>
    internal void Recount(DateTimeOffset? at = null)
    {
        var now = at ?? DateTimeOffset.UtcNow;
        List<Call> calls = [.. shown.SelectMany(saved => saved.Calls)];
        var missing = calls.Count(call => call.FetchedAt is null);
        // 아직 견줄 수 없으면 없는 것부터 받는다. 부를 수 없으면 오래된 것은 세지 않는다.
        var isComparing = missing == 0 || tried is not null && shown.All(saved => saved.Basic is not null);
        var interval = isComparing && access.Viewer is { } client ? SnapshotLoader.IntervalOf(client) : (TimeSpan?)null;
        due = [.. calls.Where(call => call.FetchedAt is null || interval is { } limit && call.IsStale(now, limit))];
        (MissingCount, StaleCount) = (missing, due.Count - missing);
        if (!due.Intersect(failed).Any()) Failure = null;
    }

    /// <summary>고른 둘의 받아 둔 것을 읽는다. 다 있으면 바로 견주고, 부를 것이 있으면 버튼에 수를 적는다.</summary>
    private async Task ReadAsync()
    {
        var version = ++reading;
        if (left is not { } a || right is not { } b || a == b)
        {
            shown = [];
            Recount();
            Show(null, null);
            PickText = Choices.Count < 2 ? CharacterComparison.NeedsTwo : left is not null && left == right ? CharacterComparison.Same : CharacterComparison.Empty;
            return;
        }
        PickText = null;
        var (mine, other) = (await ReadSavedAsync(a), await ReadSavedAsync(b));
        if (version != reading) return;
        if (tried != (a, b)) (tried, failed) = (null, []);
        shown = [mine, other];
        Recount();
        if (MissingCount == 0 || tried is not null) Show(mine, other);
        else Show(null, null);
    }

    private void Show(Saved? mine, Saved? other)
    {
        var comparison = mine?.Compared is { } a && other?.Compared is { } b ? CharacterComparison.Of(a, b) : null;
        Headline = comparison?.Headline;
        (LeftName, RightName) = comparison is null ? (null, null) : (mine!.Name, other!.Name);
        HasOtherDays = comparison is not null && mine!.OldestAt?.Date != other!.OldestAt?.Date;
        Sections = comparison is null ? [] : [.. comparison.Sections.Select(section => new CompareSection(section.Title, [.. section.Rows.Select(row => new CompareRow(row))]))];
        Gear = CompareGear.From(comparison?.Gear);
    }

    /// <summary>버튼에 센 것만 부른다. 그사이 다른 캐릭터를 골라도 누를 때의 둘을 받는다. 받지 못한 것은 먼저 있던 값이 남는다.</summary>
    [RelayCommand(CanExecute = nameof(CanFetch))]
    private async Task Fetch()
    {
        if (left is not { } a || right is not { } b || access.Viewer is not { } client) return;
        IsFetching = true;
        Failure = null;
        string? failure = null;
        List<Call> unreceived = [];
        try
        {
            var loader = new SnapshotLoader(client, store);
            var counted = due;
            // 화면을 연 뒤에 다른 곳에서 받았을 수 있어 다시 읽는다.
            Saved[] current = [await ReadSavedAsync(a), await ReadSavedAsync(b)];
            unreceived = [.. current.SelectMany(saved => saved.Calls).Intersect(counted)];
            foreach (var call in unreceived.ToList())
            {
                try
                {
                    await call.RefreshAsync(loader);
                    unreceived.Remove(call);
                }
                catch (Exception error)
                {
                    // 키를 지우거나 바꿔 끊긴 것은 키의 안내가 말한다.
                    if (access.Viewer != client) break;
                    failure ??= ErrorMessage.For(error);
                    // 그 캐릭터의 그 자료에만 생긴 일이면 나머지는 마저 받는다.
                    if (!SnapshotLoader.IsLimitedToCharacter(error)) break;
                }
            }
        }
        finally
        {
            IsFetching = false;
        }
        if (left == a && right == b)
        {
            (tried, failed) = ((a, b), unreceived);
            Failure = failure is null ? null : $"다 받지 못했습니다. {failure}";
        }
        await ReadAsync();
        Received?.Invoke();
    }
}
