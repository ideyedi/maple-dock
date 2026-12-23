using System.ComponentModel;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MapleDock.App.Growth;
using MapleDock.App.Shared;
using MapleDock.Core.Models;
using MapleDock.Core.Storage;

namespace MapleDock.App.History;

/// <param name="PowerText">이 변경 하나만 있던 날이면 그날 달라진 전투력. 아니면 비어 있다.</param>
internal sealed record ChangeLineModel(string Label, string Title, IReadOnlyList<string> Details, string PresetText, string PowerText = "", IBrush? PowerBrush = null)
{
    public bool HasDetails => Details.Count > 0;
    public bool HasPresetText => PresetText.Length > 0;
    public bool HasPowerText => PowerText.Length > 0;
}

/// <summary>원인 하나로 달라진 전투력.</summary>
internal sealed record PowerShareModel(string Caption, string Text);

/// <summary>가장 크게 오른 날 한 줄.</summary>
internal sealed record LargestGainModel(GameDate Date, string DateText, string ChangeText, string CauseText);

internal sealed class DayRowModel
{
    public required GameDate Date { get; init; }
    public required string DateText { get; init; }
    public required string LevelText { get; init; }
    public required string PowerText { get; init; }
    public required string? PowerChange { get; init; }
    public required IBrush PowerBrush { get; init; }
    public required string? CauseText { get; init; }
    public required string? GapText { get; init; }
    public required string? PresetChange { get; init; }
    public required IReadOnlyList<ChangeLineModel> Changes { get; init; }
    /// <summary>앞 기록과 달라진 것이 하나라도 있는 날.</summary>
    public required bool HasChange { get; init; }

    public bool HasPowerChange => PowerChange is not null;
    public bool HasCause => CauseText is not null;
    public bool HasGap => GapText is not null;
    public bool HasPresetChange => PresetChange is not null;

    public static DayRowModel From(DayLog log)
    {
        var record = log.Record;
        var levelText = record.Level is { } level
            ? record.ExperienceRate is { } rate
                ? $"Lv. {level} {GameDateText.DecimalOne(rate)}%"
                : $"Lv. {level}"
            : "-";

        var gain = PowerGain.From(log);

        string? presetChange = log.Previous?.Preset is { } oldPreset && record.Preset is { } newPreset && oldPreset != newPreset
            ? $"{oldPreset} → {newPreset}"
            : null;

        string? gap = log.Previous is null
            ? "첫 기록"
            : log.Previous.Date.AddDays(1) == record.Date ? null : $"{log.Previous.Date.ShortText()} 기록과 비교";

        // 그날 바뀐 것이 하나뿐이면 달라진 전투력을 그 줄에 붙인다. 여럿이면 어느 것의 몫인지 가를 수 없다.
        object? only = gain switch
        {
            { Cause: PowerCause.Gear, Gear: [var gear] } => gear,
            { Cause: PowerCause.Symbol } when log.Symbols is [var symbol] => symbol,
            { Cause: PowerCause.Hexa } when log.Hexa is [var core] => core,
            _ => null,
        };

        return new DayRowModel
        {
            Date = record.Date,
            DateText = record.Date.LongText(),
            LevelText = levelText,
            PowerText = record.CombatPower?.ToKoreanGrouped() ?? "-",
            PowerChange = gain is null ? null : PowerWording.Change(gain),
            PowerBrush = PowerWording.Brush(gain?.Change ?? 0),
            // 하나뿐인 변경은 아래 줄에 전투력과 함께 나오므로 머리줄에서 되풀이하지 않는다.
            CauseText = gain is not null
                ? only is not null ? null : PowerWording.Cause(gain)
                // 전투력은 적용 중인 프리셋의 값이라, 프리셋이 바뀐 날의 차이는 성장으로 치지 않는다. 숫자가 비는 까닭을 적는다.
                : PowerGain.IsPresetSwitch(log) ? "프리셋이 바뀌어 견주지 않음" : null,
            GapText = gap,
            PresetChange = presetChange,
            Changes =
            [
                .. log.Gear.Select(change => ToGearLine(change, ReferenceEquals(change, only) ? gain : null)),
                .. log.Symbols.Select(change => ToLevelLine("심볼", change, ReferenceEquals(change, only) ? gain : null)),
                .. log.Hexa.Select(change => ToLevelLine("HEXA", change, ReferenceEquals(change, only) ? gain : null)),
            ],
            HasChange = gain is not null || log.Gear.Count > 0 || log.Symbols.Count > 0 || log.Hexa.Count > 0 || presetChange is not null
                || (log.Previous is { } previous && previous.Level != record.Level),
        };
    }

    private static ChangeLineModel ToGearLine(GearChange change, PowerGain? gain)
    {
        var details = new List<string>();
        if (change.Before is { } b && change.After is { } a && b.Name == a.Name)
        {
            if (b.Starforce != a.Starforce) details.Add($"스타포스 {b.Starforce} → {a.Starforce}");
            AddPotentialDiff(details, "잠재능력", b.Potential, a.Potential);
            AddPotentialDiff(details, "에디셔널", b.AdditionalPotential, a.AdditionalPotential);
        }

        var presetText = change.Presets.Count < 3
            ? "프리셋 " + string.Join("·", change.Presets)
            : "";

        return new ChangeLineModel(
            change.Slot, PowerWording.Title(change), details, presetText,
            gain is null ? "" : $"전투력 {PowerWording.Signed(gain.Change)}", PowerWording.Brush(gain?.Change ?? 0));
    }

    private static ChangeLineModel ToLevelLine(string label, LevelChange change, PowerGain? gain) => new(
        label, PowerWording.Title(change), [], "",
        gain is null ? "" : $"전투력 {PowerWording.Signed(gain.Change)}", PowerWording.Brush(gain?.Change ?? 0));

    private static void AddPotentialDiff(List<string> lines, string title, Potential? before, Potential? after)
    {
        if (Equals(before, after)) return;
        var options = after is null ? "" : string.Join(", ", after.Lines);
        var grade = before?.Grade == after?.Grade
            ? after?.Grade ?? ""
            : $"{before?.Grade ?? "없음"} → {after?.Grade ?? "없음"}";
        lines.Add($"{title} {grade}" + (options.Length == 0 ? "" : $": {options}"));
    }
}

/// <summary>전투력 변화를 글로 옮긴다.</summary>
internal static class PowerWording
{
    private static readonly IBrush Up = ThemeBrushes.Gain, Down = ThemeBrushes.Loss;

    public static string Signed(long change) => (change > 0 ? "+" : "") + change.ToKoreanGrouped();

    /// <summary>"+12만 3456 (+1.2%)". 비율이 너무 작으면 뺀다.</summary>
    public static string Change(PowerGain gain) => Math.Abs(gain.Percent) >= 0.05
        ? $"{Signed(gain.Change)} ({(gain.Change > 0 ? "+" : "")}{GameDateText.DecimalOne(gain.Percent)}%)"
        : Signed(gain.Change);

    public static IBrush Brush(long change) => change > 0 ? Up : change < 0 ? Down : ThemeBrushes.Secondary;

    /// <summary>그날 바뀐 것을 모두 적는다. "장비 2곳 변경, 레벨업".</summary>
    public static string Cause(PowerGain gain) => gain.Causes.Count == 0
        ? "그 밖의 변화"
        : string.Join(", ", gain.Causes.Select(cause => cause switch
        {
            PowerCause.Gear when gain.Gear is [var only] => Title(only),
            PowerCause.Gear => $"장비 {gain.Gear.Count}곳 변경",
            PowerCause.Level => "레벨업",
            PowerCause.Symbol => "심볼",
            _ => "HEXA",
        }));

    public static string Caption(PowerShare share) => share.Cause switch
    {
        PowerCause.Gear => $"장비를 바꾼 {share.Days}일",
        PowerCause.Level => $"레벨업한 {share.Days}일",
        PowerCause.Symbol => $"심볼을 올린 {share.Days}일",
        PowerCause.Hexa => $"HEXA를 올린 {share.Days}일",
        PowerCause.Mixed => $"여러 가지가 바뀐 {share.Days}일",
        _ => $"그 밖 {share.Days}일",
    };

    /// <summary>"세르니움 5 → 6". 게임의 이름 앞에 붙는 "어센틱심볼 : " 은 뺀다.</summary>
    public static string Title(LevelChange change)
    {
        var colon = change.Name.IndexOf(" : ", StringComparison.Ordinal);
        var name = colon < 0 ? change.Name : change.Name[(colon + 3)..];
        return (change.Before, change.After) switch
        {
            ({ } before, { } after) => $"{name} {before} → {after}",
            (null, { } after) => $"{name} {after} 새로 생김",
            _ => $"{name} 없어짐",
        };
    }

    public static string Title(GearChange change) => (change.Before, change.After) switch
    {
        ({ } before, { } after) when before.Name != after.Name => $"{Name(before)} → {Name(after)}",
        ({ } before, null) => $"{Name(before)} 해제",
        (null, { } after) => $"{Name(after)} 착용",
        ({ } before, { } after) when before.Starforce != after.Starforce => $"{after.Name} ★{before.Starforce} → ★{after.Starforce}",
        (_, { } after) => after.Name,
        (null, null) => "",
    };

    private static string Name(GearState state) => state.Starforce > 0 ? $"{state.Name} ★{state.Starforce}" : state.Name;
}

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

    // 기록이 있는 기간의 전투력 변화.
    [ObservableProperty]
    public partial bool HasSummary { get; private set; }

    [ObservableProperty]
    public partial string PeriodText { get; private set; } = "";

    [ObservableProperty]
    public partial string TotalText { get; private set; } = "";

    [ObservableProperty]
    public partial IBrush TotalBrush { get; private set; } = ThemeBrushes.Primary;

    [ObservableProperty]
    public partial IReadOnlyList<PowerShareModel> Shares { get; private set; } = [];

    /// <summary>심볼·HEXA 기록을 받지 않아 원인을 다 알지 못하는 날이 있으면 채우는 법을 알린다.</summary>
    [ObservableProperty]
    public partial string? MissingText { get; private set; }

    /// <summary>프리셋이 바뀌어 합계에서 빠진 날이 있으면 그 수를 알린다. 추이 그래프의 처음·끝 차이와 합계가 다른 까닭이다.</summary>
    [ObservableProperty]
    public partial string? SkippedText { get; private set; }

    [ObservableProperty]
    public partial IReadOnlyList<LargestGainModel> Largest { get; private set; } = [];

    [ObservableProperty]
    public partial bool HasLargest { get; private set; }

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
            var missing = await store.PowerDetailDaysAsync(ocid);
            MissingText = missing > 0 ? $"{missing}일은 심볼·HEXA 기록을 받지 않아 원인에서 빠졌을 수 있습니다. 성장 탭의 기록 채우기로 받습니다." : null;
            all = [.. logs.Select(DayRowModel.From)];
            IsEmpty = all.Count == 0;
            HasRows = all.Count > 0;
            Summarize(logs);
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
            HasSummary = false;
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

    private void Summarize(List<DayLog> logs)
    {
        var summary = PowerGainSummary.From(logs);
        // 견줄 수 있는 날이 하나도 없으면 숫자가 모두 0 이라 보일 것이 없다.
        HasSummary = logs.Any(log => PowerGain.From(log) is not null);
        if (!HasSummary) return;
        PeriodText = $"{logs[^1].Record.Date.ShortText()} ~ {logs[0].Record.Date.ShortText()}";
        TotalText = PowerWording.Signed(summary.Total);
        TotalBrush = PowerWording.Brush(summary.Total);
        Shares = [.. summary.Shares.Select(share => new PowerShareModel(PowerWording.Caption(share), PowerWording.Signed(share.Change)))];
        var skipped = logs.Count(PowerGain.IsPresetSwitch);
        SkippedText = skipped > 0 ? $"프리셋이 바뀐 {skipped}일은 합계에 넣지 않았습니다." : null;
        Largest =
        [
            .. summary.Largest.Select(gain => new LargestGainModel(
                gain.Date, gain.Date.ShortText(), PowerWording.Change(gain), PowerWording.Cause(gain))),
        ];
        HasLargest = Largest.Count > 0;
    }

    private async void OnRunnerChanged(object? sender, PropertyChangedEventArgs change)
    {
        if (change.PropertyName == nameof(BackfillRunner.Run) && runner.Run is null)
        {
            await LoadAsync();
        }
    }
}
