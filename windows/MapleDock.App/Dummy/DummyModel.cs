using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MapleDock.App.Potions;
using MapleDock.App.Settings;
using MapleDock.App.Shared;
using MapleDock.Core.Bosses;
using MapleDock.Core.Models;
using MapleDock.Core.Storage;
using MapleDock.Core.Sync;

namespace MapleDock.App.Dummy;

internal sealed record DummyCharacterChoice(string Ocid, string Label)
{
    /// <summary>화면 읽기가 칸의 값으로 읽는다.</summary>
    public override string ToString() => Label;
}

/// <summary>노도핑으로 잰 허수딜을 캐릭터마다 하나 적어 둔다. 다른 화면으로 옮겨 가도 저장이 이어지도록 앱에서 하나만 둔다.</summary>
/// <remarks>넥슨은 저장하거나 받기를 누를 때만 부른다. 받는 규칙과 글은 웹의 dummy-damage.js 와 같다.</remarks>
internal sealed partial class DummyModel : ObservableObject
{
    public static string StorageText { get; } = DummyDamageText.Storage("이 기기");

    private readonly ApiAccess access;
    private readonly SnapshotStore store;
    private readonly AppSettings settings;
    /// <summary>고른 캐릭터. 저장소에서 읽는 동안에는 칸의 글자가 앞 캐릭터의 것이다.</summary>
    private string? chosen;
    /// <summary>마지막으로 따라간, 보던 캐릭터.</summary>
    private string? followed;
    private SavedDummy? record;
    /// <summary>마지막으로 지운 기록. 같은 글자로 다시 저장하면 측정한 날과 그때의 스탯까지 되돌린다.</summary>
    private (string Ocid, SavedDummy Record)? removed;
    private Received received = new(null, null);
    /// <summary>받다가 실패한 것이 스탯인지. 다른 화면에서 받으면 까닭을 지운다.</summary>
    private bool isStatFailed;
    /// <summary>받지 못한 까닭을 붙인 상태 줄(Text)과, 받지 못한 것이 스탯인지, 나중에 받으면 그 대신 남길 글(Kept).</summary>
    private (string Text, bool IsStat, string Kept)? lacking;
    /// <summary>물약 칸에 마지막으로 넣은 것. 그대로면 다시 넣지 않아 방금 뜬 꺼짐 알림이 남는다.</summary>
    private (DummyState? State, string? Receive, string? Hint)? pickerShown;
    /// <summary>저장소를 읽을 때마다 오른다. 늦게 온 앞의 답을 버린다.</summary>
    private int reading;
    /// <summary>목록을 새로 놓는 중. 그동안은 고른 것이 없다고 해야 ComboBox 의 칸이 비지 않는다(CompareModel).</summary>
    private bool isUpdatingChoices;
    private bool isFilling;

    public DummyModel(ApiAccess access, SnapshotStore store, AppSettings settings)
    {
        this.access = access;
        this.store = store;
        this.settings = settings;
        Picker = new PotionPickerModel(settings, DummyDoping.PotionRules, DummyDoping.PotionSource, Show) { ReceiveCommand = ReceiveCommand };
        access.PropertyChanged += (_, _) =>
        {
            Failure = null;
            ShowGuide();
            Show();
            NotifyCommands();
        };
    }

    /// <summary>개요 보기를 누른 캐릭터를 연다.</summary>
    public Action<string>? OpenOverview { get; init; }

    /// <summary>기록을 저장하거나 지운 캐릭터를 알린다. 저장소에 쓴 뒤 화면 스레드에서 부른다.</summary>
    public Action<string>? Changed { get; init; }

    /// <summary>키가 있는데 목록이 비었을 때의 안내.</summary>
    public Func<Guide> NoCharacters { get; init; } = () => new Guide("캐릭터가 없습니다");

    public PotionPickerModel Picker { get; }

    [ObservableProperty]
    public partial IReadOnlyList<DummyCharacterChoice> Choices { get; private set; } = [];

    public DummyCharacterChoice? SelectedChoice
    {
        get => isUpdatingChoices ? null : Choices.FirstOrDefault(choice => choice.Ocid == chosen);
        set
        {
            // 목록을 새로 놓는 동안 ComboBox 가 비우는 것은 사용자의 선택이 아니다.
            if (isUpdatingChoices || value is null || value.Ocid == chosen) return;
            _ = ChooseAsync(value.Ocid);
        }
    }

    [ObservableProperty]
    public partial string? Damage { get; set; }

    [ObservableProperty]
    public partial string? Time { get; set; }

    /// <summary>저장한 결과나 저장해 둔 것. 칸을 고치면 비운다.</summary>
    [ObservableProperty]
    public partial string? Status { get; private set; }

    [ObservableProperty]
    public partial bool HasRecord { get; private set; }

    /// <summary>두 칸이 모두 비었다.</summary>
    [ObservableProperty]
    public partial bool IsBlank { get; private set; } = true;

    [ObservableProperty]
    public partial string? ReadText { get; private set; }

    /// <summary>노도핑의 초당 데미지. 다 읽히지 않았으면 null.</summary>
    [ObservableProperty]
    public partial string? PerSecondText { get; private set; }

    /// <summary>저장한 기록을 바로 앞에 잰 것과 견준 한 줄.</summary>
    [ObservableProperty]
    public partial string? ChangeText { get; private set; }

    [ObservableProperty]
    public partial string? DopingText { get; private set; }

    [ObservableProperty]
    public partial string? BasisText { get; private set; }

    [ObservableProperty]
    public partial string? ExcludedText { get; private set; }

    /// <summary>적은 것을 쓸 수 없는 까닭. 여럿이면 줄을 바꾼다.</summary>
    [ObservableProperty]
    public partial string? ProblemText { get; private set; }

    /// <summary>켠 물약을 모두 먹으면 늘어나는 정도.</summary>
    [ObservableProperty]
    public partial string? TotalText { get; private set; }

    /// <summary>받기를 눌렀다가 받지 못한 까닭.</summary>
    [ObservableProperty]
    public partial string? Failure { get; private set; }

    /// <summary>적을 캐릭터가 없을 때의 안내. 있으면 null.</summary>
    [ObservableProperty]
    public partial Guide? EmptyGuide { get; private set; }

    /// <summary>고른 캐릭터의 기록을 칸에 채우기 전이다. 그 전에 저장하면 앞 캐릭터의 글자가 저장된다.</summary>
    private bool IsReading
    {
        get;
        set
        {
            field = value;
            NotifyCommands();
        }
    }

    /// <summary>저장하거나 받거나 지우는 중이다. 한 번에 하나만 한다.</summary>
    private bool IsWorking
    {
        get;
        set
        {
            field = value;
            NotifyCommands();
        }
    }

    private bool CanWork => chosen is not null && !IsReading && !IsWorking;

    private bool CanReceive => CanWork && access.Viewer is not null;

    private DummyEntry Entry => new(Damage ?? "", Time ?? "");

    /// <summary>열 때와 목록이 바뀔 때 부른다. 잇달아 와도 마지막 것만 남고, 적던 글자는 지우지 않는다.</summary>
    /// <param name="active">보던 캐릭터의 ocid.</param>
    public Task ShowAsync(IReadOnlyList<SavedCharacter> characters, string? active)
    {
        List<DummyCharacterChoice> choices = [.. characters.Select(character => new DummyCharacterChoice(character.Ocid, $"{character.Name} · {character.World} Lv.{character.Level}"))];
        var isMoved = active != followed;
        followed = active;
        var next = (isMoved ? null : Find(chosen)) ?? Find(active) ?? choices.FirstOrDefault();
        // 그대로인데 새로 놓으면 펼쳐 둔 목록이 닫힌다.
        if (!choices.SequenceEqual(Choices))
        {
            isUpdatingChoices = true;
            Choices = choices;
            isUpdatingChoices = false;
            OnPropertyChanged(nameof(SelectedChoice));
        }
        ShowGuide();
        return ChooseAsync(next?.Ocid);

        DummyCharacterChoice? Find(string? ocid) => choices.Find(choice => choice.Ocid == ocid);
    }

    /// <summary>캐릭터를 고르고 저장소의 것을 읽는다. 같은 캐릭터이고 기록도 그대로면 적던 글자를 둔다.</summary>
    private async Task ChooseAsync(string? ocid)
    {
        var isSame = ocid == chosen;
        if (!isSame)
        {
            chosen = ocid;
            IsReading = true;
            OnPropertyChanged(nameof(SelectedChoice));
        }
        var version = ++reading;
        var (saved, latest) = ocid is null ? (null, new Received(null, null)) : await ReadAsync(ocid);
        if (version != reading) return;
        received = latest;
        if (IsReading || saved != record) Fill(saved);
        // 다른 화면에서 받았으면 지난 일이다.
        if (received.Has(isStatFailed)) Failure = null;
        if (lacking is { } noted && Status == noted.Text && received.Has(noted.IsStat)) Status = noted.Kept;
        // 켠 물약은 다른 화면에서도 바뀌고, 다시 열었으면 지난 알림을 지운다.
        pickerShown = null;
        Show();
        IsReading = false;
    }

    private void Fill(SavedDummy? saved)
    {
        SetRecord(saved);
        isFilling = true;
        (Damage, Time) = (saved?.Entry.Damage, saved?.Entry.Time);
        isFilling = false;
        Status = saved is null ? null : $"{DummyDamageModel.DayText(saved.Date, GameDate.Containing(DateTimeOffset.UtcNow))}에 측정한 기록이 저장되어 있습니다.";
        Failure = null;
    }

    private void SetRecord(SavedDummy? saved)
    {
        record = saved;
        HasRecord = saved is not null;
    }

    partial void OnDamageChanged(string? value) => OnEdited();

    partial void OnTimeChanged(string? value) => OnEdited();

    private void OnEdited()
    {
        if (isFilling) return;
        Status = null;
        Show();
    }

    /// <summary>받아 둔 스탯과 장비. 받지 않았거나 저장한 것을 풀지 못하면 null.</summary>
    private sealed record Received(LatestSnapshot<CharacterStat>? Stat, LatestSnapshot<ItemEquipment>? Gear)
    {
        /// <summary>받은 지 오래된 것은 뺀다. 새로 잰 값에 그대로 쓰면 그사이 장비를 올렸을 때 옛 전투력이 잰 때의 것으로 남는다.</summary>
        public Received Recent(DateTimeOffset now, TimeSpan interval)
        {
            return new(IsRecent(Stat?.FetchedAt) ? Stat : null, IsRecent(Gear?.FetchedAt) ? Gear : null);

            bool IsRecent(DateTimeOffset? at) => at is { } fetched && (now - fetched).Duration() < interval;
        }

        /// <param name="kept">같은 측정의 기록에 있는 스탯. 모자란 공격력%만 채운다.</param>
        public DummyState? StateWith(DummyState? kept)
        {
            var state = Stat is { } stat ? DummyState.From(stat.Value, Gear?.Value) : null;
            return kept?.Fill(state?.Damage?.AttackPercent) ?? state;
        }

        public bool Has(bool isStat) => isStat ? Stat is not null : Gear is not null;

        public bool LacksStat(DummyState? state) => Stat is null && IsPartial(state);

        public bool LacksGear(DummyState? state) => Gear is null && IsPartial(state);

        private static bool IsPartial(DummyState? state) => state is null or { Damage.AttackPercent: null };
    }

    /// <summary>하나가 깨졌다고 다른 것까지 다시 받지 않게 따로 푼다. 압축이 깨진 것과 JSON 이 틀린 것은 오류의 종류가 다르다.</summary>
    private async Task<(SavedDummy? Record, Received Received)> ReadAsync(string ocid)
    {
        return await store.ReadLatestAsync(ocid, latest => (
            Leniently(latest.Dummy), new Received(Leniently(() => latest.Latest(CharacterResource.Stat)), Leniently(() => latest.Latest(CharacterResource.ItemEquipment)))));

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

    /// <summary>피해량과 시간이 그대로면 같은 측정이라, 다시 저장해도 측정한 날과 그때의 스탯을 둔다. 방금 지운 것도 같다.</summary>
    private SavedDummy? Measured(DummyEntry entry) => Same(entry) is { State: not null } saved ? saved : null;

    private SavedDummy? Same(DummyEntry entry) =>
        (record ?? (removed is { } last && last.Ocid == chosen ? last.Record : null)) is { } saved && saved.Entry == entry ? saved : null;

    /// <summary>적은 것과 받아 둔 것으로 결과를 다시 셈한다. 저장소도 넥슨도 부르지 않는다.</summary>
    private void Show()
    {
        var entry = Entry;
        var state = received.StateWith(Measured(entry)?.State);
        var measured = entry.Record(state);
        var picked = settings.PickedPotions;
        var doping = new DummyDoping(picked, state);
        IsBlank = entry.IsBlank;
        ReadText = entry.ReadText;
        PerSecondText = measured is null ? null : new DummyDamageModel(measured).PerSecondText;
        ChangeText = record?.Entry == entry ? record.ChangeText(GameDate.Containing(DateTimeOffset.UtcNow)) : null;
        DopingText = measured is null ? null
            // 받을 수도 없는데 저장하면 받는다고 적지 않는다.
            : state is null && access.Viewer is null && picked.Count > 0 ? DummyDoping.NoState
            : doping.Text(measured.PerSecond);
        BasisText = measured is null || doping.TotalText is null ? null : doping.AttackPercentText;
        ExcludedText = measured is null ? null : doping.ExcludedText;
        ProblemText = entry.Problems is { Count: > 0 } problems ? string.Join('\n', problems) : null;
        TotalText = doping.TotalText;

        var (lacksStat, lacksGear) = (received.LacksStat(state), received.LacksGear(state));
        var receive = lacksStat || lacksGear ? $"{(lacksStat ? "스탯" : "장비")} 받기 · 호출 {(lacksStat && lacksGear ? 2 : 1)}건" : null;
        var hint = receive is null ? null : KeyReason(lacksStat);
        if (pickerShown == (state, receive, hint)) return;
        pickerShown = (state, receive, hint);
        Picker.Show(doping.GainOf, doping.GainNote, doping.AttackPercentText, hint, receive);
    }

    private void ShowGuide() => EmptyGuide = Choices.Count > 0 ? null
        : access.IsKeyless ? new Guide("캐릭터가 없습니다", "허수딜 기록은 캐릭터를 먼저 찾아야 쓸 수 있습니다.")
        : Guide.ForKey(access) ?? NoCharacters();

    private void NotifyCommands()
    {
        SaveCommand.NotifyCanExecuteChanged();
        ReceiveCommand.NotifyCanExecuteChanged();
        RemoveCommand.NotifyCanExecuteChanged();
    }

    /// <summary>키를 쓸 수 없어 받지 못하는 까닭. 키를 읽는 중이거나, 쓸 수 있거나, 키 없이 받을 수 있으면 null.</summary>
    private string? KeyReason(bool lacksStat) => access.KeyState switch
    {
        KeyState.Missing when !access.IsKeyless => $"설정에서 API 키를 넣으면 {(lacksStat ? "스탯을" : "장비를")} 받을 수 있습니다.",
        KeyState.Unavailable => "저장된 키를 읽지 못했습니다. 설정에서 키를 다시 저장해 보세요.",
        _ => null,
    };

    /// <summary>받지 못한 것과 까닭. 키를 쓸 수 없는 것이면 까닭이 null 일 수 있다.</summary>
    /// <param name="IsKeyLost">키가 없거나 받는 사이에 바뀌었다.</param>
    private sealed record Lack(bool IsStat, string? Reason, bool IsKeyLost);

    /// <summary>없는 것만 부른다. 스탯을 받지 못하면 장비는 부르지 않는다. 다 받았으면 null.</summary>
    /// <param name="usable">다시 받지 않아도 되는 것.</param>
    /// <param name="kept">같은 측정의 기록에 있는 스탯.</param>
    private async Task<Lack?> ReceiveAsync(string ocid, Received usable, DummyState? kept)
    {
        var state = usable.StateWith(kept);
        var (lacksStat, lacksGear) = (usable.LacksStat(state), usable.LacksGear(state));
        if (!lacksStat && !lacksGear) return null;
        if (access.Viewer is not { } client) return new Lack(lacksStat, KeyReason(lacksStat), true);
        var loader = new SnapshotLoader(client, store);
        var isStat = lacksStat;
        try
        {
            if (lacksStat) await loader.RefreshAsync(CharacterResource.Stat, ocid);
            isStat = false;
            if (lacksGear) await loader.RefreshAsync(CharacterResource.ItemEquipment, ocid);
            return null;
        }
        catch (Exception error)
        {
            return access.Viewer == client ? new Lack(isStat, ErrorMessage.For(error), false) : new Lack(isStat, KeyReason(isStat), true);
        }
    }

    /// <summary>저장하지 않고 물약마다의 숫자만 본다.</summary>
    [RelayCommand(CanExecute = nameof(CanReceive))]
    private Task Receive() => WorkAsync(async ocid =>
    {
        Failure = null;
        var kept = Measured(Entry)?.State;
        // 화면을 연 뒤에 다른 곳에서 받았을 수 있다.
        var (_, latest) = await ReadAsync(ocid);
        var lack = await ReceiveAsync(ocid, latest, kept);
        if (ocid != chosen) return;
        await ChooseAsync(ocid);
        // 키를 쓸 수 없는 까닭은 물약 칸이 적는다.
        if (ocid != chosen || lack is null or { IsKeyLost: true }) return;
        isStatFailed = lack.IsStat;
        Failure = $"{(lack.IsStat ? "스탯을" : "장비를")} 받지 못했습니다. {lack.Reason}";
    });

    /// <summary>스탯과 장비 가운데 없는 것만 부른다. 새로 잰 값이면 오래된 것도 다시 부른다. 받지 못해도 저장한다.</summary>
    [RelayCommand(CanExecute = nameof(CanWork))]
    private Task Save() => WorkAsync(async ocid =>
    {
        var entry = Entry;
        if (entry.Record(null) is null)
        {
            Status = entry.Damage.Length > 0 && entry.Time.Length > 0 ? "적은 것을 확인해 주세요." : "총 피해량과 측정 시간을 적어 주세요.";
            return;
        }
        Status = "저장하는 중";
        var (kept, last) = (Measured(entry), record ?? Same(entry));
        var lack = await ReceiveAsync(ocid, await UsableAsync(), kept?.State);
        var today = GameDate.Containing(DateTimeOffset.UtcNow);
        var saved = new SavedDummy(entry, kept?.Date ?? today, (await UsableAsync()).StateWith(kept?.State)) { Previous = last?.PreviousFor(entry, today) };
        var isSaved = await TryAsync(() => store.SaveDummyAsync(ocid, saved));
        if (isSaved)
        {
            removed = null;
            Changed?.Invoke(ocid);
        }
        if (ocid != chosen) return;
        // 저장하는 동안 고친 글자를 지우지 않게, 이미 아는 기록으로 둔다.
        if (isSaved) SetRecord(saved);
        await ChooseAsync(ocid);
        if (ocid != chosen) return;
        Status = !isSaved ? "이 기기에 저장하지 못했습니다. 잠시 뒤 다시 눌러 주세요."
            : Entry != entry ? "저장하는 동안 고친 값은 저장하지 않았습니다. 다시 저장해 주세요."
            : string.Join(' ', new[] { "저장했습니다.", LackText(lack, saved.State), lack?.Reason }.OfType<string>());
        // 전에 받은 것이 있으면 새로 받지 못한 것이라, 다시 열어도 까닭이 그대로다.
        lacking = isSaved && lack is not null && Entry == entry && !received.Has(lack.IsStat)
            ? (Status, lack.IsStat, saved.State is null ? $"저장했습니다. {LackText(lack, null)}" : "저장했습니다.") : null;

        async Task<Received> UsableAsync()
        {
            var (_, latest) = await ReadAsync(ocid);
            return kept is null ? latest.Recent(DateTimeOffset.UtcNow, access.Viewer is { } client ? SnapshotLoader.IntervalOf(client) : SnapshotLoader.UpdateInterval) : latest;
        }
    });

    /// <summary>저장은 했지만 받지 못한 것이 있을 때, 그래서 무엇이 달라졌는지.</summary>
    private string? LackText(Lack? lack, DummyState? state) =>
        lack is null ? null
        : state is null ? "전투력은 함께 저장하지 못했습니다."
        : received.Gear is null ? "장비의 공격력%는 받지 못해 가정한 값으로 계산했습니다."
        : "장비를 새로 받지 못해 전에 받은 공격력%로 계산했습니다.";

    /// <summary>칸에 적힌 것과 지운 기록을 남겨, 잘못 눌렀으면 다시 저장할 수 있다.</summary>
    [RelayCommand(CanExecute = nameof(CanWork))]
    private Task Remove() => WorkAsync(async ocid =>
    {
        if (record is not { } old) return;
        var isRemoved = await TryAsync(() => store.RemoveDummyAsync(ocid));
        if (isRemoved)
        {
            removed = (ocid, old);
            Changed?.Invoke(ocid);
        }
        if (ocid != chosen) return;
        if (isRemoved) SetRecord(null);
        Status = isRemoved ? "기록을 지웠습니다." : "기록을 지우지 못했습니다. 잠시 뒤 다시 눌러 주세요.";
        Show();
    });

    /// <summary>저장, 받기, 지우기는 한 번에 하나만 한다. 그사이 다른 캐릭터를 골라도 누를 때의 캐릭터에 하고, 고른 캐릭터의 화면은 둔다.</summary>
    private async Task WorkAsync(Func<string, Task> run)
    {
        if (chosen is not { } ocid) return;
        IsWorking = true;
        try
        {
            await run(ocid);
        }
        finally
        {
            IsWorking = false;
        }
    }

    private static async Task<bool> TryAsync(Func<Task> write)
    {
        try
        {
            await write();
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    [RelayCommand]
    private void ShowOverview()
    {
        if (chosen is { } ocid) OpenOverview?.Invoke(ocid);
    }
}
