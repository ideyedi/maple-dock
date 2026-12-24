using System.ComponentModel;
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

    private IReadOnlyList<DayRowModel> all = [];
    private int shown = PageSize;

    [ObservableProperty]
    public partial IReadOnlyList<DayRowModel>? Rows { get; private set; }

    /// <summary>달라진 것이 없는 날은 접어 둔다.</summary>
    [ObservableProperty]
    public partial bool ChangedOnly { get; set; }

    [ObservableProperty]
    public partial string? Error { get; private set; }

    [ObservableProperty]
    public partial bool IsEmpty { get; private set; }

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
        this.runner.PropertyChanged += OnRunnerChanged;
    }

    public async Task LoadAsync()
    {
        try
        {
            var logs = await store.DayLogsAsync(ocid);
            MissingText = HistorySummary.MissingText(await store.PowerDetailDaysAsync(ocid));
            all = [.. logs.Select(DayRowModel.From)];
            IsEmpty = all.Count == 0;
            HasRows = all.Count > 0;
            Summary = HistorySummary.From(logs);
            ApplyFilter();
            Error = null;
        }
        catch (Exception error)
        {
            Error = ErrorMessage.For(error);
            all = [];
            Rows = null;
            IsEmpty = false;
            HasRows = false;
            Summary = null;
            IsFilteredEmpty = false;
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
        ApplyFilter();
    }

    private void ApplyFilter()
    {
        IReadOnlyList<DayRowModel> matching = ChangedOnly ? [.. all.Where(row => row.HasChange)] : all;
        Rows = matching.Count > shown ? [.. matching.Take(shown)] : matching;
        HasMore = matching.Count > shown;
        MoreText = HasMore ? $"이전 기록 더 보기 ({matching.Count - shown}일 남음)" : "";
        IsFilteredEmpty = all.Count > 0 && Rows.Count == 0;
        var changed = all.Count(row => row.HasChange);
        CountText = $"기록 {all.Count}일 중 달라진 날 {changed}일";
    }

    private async void OnRunnerChanged(object? sender, PropertyChangedEventArgs change)
    {
        if (change.PropertyName == nameof(BackfillRunner.Run) && runner.Run is null)
        {
            await LoadAsync();
        }
    }
}
