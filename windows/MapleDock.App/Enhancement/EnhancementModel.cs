using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MapleDock.App.Settings;
using MapleDock.App.Shared;
using MapleDock.Core.Models;
using MapleDock.Core.OpenApi;
using MapleDock.Core.Storage;
using MapleDock.Core.Sync;

namespace MapleDock.App.Enhancement;

public enum EnhancementPeriod
{
    Week = 7,
    Month = 30,
    Quarter = 90,
}

internal sealed record EnhancementPeriodTab(EnhancementPeriod Period, string Title, bool IsSelected);

internal sealed record CharacterFilterChoice(string? Name, string Label)
{
    /// <summary>화면 읽기가 칸의 값으로 읽는다.</summary>
    public override string ToString() => Label;
}

/// <param name="RateWidth">성공률을 막대로 그릴 너비. 가득 차면 <see cref="EnhancementModel.RateBarWidth"/>.</param>
/// <param name="UsualSuccesses">같은 횟수를 했을 때의 보통 범위. 견줄 수 없으면 null.</param>
internal sealed record StarforceStatRow(
    string Stage, int Tries, int Successes, string? UsualSuccesses, string Rate, int Destroyed, string? UsualDestroyed, IBrush DestroyedBrush, double RateWidth);

/// <param name="Grade">쓰기 전의 등급. 글의 색을 고른다.</param>
/// <param name="From">"유니크에서". 더 오를 수 없는 등급이면 등급만 적는다.</param>
internal sealed record PotentialStatRow(
    string Source, string Grade, string From, int Tries, string GradeUps, string? Usual, string Rate, bool CanRise, double RateWidth);

internal sealed record CharacterStatRow(string Name, int StarforceTries, int Destroyed, IBrush DestroyedBrush, int PotentialTries);

/// <param name="LastTry">마지막 시도 뒤의 별과 날. 하루만 보면 그날의 처음과 마지막 별이다.</param>
internal sealed record StarforceGearRow(string Item, string Character, int Tries, int Destroyed, IBrush DestroyedBrush, string LastTry);

internal sealed record GuaranteeRow(string Source, string Place, string Grade, string From, int Stack, string Guarantee, string LastUsed);

/// <param name="Stack">소울을 재설정한 무기에 쌓인 횟수. 없으면 null.</param>
internal sealed record GearStatRow(string Item, string Owner, string Grade, string? Stack, int Tries, string LastUsed);

/// <summary>하루의 강화 횟수를 세운 막대. 스타포스 위에 큐브를 쌓는다.</summary>
/// <param name="IsUnreceived">다 받지 않은 날. 비어 있는 막대가 강화하지 않은 날로 보이지 않게 바닥에 띠를 둔다.</param>
/// <param name="IsEnhanced">강화한 날만 고를 수 있다.</param>
internal sealed record DayBar(GameDate Date, double StarforceHeight, double PotentialHeight, bool IsUnreceived, bool IsEnhanced, bool IsPicked, string Tip)
{
    public string Name => IsPicked ? $"{Tip}, 선택됨" : Tip;
}

/// <summary>계정의 강화 통계. 다른 화면으로 옮겨 가도 받기가 이어지도록 앱에서 하나만 둔다.</summary>
internal sealed partial class EnhancementModel : ObservableObject
{
    private const string AllCharactersLabel = "모든 캐릭터";

    public const double RateBarWidth = 56;
    private const double DayBarHeight = 56;
    /// <summary>장비별 표에서 한 번에 보이는 줄. 기록 탭처럼 끊어 보인다.</summary>
    internal const int GearPageSize = 60;

    private readonly ApiAccess access;
    private readonly SnapshotStore store;
    private readonly AppSettings settings;
    private CancellationTokenSource? cancellation;
    /// <summary>목록을 새로 놓는 중. 그동안은 고른 것이 없다고 해야 ComboBox 의 칸이 비지 않는다(CompareModel).</summary>
    private bool isUpdatingChoices;
    private IReadOnlyList<GearEnhancement> gear = [];
    private IReadOnlyList<StarforceGear> starforceGear = [];
    private int shownGear = GearPageSize;
    private int shownStarforceGear = GearPageSize;
    /// <summary>마지막으로 셀 때 이력을 받을 수 있던 가장 최근 날.</summary>
    private GameDate lastDay;

    [ObservableProperty]
    public partial EnhancementPeriod Period { get; set; } = EnhancementPeriod.Week;

    [ObservableProperty]
    public partial IReadOnlyList<EnhancementPeriodTab> PeriodTabs { get; private set; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<CharacterFilterChoice> CharacterChoices { get; private set; } = [];

    [ObservableProperty]
    public partial bool ShowsCharacterPicker { get; private set; }

    private string? selectedCharacter;

    public CharacterFilterChoice? SelectedCharacterChoice
    {
        get => isUpdatingChoices ? null : CharacterChoices.FirstOrDefault(choice => choice.Name == selectedCharacter) ?? CharacterChoices.FirstOrDefault();
        set
        {
            if (isUpdatingChoices || value is null || value.Name == selectedCharacter) return;
            selectedCharacter = value.Name;
            shownGear = shownStarforceGear = GearPageSize;
            Notice = null;
            OnPropertyChanged();
            _ = LoadAsync();
        }
    }

    /// <summary>소울 잠재능력의 이력도 받는다. 꺼도 받아 둔 것은 그대로 보인다.</summary>
    public bool IncludesSoulPotential
    {
        get => settings.IncludesSoulPotential;
        set
        {
            if (value == settings.IncludesSoulPotential) return;
            settings.IncludesSoulPotential = value;
            settings.Save();
            Notice = null;
            // 바뀐 계획이 오기 전에 앞의 계획으로 받지 않게 한다.
            CanFetch = false;
            OnPropertyChanged();
            _ = LoadAsync();
        }
    }

    /// <summary>키도 없고 받아 둔 이력도 없으면 기간과 캐릭터를 골라도 보일 것이 없어 숨긴다.</summary>
    [ObservableProperty]
    public partial bool ShowsControls { get; private set; } = true;

    /// <summary>키가 없으면 받을 것이 없어 고르는 칸을 숨긴다.</summary>
    [ObservableProperty]
    public partial bool ShowsSoulChoice { get; private set; }

    [ObservableProperty]
    public partial EnhancementPlan? Plan { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsGuide))]
    public partial bool IsFetching { get; private set; }

    [ObservableProperty]
    public partial double ProgressValue { get; private set; }

    [ObservableProperty]
    public partial double ProgressMaximum { get; private set; } = 1;

    [ObservableProperty]
    public partial string ProgressText { get; private set; } = "";

    [ObservableProperty]
    public partial string? StatusText { get; private set; }

    [ObservableProperty]
    public partial bool ShowsFetchButton { get; private set; }

    [ObservableProperty]
    public partial bool CanFetch { get; private set; }

    /// <summary>받기가 멈추거나 실패한 까닭. 기간이나 캐릭터, 키를 바꾸거나 다시 받을 때, 받을 수 있는 날이 바뀔 때까지 남긴다.</summary>
    [ObservableProperty]
    public partial string? Notice { get; private set; }

    [ObservableProperty]
    public partial bool HasStatistics { get; private set; }

    /// <summary>보일 숫자가 없을 때의 안내. 없으면 null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsGuide))]
    public partial Guide? EmptyGuide { get; private set; }

    /// <summary>받는 동안에는 받기 버튼이 없으니 그것을 누르라는 안내를 보이지 않는다.</summary>
    public bool ShowsGuide => EmptyGuide is not null && !IsFetching;

    [ObservableProperty]
    public partial string StarforceSummary { get; private set; } = "";

    [ObservableProperty]
    public partial IReadOnlyList<StarforceStatRow> StarforceRows { get; private set; } = [];

    [ObservableProperty]
    public partial string? ScrollNotice { get; private set; }

    [ObservableProperty]
    public partial string PotentialSummary { get; private set; } = "";

    [ObservableProperty]
    public partial IReadOnlyList<PotentialStatRow> PotentialRows { get; private set; } = [];

    [ObservableProperty]
    public partial string? UnknownNotice { get; private set; }

    /// <summary>"보통"의 뜻과 근거. 견준 줄이 하나도 없으면 null.</summary>
    [ObservableProperty]
    public partial string? UsualNote { get; private set; }

    [ObservableProperty]
    public partial IReadOnlyList<StatTile> Tiles { get; private set; } = [];

    /// <summary>캐릭터별 횟수. 강화한 캐릭터가 둘 이상일 때만 보인다.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<CharacterStatRow> CharacterRows { get; private set; } = [];

    [ObservableProperty]
    public partial bool ShowsCharacterRows { get; private set; }

    /// <summary>스타포스를 올린 장비. 마지막으로 올린 것이 가까운 차례다.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<StarforceGearRow> StarforceGearRows { get; private set; } = [];

    [ObservableProperty]
    public partial string? MoreStarforceGearText { get; private set; }

    /// <summary>등급 상승 보장에 쌓은 횟수. 쌓인 것이 없으면 비어 있다.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<GuaranteeRow> GuaranteeRows { get; private set; } = [];

    /// <summary>큐브나 재설정을 쓴 장비. 마지막으로 쓴 것이 가까운 차례다.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<GearStatRow> GearRows { get; private set; } = [];

    /// <summary>아직 보이지 않은 장비가 남았을 때의 버튼. 없으면 null.</summary>
    [ObservableProperty]
    public partial string? MoreGearText { get; private set; }

    /// <summary>기간의 하루마다 하나. 강화하지 않은 날은 높이가 0 이다.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<DayBar> DayBars { get; private set; } = [];

    /// <summary>받지 않은 날의 띠가 무엇인지 적은 범례. 다 받았으면 null.</summary>
    [ObservableProperty]
    public partial string? UnreceivedText { get; private set; }

    /// <summary>막대를 눌러 고른 날. null 이면 기간 전체다.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(LastTryTitle))]
    public partial GameDate? Day { get; private set; }

    /// <summary>12월 27일만 보는 중</summary>
    [ObservableProperty]
    public partial string DayText { get; private set; } = "";

    /// <summary>고른 날의 앞뒤로 강화한 날. 더 없으면 null.</summary>
    [ObservableProperty]
    public partial GameDate? EarlierDay { get; private set; }

    [ObservableProperty]
    public partial GameDate? LaterDay { get; private set; }

    public string LastTryTitle => Day is null ? "마지막 시도" : "별";

    [ObservableProperty]
    public partial string DayAxisStart { get; private set; } = "";

    [ObservableProperty]
    public partial string DayAxisEnd { get; private set; } = "";

    public EnhancementModel(ApiAccess access, SnapshotStore store, AppSettings settings)
    {
        this.access = access;
        this.store = store;
        this.settings = settings;
        BuildPeriodTabs();
        this.access.PropertyChanged += async (_, change) =>
        {
            // 키를 지우거나 바꿨으면 이어서 받을 것이 없다.
            Notice = null;
            OnPropertyChanged(nameof(IncludesSoulPotential));
            if (change.PropertyName == nameof(ApiAccess.KeyRevision)) await LoadAsync();
            SyncFetchControl();
        };
    }

    private Guide? KeyGuide => Guide.ForKey(access, "키를 발급받은 넥슨 계정의 강화 이력만 나옵니다. 다른 계정의 캐릭터는 키를 넣어도 나오지 않습니다.");

    [RelayCommand]
    public Task LoadAsync() => LoadAsync(DateTimeOffset.UtcNow);

    /// <summary>받을 수 있는 가장 최근 날이 바뀌었으면 다시 센다. 전날 이력은 02:00 부터 나온다. 계정을 모르면 넥슨에 물어야 하므로 세지 않는다.</summary>
    public Task RecountAsync(DateTimeOffset now)
    {
        if (IsFetching || access.Account is null || GameDate.LatestRecorded(now) == lastDay) return Task.CompletedTask;
        Notice = null;
        return LoadAsync(now);
    }

    private async Task LoadAsync(DateTimeOffset now)
    {
        var period = Period;
        var last = lastDay = GameDate.LatestRecorded(now);
        var first = last.AddDays(1 - (int)period);
        var includesSoul = IncludesSoulPotential;
        var picked = Day;
        try
        {
            var account = await EnsureAccountAsync();
            ShowsControls = account is not null || access.KeyState != KeyState.Missing;
            if (account is null)
            {
                Clear();
                EmptyGuide = KeyGuide;
                SyncFetchControl();
                return;
            }
            // 앱을 새로 받은 뒤 처음 열 때는 저장된 이력을 다시 세느라 1초쯤 걸릴 수 있다.
            if (!HasStatistics) EmptyGuide ??= new Guide("강화 이력을 불러오는 중");
            var characters = await store.EnhancedCharactersAsync(account);
            if (selectedCharacter is not null && !characters.Contains(selectedCharacter))
            {
                selectedCharacter = null;
            }
            var character = selectedCharacter;
            var plan = await store.EnhancementPlanAsync(account, first, last, includesSoul);
            var breakdown = await store.EnhancementBreakdownAsync(account, first, last, character);
            // 기간이나 캐릭터를 바꾸거나 새로 받아도, 고른 날이 기간에 남아 있고 강화한 날이면 그대로 둔다.
            var day = breakdown.Days.Any(item => item.Date == picked) ? picked : null;
            var (from, to) = (day ?? first, day ?? last);
            var stats = await store.EnhancementStatisticsAsync(account, from, to, character);
            var owners = day is null ? breakdown : await store.EnhancementBreakdownAsync(account, from, to, character);
            var gear = await store.GearEnhancementsAsync(account, from, to, character);
            var starforceGear = await store.StarforceGearAsync(account, from, to, character);
            // 쌓은 횟수는 지금까지의 것이라 지난 하루로 자르면 뜻이 없다.
            var stacks = day is null ? await store.GuaranteeStacksAsync(account, first, last, character) : [];
            if (account != access.Account || includesSoul != IncludesSoulPotential) return;
            // 읽는 동안 기간이나 캐릭터를 바꿨으면 늦게 온 앞의 것을 보이지 않는다. 바꾼 쪽이 다시 읽는다.
            if (period != Period || character != selectedCharacter || picked != Day) return;

            isUpdatingChoices = true;
            List<CharacterFilterChoice> choices =
            [
                new CharacterFilterChoice(null, AllCharactersLabel),
                .. characters.Select(name => new CharacterFilterChoice(name, name)),
            ];
            // 날이 바뀌면 저절로 다시 센다. 그대로면 펼쳐 둔 목록을 새로 놓지 않는다.
            if (!choices.SequenceEqual(CharacterChoices)) CharacterChoices = choices;
            ShowsCharacterPicker = characters.Count > 1;
            isUpdatingChoices = false;
            OnPropertyChanged(nameof(SelectedCharacterChoice));

            Plan = plan;
            ShowDay(day, breakdown.Days, plan);
            ApplyStatistics(stats, breakdown.Days, owners.Characters, first, last, plan);
            GuaranteeRows =
            [
                .. stacks.Select(row => new GuaranteeRow(
                    row.Source, $"{row.Place} ·", row.Grade, $"{row.Grade}에서", row.Stack, row.Guarantee?.ToString() ?? "-", row.LastUsed.ShortText())),
            ];
            (this.gear, this.starforceGear) = (gear, starforceGear);
            ApplyGear();
        }
        catch (Exception error)
        {
            if (period != Period) return;
            Clear();
            EmptyGuide = error is OpenApiException { Failure: OpenApiFailure.Network }
                ? Guide.Offline(LoadCommand)
                : new Guide("강화 이력을 불러오지 못했습니다", ErrorMessage.For(error), Action: new GuideAction("다시 받기", LoadCommand));
        }
        SyncFetchControl();
    }

    [RelayCommand]
    private async Task SelectPeriod(EnhancementPeriod period)
    {
        if (Period == period) return;
        Period = period;
        shownGear = shownStarforceGear = GearPageSize;
        Notice = null;
        BuildPeriodTabs();
        await LoadAsync();
    }

    /// <summary>하루만 보거나 기간 전체로(null) 돌아간다. 보고 있는 날을 다시 골라도 전체로 돌아간다. 넥슨은 부르지 않는다.</summary>
    [RelayCommand]
    private async Task SelectDay(GameDate? day)
    {
        Day = day == Day ? null : day;
        shownGear = shownStarforceGear = GearPageSize;
        await LoadAsync();
    }

    private void ShowDay(GameDate? day, IReadOnlyList<DailyEnhancement> days, EnhancementPlan plan)
    {
        Day = day;
        if (day is not { } shown)
        {
            (DayText, EarlierDay, LaterDay) = ("", null, null);
            return;
        }
        DayText = string.Join(" · ", new[] { $"{shown.Date.Month}월\u00a0{shown.Date.Day}일만 보는\u00a0중", plan.MissingText(shown) }.OfType<string>());
        EarlierDay = days.Select(item => item.Date).Where(date => date < shown).Select(date => (GameDate?)date).Max();
        LaterDay = days.Select(item => item.Date).Where(date => date > shown).Select(date => (GameDate?)date).Min();
    }

    [RelayCommand]
    private void ShowMoreGear()
    {
        shownGear += GearPageSize * 2;
        ApplyGear();
    }

    [RelayCommand]
    private void ShowMoreStarforceGear()
    {
        shownStarforceGear += GearPageSize * 2;
        ApplyGear();
    }

    [RelayCommand]
    private void Fetch()
    {
        if (IsFetching || Plan is not { CallCount: > 0 } plan || plan.Account != access.Account || access.Client is not { } client) return;
        IsFetching = true;
        ProgressMaximum = Math.Max(plan.CallCount, 1);
        ProgressValue = 0;
        ProgressText = $"0 / {plan.CallCount}건";
        Notice = null;
        cancellation = new CancellationTokenSource();
        var token = cancellation.Token;
        SyncFetchControl();
        _ = RunFetchAsync(client, plan, token);
    }

    [RelayCommand]
    private void Stop() => cancellation?.Cancel();

    private async Task RunFetchAsync(OpenApiClient client, EnhancementPlan plan, CancellationToken token)
    {
        var loader = new SnapshotLoader(client, store);
        var reporter = new Progress<int>(finished =>
        {
            ProgressValue = finished;
            ProgressText = $"{finished} / {plan.CallCount}건";
        });
        string? text = null;
        var isFailed = false;
        try
        {
            await loader.LoadEnhancementsAsync(plan, reporter, token);
        }
        catch (OperationCanceledException)
        {
            text = "멈췄습니다. 다시 누르면 남은 날부터 이어집니다.";
        }
        catch (OpenApiException error) when (error.Failure == OpenApiFailure.DailyLimitReached)
        {
            text = "새로고침에 쓸 몫을 남기고 오늘의 호출을 다 썼습니다. 내일 남은 날부터 이어서 받을 수 있습니다.";
        }
        catch (Exception error)
        {
            text = ErrorMessage.For(error);
            isFailed = true;
        }
        finally
        {
            cancellation?.Dispose();
            cancellation = null;
            // 다시 센 뒤에 끝낸다. 받기와 멈추기가 모두 없는 사이나 앞의 안내가 잠깐 보이지 않게 한다.
            if (access.Client is null || access.Client == client) await LoadAsync();
            IsFetching = false;
            if (isFailed && Plan is { ReceivedDays: > 0 }) text += " 받은 날까지는 저장했습니다.";
            // 그사이 키를 지우거나 바꿨으면 이어서 받을 것이 없다.
            if (access.Client == client) Notice = text;
            SyncFetchControl();
        }
    }

    private async Task<AccountId?> EnsureAccountAsync()
    {
        if (access.Account is { } saved) return saved;
        if (access.Client is not { } client) return null;
        var loaded = await new SnapshotLoader(client, store).LoadAccountAsync();
        access.Confirm(loaded, client);
        return access.Account;
    }

    private void Clear()
    {
        isUpdatingChoices = true;
        CharacterChoices = [];
        ShowsCharacterPicker = false;
        isUpdatingChoices = false;
        Plan = null;
        Day = null;
        HasStatistics = false;
        StarforceRows = [];
        PotentialRows = [];
        Tiles = [];
        CharacterRows = [];
        ShowsCharacterRows = false;
        DayBars = [];
        ScrollNotice = null;
        UnknownNotice = null;
        UsualNote = null;
        GuaranteeRows = [];
        (gear, starforceGear) = ([], []);
        ApplyGear();
    }

    private void ApplyStatistics(
        EnhancementStatistics stats, IReadOnlyList<DailyEnhancement> days, IReadOnlyList<CharacterEnhancement> characters, GameDate first, GameDate last, EnhancementPlan plan)
    {
        var empty = stats.Starforce.Count == 0 && stats.Potential.Count == 0 && stats.ScrollTries == 0;
        HasStatistics = !empty;
        EmptyGuide = !empty ? null
            : plan.CallCount == 0 ? new Guide("이 기간에는 강화하지 않았습니다")
            : KeyGuide ?? new Guide(
                plan.ReceivedDays > 0 ? $"받은 {plan.ReceivedDays}일에는 강화하지 않았습니다" : "받아 둔 강화 이력이 없습니다",
                "위의 이력 받기를 누르면 어제까지의 이력을 받아 옵니다.", GuideArt.History);
        if (empty)
        {
            // 앞서 보던 기간의 표가 빈 안내 옆에 남지 않게 한다.
            (Tiles, CharacterRows, DayBars, ShowsCharacterRows, UsualNote) = ([], [], [], false, null);
            return;
        }

        var sfTries = stats.Starforce.Sum(row => row.Tries);
        var sfDestroyed = stats.Starforce.Sum(row => row.Destroyed);
        StarforceSummary = $"{sfTries}회 시도, 파괴 {sfDestroyed}회";
        StarforceRows =
        [
            .. stats.Starforce.Select(row => new StarforceStatRow(
                $"{row.Star} → {row.Star + 1}성",
                row.Tries,
                row.Successes,
                row.UsualSuccesses?.Text,
                GameDateText.PercentText(row.Successes, row.Tries),
                row.Destroyed,
                row.UsualDestroyed?.Text,
                ThemeBrushes.CountBrush(row.Destroyed),
                RateBarWidth * row.Successes / Math.Max(row.Tries, 1))),
        ];
        ScrollNotice = stats.ScrollTries > 0
            ? $"주문서나 특수 재화를 쓴 {stats.ScrollTries}회는 표에서 뺐습니다."
            : null;

        UnknownNotice = stats.UnknownText;

        PotentialSummary = $"{stats.Potential.Sum(row => row.Tries)}회";
        PotentialRows =
        [
            .. stats.Potential.Select(row => new PotentialStatRow(
                row.Name,
                row.Grade,
                row.CanRise ? $"{row.Grade}에서" : row.Grade,
                row.Tries,
                row.CanRise ? $"{row.GradeUps}" : "-",
                row.Usual?.Text,
                row.CanRise ? GameDateText.PercentText(row.GradeUps, row.Tries) : "-",
                row.CanRise,
                RateBarWidth * row.GradeUps / Math.Max(row.Tries, 1))),
        ];
        UsualNote = stats.Starforce.Any(row => (row.UsualSuccesses ?? row.UsualDestroyed) is not null) || stats.Potential.Any(row => row.Usual is not null)
            ? OfficialOdds.Current.UsualNote
            : null;

        var sfSuccesses = stats.Starforce.Sum(row => row.Successes);
        var cubeTries = stats.Potential.Sum(row => row.Tries);
        var gradeUps = stats.Potential.Sum(row => row.GradeUps);
        Tiles =
        [
            new StatTile("스타포스 시도", $"{sfTries:N0}", sfTries > 0 ? $"성공 {sfSuccesses:N0}회 · {GameDateText.PercentText(sfSuccesses, sfTries)}" : "-"),
            new StatTile("파괴", $"{sfDestroyed:N0}", sfTries > 0 ? $"시도의 {GameDateText.PercentText(sfDestroyed, sfTries)}" : "-"),
            new StatTile("큐브·재설정", $"{cubeTries:N0}", cubeTries > 0 ? $"등급 상승 {gradeUps:N0}회" : "-"),
            .. Day is null ? [new StatTile("강화한 날", $"{days.Count:N0}", plan.PeriodText)] : Array.Empty<StatTile>(),
        ];

        CharacterRows =
        [
            .. characters.Select(row => new CharacterStatRow(
                row.Character, row.StarforceTries, row.Destroyed, ThemeBrushes.CountBrush(row.Destroyed), row.PotentialTries)),
        ];
        ShowsCharacterRows = CharacterRows.Count > 1;

        var byDate = days.ToDictionary(day => day.Date);
        var most = Math.Max(days.Select(day => day.StarforceTries + day.PotentialTries).DefaultIfEmpty(0).Max(), 1);
        var bars = new List<DayBar>();
        for (var date = first; date <= last; date = date.AddDays(1))
        {
            var day = byDate.GetValueOrDefault(date);
            var (star, cube) = (day?.StarforceTries ?? 0, day?.PotentialTries ?? 0);
            var isReceived = plan.IsReceived(date);
            var tries = star + cube > 0 ? $"스타포스 {star:N0}회 · 큐브·재설정 {cube:N0}회" : isReceived ? "강화 없음" : null;
            bars.Add(new DayBar(
                date,
                DayBarHeight * star / most,
                DayBarHeight * cube / most,
                !isReceived,
                day is not null,
                date == Day,
                string.Join(" · ", new[] { date.ShortText(), tries, plan.MissingText(date) }.OfType<string>())));
        }
        DayBars = bars;
        UnreceivedText = plan.UnreceivedDays > 0 ? $"받지 않은 날 {plan.UnreceivedDays}일" : null;
        DayAxisStart = first.ShortText();
        DayAxisEnd = last.ShortText();
    }

    private void ApplyGear()
    {
        GearRows =
        [
            .. gear.Take(shownGear).Select(row => new GearStatRow(
                row.Item, row.Owner, row.Grade, row.Stack is { } stack ? $"· {stack}번 쌓음" : null, row.Tries, row.LastUsed.ShortText())),
        ];
        MoreGearText = MoreText(gear.Count - shownGear);
        StarforceGearRows =
        [
            .. starforceGear.Take(shownStarforceGear).Select(row => new StarforceGearRow(
                row.Item, row.Character, row.Tries, row.Destroyed, ThemeBrushes.CountBrush(row.Destroyed), Day is null ? $"{row.LastStar}성 · {row.LastUsed.ShortText()}" : row.StarsText ?? "-")),
        ];
        MoreStarforceGearText = MoreText(starforceGear.Count - shownStarforceGear);

        static string? MoreText(int left) => left > 0 ? $"장비 더 보기 ({left}개 남음)" : null;
    }

    private void BuildPeriodTabs()
    {
        PeriodTabs =
        [
            new EnhancementPeriodTab(EnhancementPeriod.Week, "7일", Period == EnhancementPeriod.Week),
            new EnhancementPeriodTab(EnhancementPeriod.Month, "30일", Period == EnhancementPeriod.Month),
            new EnhancementPeriodTab(EnhancementPeriod.Quarter, "90일", Period == EnhancementPeriod.Quarter),
        ];
    }

    private void SyncFetchControl()
    {
        ShowsSoulChoice = access.Client is not null;
        if (IsFetching)
        {
            StatusText = null;
            ShowsFetchButton = false;
            CanFetch = false;
            return;
        }
        if (Plan is { } plan)
        {
            if (plan.CallCount == 0)
            {
                StatusText = "이 기간의 이력이 모두 있습니다.";
                ShowsFetchButton = false;
                CanFetch = false;
            }
            else
            {
                StatusText = $"호출 {plan.CallCount}건 이상" + (access.Client is null ? "" : LimitText.For(access.LeftToday, plan));
                ShowsFetchButton = true;
                CanFetch = access.Client is not null;
            }
        }
        else
        {
            StatusText = null;
            ShowsFetchButton = false;
            CanFetch = false;
        }
    }
}
