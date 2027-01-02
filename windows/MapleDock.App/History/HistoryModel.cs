using System.ComponentModel;
using Avalonia.Collections;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MapleDock.App.Growth;
using MapleDock.App.Shared;
using MapleDock.Core.Models;
using MapleDock.Core.Storage;

namespace MapleDock.App.History;

/// <summary>한 캐릭터의 날짜별 변화.</summary>
internal sealed partial class HistoryModel : ObservableObject, IDisposable
{
    private readonly string ocid;
    private readonly SnapshotStore store;
    private readonly BackfillRunner runner;
    private readonly Action<GameDate> openDay;
    /// <summary>줄을 한꺼번에 다 그리면 몇 년치 기록에서 탭이 늦게 열린다. 이만큼씩 보인다.</summary>
    internal const int PageSize = 60;

    private IReadOnlyList<DayLog> logs = [];
    private HashSet<GameDate> missing = [];
    private IReadOnlyList<DayRowModel> all = [];
    /// <summary>골라 보는 조건에 맞는 날. 이 가운데 앞의 <see cref="shown"/> 개를 보인다.</summary>
    private IReadOnlyList<DayRowModel> matching = [];
    private int shown = PageSize;
    // 마지막으로 읽었을 때의 기록과 날짜. 없는 날로 적은 것을 믿는 기간이 있어 날짜가 바뀌어도, 새로 조회할 수 있는 날이 생겨도(02:00) 다시 읽는다.
    private (int Revision, GameDate Today, GameDate Last)? loaded;
    /// <summary>마지막으로 읽기 시작한 것. 앞서 시작한 읽기가 늦게 끝나도 새 날짜의 것을 덮지 않는다.</summary>
    private (int Revision, GameDate Today, GameDate Last)? asked;
    /// <summary>조회할 수 있는 가장 최근 날을 받는 계획. 받았거나 서버에 없는 날이거나 기록이 하나도 없으면 null.</summary>
    private BackfillPlan? lacking;
    /// <summary>마지막으로 읽었을 때 조회할 수 있는 가장 최근 날. 기간은 여기서부터 센다.</summary>
    private GameDate last;
    /// <summary>받고 있지 않을 때 보일 알림.</summary>
    private string lackingNotice = "";
    /// <summary>채우기가 끝난 뒤의 다시 읽기.</summary>
    private Task reloading = Task.CompletedTask;

    public PresetChoice Presets { get; }

    /// <summary>고른 기간이나 프리셋과 상관없이 두 날만 견준다.</summary>
    public DayCompareModel Comparison { get; }

    /// <summary>보일 기간. 추이의 기간과는 따로 고른다.</summary>
    public HistoryRange Range { get; private set; } = HistoryRange.All;

    [ObservableProperty]
    public partial IReadOnlyList<RangeTab> RangeTabs { get; private set; } = [];

    /// <summary>더 보일 때는 뒤에 잇기만 한다. 새 목록으로 바꾸면 보이던 줄까지 다시 그린다.</summary>
    [ObservableProperty]
    public partial AvaloniaList<DayRowModel>? Rows { get; private set; }

    /// <summary>달라진 것이 없는 날은 접어 둔다.</summary>
    [ObservableProperty]
    public partial bool ChangedOnly { get; set; }

    /// <summary>저장된 기록을 읽지 못한 까닭. 캐릭터 화면 위의 알림에 적는다.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(WaitGuide))]
    public partial string? Error { get; private set; }

    /// <summary>아직 한 번도 읽지 못했다.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(WaitGuide))]
    public partial bool IsLoading { get; private set; } = true;

    [ObservableProperty]
    public partial bool IsEmpty { get; private set; }

    /// <summary>저장된 기록에서 보일 값을 다시 뽑는 중이다. 끝나면 줄이 나온다.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(WaitGuide))]
    public partial bool IsRebuilding { get; private set; }

    /// <summary>처음 읽는 중이거나 읽지 못해 보일 것이 없을 때의 안내.</summary>
    public Guide? WaitGuide => IsRebuilding ? null
        : Error is not null ? Guide.Failed("정보를 불러오지 못했습니다", RetryCommand)
        : IsLoading ? new Guide("정보를 불러오는 중") : null;

    [RelayCommand]
    private Task Retry() => LoadAsync();

    public Guide EmptyGuide => field ??= new("저장된 과거 기록이 없습니다", HistorySummary.EmptyText, GuideArt.History, OpenGrowthCommand is { } open ? new GuideAction(HistorySummary.OpenGrowthText, open) : null);

    /// <summary>기록 채우기가 있는 추이를 연다.</summary>
    public System.Windows.Input.ICommand? OpenGrowthCommand { get; init; }

    [ObservableProperty]
    public partial bool HasRows { get; private set; }

    /// <summary>골라 보는 조건에 맞는 날이 없다.</summary>
    [ObservableProperty]
    public partial bool IsFilteredEmpty { get; private set; }

    [ObservableProperty]
    public partial string FilteredEmptyText { get; private set; } = "";

    /// <summary>고른 기간에 요약할 것이 없으면 그 글. 전체나 모든 날이 드는 기간에서는 요약만 비운다.</summary>
    [ObservableProperty]
    public partial string? NoGainText { get; private set; }

    [ObservableProperty]
    public partial string CountText { get; private set; } = "";

    /// <summary>아직 보이지 않은 앞의 날이 남았다.</summary>
    [ObservableProperty]
    public partial bool HasMore { get; private set; }

    [ObservableProperty]
    public partial string MoreText { get; private set; } = "";

    /// <summary>견줄 수 있는 날이 없으면 null.</summary>
    [ObservableProperty]
    public partial HistorySummary? Summary { get; private set; }

    [ObservableProperty]
    public partial string? MissingText { get; private set; }

    /// <summary>가장 최근 날의 기록이 빠졌다는 알림이나 그날을 받는 상태. 빠지지 않았으면 null.</summary>
    [ObservableProperty]
    public partial string? LackingText { get; private set; }

    [ObservableProperty]
    public partial string ReceiveText { get; private set; } = "";

    public HistoryModel(string ocid, SnapshotStore store, BackfillRunner runner, Action<GameDate> openDay)
    {
        this.ocid = ocid;
        this.store = store;
        this.runner = runner;
        this.openDay = openDay;
        Comparison = new DayCompareModel(ocid, store);
        Presets = new PresetChoice(() =>
        {
            shown = PageSize;
            ApplyPreset();
        });
        BuildRangeTabs();
        this.runner.PropertyChanged += OnRunnerChanged;
    }

    /// <summary>탭을 열 때마다 부른다. 읽은 뒤로 달라진 기록이 없으면 보이던 줄을 그대로 둔다. 새로 만들면 모든 줄을 두 번 그린다.</summary>
    /// <param name="now">null 이면 지금.</param>
    public async Task LoadAsync(DateTimeOffset? now = null)
    {
        var at = now ?? DateTimeOffset.UtcNow;
        // 읽는 사이에 쓴 기록은 다음에 열 때 읽도록, 읽기 전의 수를 적어 둔다.
        var current = (store.RecordRevision(ocid), Today: GameDate.Containing(at), Last: GameDate.LatestRecorded(at));
        asked = current;
        if (loaded == current) return;
        try
        {
            IsRebuilding = await store.IsRebuildingAsync(ocid);
            var days = await store.DayLogsAsync(ocid);
            var details = await store.PowerDetailDaysAsync(ocid, current.Today);
            var latest = await store.BackfillPlanAsync(ocid, current.Last, current.Last, current.Today);
            if (asked != current) return;
            // 읽기가 겹쳐도 보이는 줄과 loaded 가 어긋나지 않게 기다린 뒤에 한꺼번에 바꾼다.
            (logs, missing) = (days, details);
            last = current.Last;
            IsEmpty = logs.Count == 0;
            HasRows = logs.Count > 0;
            Presets.Update(PresetPower.Choices(logs.Select(log => log.Record)));
            ApplyPreset();
            Comparison.Update([.. logs.Select(log => log.Record.Date)]);
            ApplyLacking(latest, current.Today);
            Error = null;
            IsLoading = false;
            loaded = current;
        }
        catch (Exception error)
        {
            loaded = null;
            Error = ErrorMessage.For(error);
            all = [];
            Rows = null;
            IsEmpty = false;
            HasRows = false;
            Summary = null;
            NoGainText = null;
            IsFilteredEmpty = false;
            lacking = null;
            SyncLacking();
        }
        finally
        {
            IsRebuilding = false;
        }
    }

    public void OpenDay(GameDate date) => openDay(date);

    /// <summary>그날의 줄이 보일 때까지 더 보이고 몇째 줄인지 돌려준다. 전투력이 오른 날이라 달라진 날만 보아도 있다.</summary>
    public int Reveal(GameDate date)
    {
        var at = matching.TakeWhile(row => row.Date != date).Count();
        if (at == matching.Count) return -1;
        if (at >= shown)
        {
            shown = at + 1;
            Rows?.AddRange(matching.Skip(Rows.Count).Take(shown - Rows.Count));
            UpdateMore();
        }
        return at;
    }

    [RelayCommand]
    private void SelectRange(HistoryRange range)
    {
        if (Range == range) return;
        Range = range;
        BuildRangeTabs();
        shown = PageSize;
        ApplyPreset();
    }

    private void BuildRangeTabs() => RangeTabs = [.. HistoryRangeExtensions.AllRanges.Select(range => new RangeTab(range, range.Title(), range == Range))];

    public void Dispose() => runner.PropertyChanged -= OnRunnerChanged;

    /// <summary>Dispose 로 떼어 둔 것을 다시 듣는다. 그사이 달라진 것은 LoadAsync 가 읽는다.</summary>
    public void Resume()
    {
        Dispose();
        runner.PropertyChanged += OnRunnerChanged;
        SyncLacking();
    }

    partial void OnChangedOnlyChanged(bool value)
    {
        shown = PageSize;
        ApplyFilter();
    }

    private bool CanReceive => lacking is not null && runner.CanStart;

    /// <summary>빠진 가장 최근 날만 받는다. 줄을 다시 놓을 때까지 기다려야 그 뒤에 초점을 옮길 수 있다.</summary>
    [RelayCommand(CanExecute = nameof(CanReceive))]
    private async Task Receive()
    {
        await runner.Start(lacking!, ocid);
        await reloading;
    }

    [RelayCommand]
    private void ShowMore()
    {
        shown += PageSize * 2;
        Rows?.AddRange(matching.Skip(Rows.Count).Take(PageSize * 2));
        UpdateMore();
    }

    private void ApplyPreset()
    {
        var preset = Presets.Selected;
        var first = Range.FirstDay(last, GameDate.FirstRecorded);
        // 모든 날로 견준 뒤에 기간으로 자른다.
        var compared = DayLog.ForPreset(logs, preset);
        List<DayLog> visible = [.. compared.TakeWhile(log => log.Record.Date >= first)];
        all = [.. visible.Select(log => DayRowModel.From(log, preset))];
        Summary = HistorySummary.From(compared, preset, first);
        NoGainText = all.Count < compared.Count && Summary is null && all.Count > 0 ? HistorySummary.NoGainText : null;
        MissingText = HistorySummary.MissingText(visible.Count(log => missing.Contains(log.Record.Date) && (preset is null || log.Record.Preset == preset)));
        ApplyFilter();
    }

    private void ApplyFilter()
    {
        matching = ChangedOnly ? [.. all.Where(row => row.HasChange)] : all;
        Rows = [.. matching.Take(shown)];
        UpdateMore();
        IsFilteredEmpty = logs.Count > 0 && Rows.Count == 0;
        FilteredEmptyText = all.Count == 0 ? HistorySummary.NoDaysText : "달라진 날이 없습니다.";
        var changed = all.Count(row => row.HasChange);
        CountText = $"기록 {all.Count}일 중 달라진 날 {changed}일";
    }

    private void UpdateMore()
    {
        HasMore = matching.Count > shown;
        MoreText = HasMore ? $"이전 기록 더 보기 ({matching.Count - shown}일 남음)" : "";
    }

    private void ApplyLacking(BackfillPlan latest, GameDate today)
    {
        lacking = logs.Count > 0 && latest.Days.Count > 0 ? latest : null;
        // 02:00 전에는 그저께가 가장 최근 날이다.
        var name = latest.Last.AddDays(1) == today ? "어제" : latest.Last.LongText();
        ReceiveText = $"{name} 기록 받기 · 호출 {latest.CallCount}건 이상";
        // 받다가 끊기면 온 것까지만 저장돼 그날의 줄이 이미 있을 수 있다.
        lackingNotice = name + (logs.Any(log => log.Record.Date == latest.Last) ? " 기록을 다 받지 못했습니다" : " 기록이 없습니다");
        SyncLacking();
    }

    private void SyncLacking()
    {
        LackingText = lacking is null ? null
            : runner.Run is { } run ? run.Ocid == ocid && run.Plan.OnlyDay == lacking.Last ? "기록을 받는 중입니다" : "다른 기록을 채우는 중입니다"
            : runner.Notice is { } notice && notice.Ocid == ocid && notice.OnlyDay == lacking.Last ? notice.Text
            : lackingNotice;
        ReceiveCommand.NotifyCanExecuteChanged();
    }

    private void OnRunnerChanged(object? sender, PropertyChangedEventArgs change)
    {
        // 끝나면 다시 읽은 뒤에 한 번에 바꾼다. 받은 날이 없다는 글이 잠깐 보이지 않게 한다.
        if (change.PropertyName == nameof(BackfillRunner.Run) && runner.Run is null) reloading = ReloadAsync();
        else SyncLacking();
    }

    private async Task ReloadAsync()
    {
        await LoadAsync();
        SyncLacking();
    }
}
