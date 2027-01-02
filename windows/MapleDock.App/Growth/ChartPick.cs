using CommunityToolkit.Mvvm.ComponentModel;
using MapleDock.App.Shared;
using MapleDock.Core.Models;

namespace MapleDock.App.Growth;

/// <summary>차트에서 고른 날. 누르거나 화살표로 고른 날은 남고, 가리키기만 한 날은 벗어나면 가장 최근 날로 돌아간다.</summary>
/// <param name="onPick">누르거나 화살표로 골랐다. 고른 날은 차트 셋에서 하나만 둔다.</param>
internal sealed class ChartPick(Action<ChartPick> onPick) : ObservableObject
{
    private GameDate? picked;
    private GameDate? pointed;

    /// <summary>고를 수 있는 날. 날짜순.</summary>
    public IReadOnlyList<ChartDay> Days { get; private set; } = [];

    /// <summary>고르거나 가리킨 날. 없으면 null 이고, 글은 가장 최근 날의 것이다.</summary>
    public ChartDay? Aimed => Find(picked) ?? Find(pointed);

    public string? Text => (Aimed ?? Days.LastOrDefault()) is { } day ? $"{day.Date.ShortText()}\u00a0· {day.Text}" : null;

    /// <summary>이날 보기로 갈 날. 누르거나 화살표로 고른 날만이다.</summary>
    public GameDate? Picked => Find(picked)?.Date;

    /// <summary>기간이나 프리셋이 바뀌어도 고른 날이 그 안에 있으면 그대로 둔다.</summary>
    public void Update(IReadOnlyList<ChartDay> days)
    {
        (Days, pointed) = (days, null);
        OnPropertyChanged("");
    }

    /// <param name="at">첫날이 0, 마지막 날이 1 인 자리. 차트를 벗어났으면 null.</param>
    public void Point(double? at) => Set(picked, at is { } place && Days.Count > 0 ? ChartDay.Nearest(Days, place).Date : null);

    /// <summary>고른 날을 다시 누르면 놓는다.</summary>
    public void Press(double at)
    {
        if (Days.Count == 0) return;
        var day = ChartDay.Nearest(Days, at).Date;
        if (day == Picked) Set(null, day);
        else Pick(day);
    }

    /// <summary>값이 있는 다음 날이나 앞날로 옮긴다. 끝이면 그대로다.</summary>
    public void Move(int step)
    {
        if (Days.Count == 0) return;
        var at = Aimed is { } day ? Days.Index().First(item => item.Item == day).Index : Days.Count - 1;
        Pick(Days[(int)Math.Clamp((long)at + step, 0, Days.Count - 1)].Date);
    }

    public void Release() => Set(null, null);

    private void Pick(GameDate day)
    {
        Set(day, null);
        onPick(this);
    }

    private void Set(GameDate? picked, GameDate? pointed)
    {
        if (picked == this.picked && pointed == this.pointed) return;
        (this.picked, this.pointed) = (picked, pointed);
        OnPropertyChanged("");
    }

    private ChartDay? Find(GameDate? date) => date is null ? null : Days.FirstOrDefault(day => day.Date == date);
}
