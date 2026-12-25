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
    // 마지막으로 읽었을 때의 기록과 날짜. 없는 날로 적은 것을 믿는 기간이 있어 날짜가 바뀌어도 다시 읽는다.
    private (int Revision, GameDate Today)? loaded;

    public PresetChoice Presets { get; }

    /// <summary>더 보일 때는 뒤에 잇기만 한다. 새 목록으로 바꾸면 보이던 줄까지 다시 그린다.</summary>
    [ObservableProperty]
    public partial AvaloniaList<DayRowModel>? Rows { get; private set; }

    /// <summary>달라진 것이 없는 날은 접어 둔다.</summary>
    [ObservableProperty]
    public partial bool ChangedOnly { get; set; }

    [ObservableProperty]
    public partial string? Error { get; private set; }

    [ObservableProperty]
    public partial bool IsEmpty { get; private set; }

    /// <summary>저장된 기록에서 보일 값을 다시 뽑는 중이다. 끝나면 줄이 나온다.</summary>
    [ObservableProperty]
    public partial bool IsRebuilding { get; private set; }

    public Guide EmptyGuide { get; } = new("저장된 과거 기록이 없습니다", "성장 화면에서 기록 채우기를 누르면 날짜별 변화가 나옵니다.", GuideArt.History);

    [ObservableProperty]
    public partial bool HasRows { get; private set; }

    /// <summary>골라 보는 조건에 맞는 날이 없다.</summary>
    [ObservableProperty]
    public partial bool IsFilteredEmpty { get; private set; }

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

    public HistoryModel(string ocid, SnapshotStore store, BackfillRunner runner, Action<GameDate> openDay)
    {
        this.ocid = ocid;
        this.store = store;
        this.runner = runner;
        this.openDay = openDay;
        Presets = new PresetChoice(() =>
        {
            shown = PageSize;
            ApplyPreset();
        });
        this.runner.PropertyChanged += OnRunnerChanged;
    }

    /// <summary>탭을 열 때마다 부른다. 읽은 뒤로 달라진 기록이 없으면 보이던 줄을 그대로 둔다. 새로 만들면 모든 줄을 두 번 그린다.</summary>
    /// <param name="today">null 이면 지금 날짜.</param>
    public async Task LoadAsync(GameDate? today = null)
    {
        // 읽는 사이에 쓴 기록은 다음에 열 때 읽도록, 읽기 전의 수를 적어 둔다.
        var current = (store.RecordRevision, Today: today ?? GameDate.Containing(DateTimeOffset.UtcNow));
        if (loaded == current) return;
        try
        {
            IsRebuilding = await store.IsRebuildingAsync(ocid);
            var days = await store.DayLogsAsync(ocid);
            var details = await store.PowerDetailDaysAsync(ocid, current.Today);
            // 읽기가 겹쳐도 보이는 줄과 loaded 가 어긋나지 않게 기다린 뒤에 한꺼번에 바꾼다.
            (logs, missing) = (days, details);
            IsEmpty = logs.Count == 0;
            HasRows = logs.Count > 0;
            Presets.Update(PresetPower.Choices(logs.Select(log => log.Record)));
            ApplyPreset();
            Error = null;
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
            IsFilteredEmpty = false;
        }
        finally
        {
            IsRebuilding = false;
        }
    }

    public void OpenDay(GameDate date) => openDay(date);

    public void Dispose() => runner.PropertyChanged -= OnRunnerChanged;

    partial void OnChangedOnlyChanged(bool value)
    {
        shown = PageSize;
        ApplyFilter();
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
        var visible = DayLog.ForPreset(logs, preset);
        all = [.. visible.Select(log => DayRowModel.From(log, preset))];
        Summary = HistorySummary.From(visible, preset);
        MissingText = HistorySummary.MissingText(visible.Count(log => missing.Contains(log.Record.Date) && (preset is null || log.Record.Preset == preset)));
        ApplyFilter();
    }

    private void ApplyFilter()
    {
        matching = ChangedOnly ? [.. all.Where(row => row.HasChange)] : all;
        Rows = [.. matching.Take(shown)];
        UpdateMore();
        IsFilteredEmpty = all.Count > 0 && Rows.Count == 0;
        var changed = all.Count(row => row.HasChange);
        CountText = $"기록 {all.Count}일 중 달라진 날 {changed}일";
    }

    private void UpdateMore()
    {
        HasMore = matching.Count > shown;
        MoreText = HasMore ? $"이전 기록 더 보기 ({matching.Count - shown}일 남음)" : "";
    }

    private async void OnRunnerChanged(object? sender, PropertyChangedEventArgs change)
    {
        if (change.PropertyName == nameof(BackfillRunner.Run) && runner.Run is null)
        {
            await LoadAsync();
        }
    }
}
