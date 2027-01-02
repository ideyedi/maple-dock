using CommunityToolkit.Mvvm.ComponentModel;
using MapleDock.App.Shared;
using MapleDock.Core.Models;
using MapleDock.Core.Storage;

namespace MapleDock.App.History;

/// <summary>고를 수 있는 날 하나.</summary>
internal sealed record DayChoice(GameDate Date, string Text)
{
    /// <summary>화면 읽기가 칸의 값으로 읽는다.</summary>
    public override string ToString() => Text;
}

/// <summary>기록 화면의 두 날 비교. 펼쳤을 때만 저장된 것을 읽고 서버는 부르지 않는다.</summary>
internal sealed partial class DayCompareModel(string ocid, SnapshotStore store) : ObservableObject
{
    /// <summary>마지막으로 견주기 시작한 두 날. 앞서 고른 것이 늦게 끝나도 덮지 않는다.</summary>
    private (GameDate Start, GameDate End)? asked;
    /// <summary>마지막으로 둔 처음 값.</summary>
    private (GameDate Start, GameDate End)? initial;

    /// <summary>기록이 이틀은 있어야 견준다.</summary>
    [ObservableProperty]
    public partial bool CanCompare { get; private set; }

    [ObservableProperty]
    public partial bool IsOpen { get; set; }

    /// <summary>기록이 있는 날. 최근 날부터.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<DayChoice> Days { get; private set; } = [];

    [ObservableProperty]
    public partial DayChoice? Start { get; set; }

    [ObservableProperty]
    public partial DayChoice? End { get; set; }

    [ObservableProperty]
    public partial DayComparisonModel? Result { get; private set; }

    /// <summary>견주지 못한 까닭.</summary>
    [ObservableProperty]
    public partial string? StatusText { get; private set; }

    /// <summary>끝나지 않은 견주기.</summary>
    internal Task Comparing { get; private set; } = Task.CompletedTask;

    /// <summary>기록을 다시 읽었다. 고른 날은 남아 있으면 그대로 두고, 처음 값 그대로인 날은 새 처음 값으로 옮긴다.</summary>
    /// <param name="dates">기록이 있는 날. 최근 날부터.</param>
    public void Update(IReadOnlyList<GameDate> dates)
    {
        if (DayComparison.DefaultDates(dates) is not { } first)
        {
            CanCompare = false;
            return;
        }
        if (!dates.SequenceEqual(Days.Select(day => day.Date)))
        {
            // 목록을 바꾸면 칸이 고른 것을 비운다.
            var (start, end) = (Picked(Start, initial?.Start), Picked(End, initial?.End));
            initial = first;
            Days = [.. dates.Select(date => new DayChoice(date, date.LongText()))];
            Start = Choice(start) ?? Choice(first.Start);
            End = Choice(end) ?? Choice(first.End);
        }
        CanCompare = true;
        Compare();

        DayChoice? Choice(GameDate? date) => Days.FirstOrDefault(day => day.Date == date);

        static GameDate? Picked(DayChoice? day, GameDate? initial) => day?.Date == initial ? null : day?.Date;
    }

    partial void OnIsOpenChanged(bool value) => Compare();

    partial void OnStartChanged(DayChoice? value) => Compare();

    partial void OnEndChanged(DayChoice? value) => Compare();

    private void Compare()
    {
        if (IsOpen && Start is { } start && End is { } end) Comparing = CompareAsync(start.Date, end.Date);
    }

    private async Task CompareAsync(GameDate start, GameDate end)
    {
        asked = (start, end);
        if (start == end)
        {
            (Result, StatusText) = (null, DayComparisonModel.SameDayText);
            return;
        }
        try
        {
            var days = await store.CompareDaysAsync(ocid, start, end);
            if (asked != (start, end)) return;
            Result = days is null ? null : DayComparisonModel.From(days);
            StatusText = days is null ? "고른 날의 기록이 없습니다." : null;
        }
        catch (Exception error)
        {
            if (asked == (start, end)) (Result, StatusText) = (null, ErrorMessage.For(error));
        }
    }
}
