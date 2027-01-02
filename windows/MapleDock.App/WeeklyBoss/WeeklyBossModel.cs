using Avalonia.Collections;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MapleDock.App.Characters;
using MapleDock.App.Settings;
using MapleDock.App.Shared;
using MapleDock.Core.Models;
using MapleDock.Core.OpenApi;
using MapleDock.Core.Storage;
using MapleDock.Core.Sync;

namespace MapleDock.App.WeeklyBoss;

/// <summary>고른 캐릭터 한 명의 줄.</summary>
internal sealed record WeeklyBossRow(SavedCharacter Character, WeeklyBossStatus Status)
{
    public string Affiliation => $"{Character.World} · Lv.{Character.Level}";
    public string AccessibleName => string.Join(", ", new[]
    {
        Character.Name, Character.World, $"레벨 {Character.Level}", Status.CountText is { } count ? $"{WeeklyBossText.CountName} {count}" : null, Status.RemainingText, Status.LeftText, Status.Note, Status.MonthlyText, Status.AttemptText, Status.FetchedText,
    }.Where(text => !string.IsNullOrEmpty(text)));
}

/// <summary>고르는 칸의 캐릭터 한 명.</summary>
internal sealed partial class WeeklyBossChoice(SavedCharacter character, bool isPicked, Action<WeeklyBossChoice> changed) : ObservableObject
{
    public SavedCharacter Character { get; } = character;
    public string LevelText => $"Lv.{Character.Level}";

    public bool IsPicked
    {
        get;
        set
        {
            if (SetProperty(ref field, value)) changed(this);
        }
    } = isPicked;
}

internal sealed record WeeklyBossWorldTab(WorldItem World, bool IsSelected)
{
    public string AccessibleName => World.AccessibleName + (IsSelected ? ", 선택됨" : "");
}

/// <summary>고른 캐릭터들에게 이번 주에 남은 보스. 다른 화면으로 옮겨 가도 받기가 이어지도록 앱에서 하나만 둔다.</summary>
internal sealed partial class WeeklyBossModel : ObservableObject
{
    private readonly ApiAccess access;
    private readonly SnapshotStore store;
    private readonly AppSettings settings;
    private readonly Dictionary<string, LatestSnapshot<CharacterScheduler>> schedules = [];
    /// <summary>마지막으로 받아 보았지만 새것을 저장하지 못한 캐릭터.</summary>
    private readonly Dictionary<string, (WeeklyBossAttempt Result, DateTimeOffset At)> attempts = [];
    private IReadOnlyList<WorldItem> worlds = [];
    /// <summary>고를 수 있는 캐릭터. 일정은 키를 발급받은 계정의 것만 와서 닉네임으로 더한 캐릭터는 뺀다.</summary>
    private IReadOnlyList<SavedCharacter> characters = [];
    /// <summary>골라 둔 월드의 이름. 비어 있으면 전체.</summary>
    private string world = "";
    private CancellationTokenSource? cancellation;

    /// <summary>줄을 눌러 연 캐릭터. 돌아온 화면이 그 줄로 가고 지운다.</summary>
    internal string? Opened { get; set; }

    /// <summary>저장된 일정을 읽는 일. 끝나면 줄이 다 놓여 있다.</summary>
    internal Task Loading { get; private set; } = Task.CompletedTask;

    public WeeklyBossModel(ApiAccess access, SnapshotStore store, AppSettings settings)
    {
        this.access = access;
        this.store = store;
        this.settings = settings;
        access.PropertyChanged += (_, _) =>
        {
            // 키를 지우면 고른 것도 지워진다.
            Notice = null;
            BuildChoices();
            Show();
        };
    }

    /// <summary>고른 캐릭터의 줄. 받는 동안에는 받은 줄만 바꿔 끼운다.</summary>
    public AvaloniaList<WeeklyBossRow> Rows { get; } = [];

    /// <summary>줄의 결정을 모두 더한 숫자 셋. 이번 주의 보스를 아는 캐릭터가 없으면 비운다.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<StatTile> Tiles { get; private set; } = [];

    /// <summary>숫자에 들지 못한 캐릭터가 있을 때의 글. 없으면 null.</summary>
    [ObservableProperty]
    public partial string? PartlyCountedText { get; private set; }

    [ObservableProperty]
    public partial IReadOnlyList<WeeklyBossWorldTab> Worlds { get; private set; } = [];

    /// <summary>고르는 칸. 접어 두면 비운다.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<WeeklyBossChoice> Choices { get; private set; } = [];

    /// <summary>고르는 칸을 펼쳤는지. 아무도 고르지 않았으면 펼치고, 받기를 누르면 접는다.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PickToggleText))]
    public partial bool IsPicking { get; private set; }

    public string PickToggleText => IsPicking ? WeeklyBossText.PickClose : WeeklyBossText.PickOpen;

    [ObservableProperty]
    public partial string PickedText { get; private set; } = "";

    /// <summary>닉네임으로 더한 캐릭터가 있는지. 고르는 칸에 나오지 않는 까닭을 적는다.</summary>
    [ObservableProperty]
    public partial bool HasManual { get; private set; }

    [ObservableProperty]
    public partial string FetchText { get; private set; } = "";

    /// <summary>부를 것이 있을 때만 받기를 주요 버튼으로 보인다. 없어도 누르면 까닭을 알린다.</summary>
    [ObservableProperty]
    public partial bool HasDue { get; private set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(FetchCommand))]
    public partial bool CanFetch { get; private set; }

    [ObservableProperty]
    public partial bool IsFetching { get; private set; }

    [ObservableProperty]
    public partial int Finished { get; private set; }

    [ObservableProperty]
    public partial int Total { get; private set; } = 1;

    [ObservableProperty]
    public partial string ProgressText { get; private set; } = "";

    /// <summary>멈추거나 받지 못한 까닭. 다시 받거나 고른 것, 키를 바꿀 때까지 남긴다.</summary>
    [ObservableProperty]
    public partial string? Notice { get; private set; }

    /// <summary>줄과 고르는 칸 대신 보일 안내. 보일 것이 있으면 null.</summary>
    [ObservableProperty]
    public partial Guide? EmptyGuide { get; private set; }

    /// <summary>키가 있는데 목록이 비었을 때의 안내.</summary>
    public Func<Guide> NoCharacters { get; init; } = () => new Guide("캐릭터가 없습니다");

    private IEnumerable<SavedCharacter> Picked => characters.Where(character => settings.WeeklyBossPicks.Contains(character.Ocid));

    /// <summary>캐릭터 목록이 바뀌었다. 숨긴 캐릭터는 들어 있지 않다.</summary>
    public void Update(IReadOnlyList<WorldItem> worlds, IReadOnlyList<SavedCharacter> characters)
    {
        this.characters = [.. characters.Where(character => character.Origin == CharacterOrigin.Account)];
        HasManual = this.characters.Count < characters.Count;
        List<WorldItem> counted =
        [
            .. worlds.Select(item => item with { Count = this.characters.Count(character => IsIn(item, character)) })
                .Where(item => item.Count > 0)
                .OrderByDescending(item => item.Count).ThenBy(item => item.Name, StringComparer.Ordinal),
        ];
        // 닉네임으로 더한 캐릭터의 월드가 빠져 한 월드만 남으면 전체와 같다.
        if (counted.Count == 2 && worlds.Count > 2) counted.RemoveAt(0);
        this.worlds = counted;
        BuildChoices();
        Show();
    }

    /// <summary>화면을 열 때와 창으로 돌아왔을 때 부른다. 넥슨은 부르지 않고 저장된 일정만 읽는다.</summary>
    public Task LoadAsync() => Loading = ReadAllAsync();

    private async Task ReadAllAsync()
    {
        foreach (var character in characters) await ReadAsync(character.Ocid);
        if (!Picked.Any() && !IsPicking) TogglePicking();
        Show();
    }

    private async Task ReadAsync(string ocid)
    {
        try
        {
            if (await store.LatestAsync(CharacterResource.Scheduler, ocid) is { } saved) Keep(ocid, saved);
        }
        catch (Exception)
        {
            // 읽지 못한 것은 받지 않은 것으로 보인다. 받으면 덮어쓴다.
        }
    }

    [RelayCommand]
    private void TogglePicking()
    {
        IsPicking = !IsPicking;
        BuildChoices();
    }

    [RelayCommand]
    private void SelectWorld(string name)
    {
        world = name;
        BuildChoices();
    }

    /// <summary>보고 있는 월드의 캐릭터를 한꺼번에 고르거나 뺀다.</summary>
    [RelayCommand]
    private void PickAll(bool isPicked)
    {
        foreach (var choice in Choices)
        {
            if (isPicked) settings.WeeklyBossPicks.Add(choice.Character.Ocid);
            else settings.WeeklyBossPicks.Remove(choice.Character.Ocid);
        }
        PicksChanged();
        foreach (var choice in Choices) choice.IsPicked = isPicked;
    }

    [RelayCommand(CanExecute = nameof(CanFetch))]
    private async Task Fetch()
    {
        if (access.Client is not { } client) return;
        Notice = null;
        Show();
        var due = Due(DateTimeOffset.UtcNow);
        if (due.Count == 0)
        {
            Notice = NoticeList.StillRecent;
            return;
        }
        if (IsPicking) TogglePicking();
        (Finished, Total, ProgressText) = (0, due.Count, WeeklyBossText.Progress(0, due.Count));
        IsFetching = true;
        Show();
        using var current = cancellation = new CancellationTokenSource();
        string? notice = null;
        try
        {
            var loader = new SnapshotLoader(client, store);
            var failed = 0;
            foreach (var ocid in due)
            {
                // 그사이 일정 탭이나 하루 한 번 갱신이 받았으면 또 부르지 않는다.
                await ReadAsync(ocid);
                if (IsDue(ocid, DateTimeOffset.UtcNow) && !await FetchAsync(loader, ocid, current.Token)) failed++;
                Finished++;
                ProgressText = WeeklyBossText.Progress(Finished, Total);
                ShowOne(ocid);
            }
            if (failed > 0) notice = WeeklyBossText.PartlyFailed(failed);
        }
        catch (OperationCanceledException)
        {
            notice = WeeklyBossText.Stopped;
        }
        catch (OpenApiException error) when (error.Failure == OpenApiFailure.DailyLimitReached)
        {
            notice = WeeklyBossText.DailyLimit;
        }
        catch (Exception error)
        {
            notice = $"{ErrorMessage.For(error)} {WeeklyBossText.StoppedByError}";
        }
        cancellation = null;
        IsFetching = false;
        // 그사이 키를 지우거나 바꿨으면 이어서 받을 것이 없다.
        if (access.Client == client) Notice = notice;
        Show();
    }

    [RelayCommand]
    private void Stop() => cancellation?.Cancel();

    /// <summary>한 명의 일정을 받는다. 그 캐릭터만의 오류면 적어 두고 false, 계속해도 소용없는 오류면 던진다.</summary>
    private async Task<bool> FetchAsync(SnapshotLoader loader, string ocid, CancellationToken cancellation)
    {
        var at = DateTimeOffset.UtcNow;
        // 접속하지 않은 날에는 비어 올 수 있다. 이번 주에 받아 둔 것은 지우지 않는다.
        var keepsContent = schedules.TryGetValue(ocid, out var before) && WeeklyBossStatus.IsThisWeek(before.FetchedAt, at);
        try
        {
            await loader.RefreshAsync(CharacterResource.Scheduler, ocid, cancellation, CallPriority.Background, keepsContent);
            var saved = await store.LatestAsync(CharacterResource.Scheduler, ocid);
            if (saved is null || saved.FetchedAt == before?.FetchedAt)
            {
                attempts[ocid] = (WeeklyBossAttempt.Empty, at);
                return true;
            }
            attempts.Remove(ocid);
            Keep(ocid, saved);
            return true;
        }
        catch (Exception error) when (SnapshotLoader.IsLimitedToCharacter(error))
        {
            attempts[ocid] = (WeeklyBossAttempt.Failed, at);
            return false;
        }
    }

    private List<string> Due(DateTimeOffset now) => [.. Picked.Select(character => character.Ocid).Where(ocid => IsDue(ocid, now))];

    /// <summary>받아야 하는지. 일정은 자정에 새로 시작하므로 날이 바뀌었으면 15분이 안 됐어도 받는다.</summary>
    private bool IsDue(string ocid, DateTimeOffset now)
    {
        return !(schedules.TryGetValue(ocid, out var saved) && IsRecent(saved.FetchedAt))
            && !(attempts.TryGetValue(ocid, out var attempt) && attempt.Result == WeeklyBossAttempt.Empty && IsRecent(attempt.At));

        bool IsRecent(DateTimeOffset at) => (now - at).Duration() < SnapshotLoader.UpdateInterval && GameDate.Containing(at) == GameDate.Containing(now);
    }

    /// <summary>일정 탭이나 하루 한 번 갱신이 더 새것을 받았을 수 있어, 새것만 들고 있는다. 일정 탭에서 새로고침한 것이 비거나 줄었어도 이번 주에 받아 둔 것은 지우지 않는다.</summary>
    private void Keep(string ocid, LatestSnapshot<CharacterScheduler> saved)
    {
        // 앞선 시계로 받아 시각이 앞날인 것은 견줄 수 없어 저장된 것으로 바꾼다.
        if (schedules.TryGetValue(ocid, out var known) && known.FetchedAt >= saved.FetchedAt && known.FetchedAt <= DateTimeOffset.UtcNow) return;
        if (known?.Value is { IsEmpty: false, IsReduced: false } && saved.Value is { IsEmpty: true } or { IsReduced: true }
            && WeeklyBossStatus.IsThisWeek(known.FetchedAt, saved.FetchedAt))
        {
            if (attempts.GetValueOrDefault(ocid).At < saved.FetchedAt) attempts[ocid] = (WeeklyBossAttempt.Empty, saved.FetchedAt);
        }
        else
        {
            schedules[ocid] = saved;
        }
    }

    private void OnPicked(WeeklyBossChoice choice)
    {
        // 한꺼번에 고를 때는 이미 바꿔 두었다.
        if (choice.IsPicked ? settings.WeeklyBossPicks.Add(choice.Character.Ocid) : settings.WeeklyBossPicks.Remove(choice.Character.Ocid)) PicksChanged();
    }

    private void PicksChanged()
    {
        settings.Save();
        Notice = null;
        Show();
    }

    private void BuildChoices()
    {
        var chosen = worlds.FirstOrDefault(item => item.Name == world) ?? worlds.FirstOrDefault();
        List<SavedCharacter> shown = IsPicking && chosen is not null
            ? [.. characters.Where(character => IsIn(chosen, character))]
            : [];
        Worlds = [.. worlds.Select(item => new WeeklyBossWorldTab(item, item == chosen))];
        Choices = [.. shown.Select(character => new WeeklyBossChoice(character, settings.WeeklyBossPicks.Contains(character.Ocid), OnPicked))];
    }

    private static bool IsIn(WorldItem world, SavedCharacter character) => world.Name.Length == 0 || character.World == world.Name;

    private WeeklyBossRow Row(SavedCharacter character, DateTimeOffset now)
    {
        var saved = schedules.GetValueOrDefault(character.Ocid);
        var attempt = attempts.GetValueOrDefault(character.Ocid);
        // 날이 바뀌었거나 일정 탭에서 그 뒤에 새로 받았으면 지난 일이다.
        var isPast = saved?.FetchedAt > attempt.At || GameDate.Containing(attempt.At) != GameDate.Containing(now);
        var result = isPast ? WeeklyBossAttempt.None : attempt.Result;
        return new WeeklyBossRow(character, WeeklyBossStatus.From(saved?.Value, saved?.FetchedAt ?? default, now, result));
    }

    /// <summary>받는 동안에는 차례를 그대로 두고 그 줄만 바꾼다.</summary>
    private void ShowOne(string ocid)
    {
        for (var index = 0; index < Rows.Count; index++)
        {
            if (Rows[index].Character is { } character && character.Ocid == ocid) Rows[index] = Row(character, DateTimeOffset.UtcNow);
        }
        ShowCrystals();
    }

    private void ShowCrystals()
    {
        List<WeeklyCrystals> counted = [.. Rows.Select(row => row.Status.Crystals).OfType<WeeklyCrystals>()];
        Tiles = counted.Count == 0 ? [] : TilesOf(counted.Aggregate((one, other) => one + other));
        PartlyCountedText = counted.Count < Rows.Count ? WeeklyBossText.PartlyCounted(Rows.Count, counted.Count) : null;
    }

    internal static IReadOnlyList<StatTile> TilesOf(WeeklyCrystals sum)
    {
        return
        [
            new(WeeklyBossText.ClearedTile, $"{sum.Cleared}", WeeklyBossText.ClearedNote),
            new(WeeklyBossText.MesoTile, WeeklyBossText.MesoText(sum.Meso, sum.UnknownCleared), WeeklyBossText.MesoNote + Missing(sum.UnknownCleared)),
            new(WeeklyBossText.LeftTile, WeeklyBossText.MesoText(sum.LeftMeso, sum.UnknownLeft),
                sum.LeftMeso is null ? WeeklyBossText.NoWeekly : WeeklyBossText.LeftNote + Missing(sum.UnknownLeft)),
        ];

        static string Missing(int count) => count > 0 ? WeeklyBossText.Missing(count) : "";
    }

    /// <summary>줄과 버튼의 호출 수를 지금에 맞춘다. 저장소도 읽지 않아 보고 있는 동안 가끔 불러도 된다. 받는 동안에는 자리를 바꾸지 않고, 그사이 더 고른 것은 뒤에 붙인다.</summary>
    internal void Show()
    {
        var now = DateTimeOffset.UtcNow;
        var places = Rows.Index().ToDictionary(row => row.Item.Character.Ocid, row => row.Index);
        List<WeeklyBossRow> rows =
        [
            .. Picked.Select(character => Row(character, now))
                .OrderBy(row => IsFetching ? places.GetValueOrDefault(row.Character.Ocid, places.Count) : (int)row.Status.State),
        ];
        // 그대로면 바꾸지 않아 보던 자리가 남는다.
        if (!rows.SequenceEqual(Rows))
        {
            Rows.Clear();
            Rows.AddRange(rows);
        }
        ShowCrystals();
        PickedText = WeeklyBossText.Picked(rows.Count);
        var due = Due(now).Count;
        FetchText = WeeklyBossText.Fetch(due);
        HasDue = due > 0;
        CanFetch = !IsFetching && rows.Count > 0 && access.Client is not null;
        EmptyGuide = rows.Count > 0 ? null
            : Guide.ForKey(access, "키를 발급받은 넥슨 계정의 캐릭터만 나옵니다. 닉네임으로 추가한 다른 계정의 캐릭터는 키를 넣어도 나오지 않습니다.") ?? (characters.Count == 0 && !HasManual ? NoCharacters() : null);
    }
}
