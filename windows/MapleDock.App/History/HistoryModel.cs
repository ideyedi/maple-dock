using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using MapleDock.App.Growth;
using MapleDock.App.Shared;
using MapleDock.Core.Models;
using MapleDock.Core.Storage;

namespace MapleDock.App.History;

internal sealed record ChangeLineModel(string Label, string Title, IReadOnlyList<string> Details, string PresetText)
{
    public bool HasDetails => Details.Count > 0;
    public bool HasPresetText => PresetText.Length > 0;
}

internal sealed class DayRowModel
{
    public required GameDate Date { get; init; }
    public required string DateText { get; init; }
    public required string LevelText { get; init; }
    public required string PowerText { get; init; }
    public required string? PowerChange { get; init; }
    public required string? GapText { get; init; }
    public required string? PresetChange { get; init; }
    public required IReadOnlyList<ChangeLineModel> GearChanges { get; init; }

    public bool HasPowerChange => PowerChange is not null;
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

        string? powerChange = null;
        if (log.Previous is { } prev && prev.Preset == record.Preset && prev.CombatPower is { } oldPower && record.CombatPower is { } newPower && oldPower != newPower)
        {
            powerChange = (newPower > oldPower ? "+" : "") + (newPower - oldPower).ToKoreanGrouped();
        }

        string? presetChange = log.Previous?.Preset is { } oldPreset && record.Preset is { } newPreset && oldPreset != newPreset
            ? $"{oldPreset} → {newPreset}"
            : null;

        string? gap = log.Previous is null
            ? "첫 기록"
            : log.Previous.Date.AddDays(1) == record.Date ? null : $"{log.Previous.Date.ShortText()} 기록과 비교";

        return new DayRowModel
        {
            Date = record.Date,
            DateText = record.Date.LongText(),
            LevelText = levelText,
            PowerText = record.CombatPower?.ToKoreanGrouped() ?? "-",
            PowerChange = powerChange,
            GapText = gap,
            PresetChange = presetChange,
            GearChanges = [.. log.Gear.Select(ToGearLine)],
        };
    }

    private static ChangeLineModel ToGearLine(GearChange change)
    {
        var title = (change.Before, change.After) switch
        {
            ({ } before, { } after) when before.Name != after.Name => $"{FormatGearName(before)} → {FormatGearName(after)}",
            ({ } before, null) => $"{FormatGearName(before)} 해제",
            (null, { } after) => $"{FormatGearName(after)} 착용",
            (_, { } after) => after.Name,
            (null, null) => "",
        };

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

        return new ChangeLineModel(change.Slot, title, details, presetText);
    }

    private static string FormatGearName(GearState state) =>
        state.Starforce > 0 ? $"{state.Name} ★{state.Starforce}" : state.Name;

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

/// <summary>한 캐릭터의 날짜별 변화.</summary>
internal sealed partial class HistoryModel : ObservableObject, IDisposable
{
    private readonly string ocid;
    private readonly SnapshotStore store;
    private readonly BackfillRunner runner;
    private readonly Action<GameDate> openDay;

    [ObservableProperty]
    public partial IReadOnlyList<DayRowModel>? Rows { get; private set; }

    [ObservableProperty]
    public partial string? Error { get; private set; }

    [ObservableProperty]
    public partial bool IsEmpty { get; private set; }

    [ObservableProperty]
    public partial bool HasRows { get; private set; }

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
            Rows = [.. logs.Select(DayRowModel.From)];
            IsEmpty = Rows.Count == 0;
            HasRows = Rows.Count > 0;
            Error = null;
        }
        catch (Exception error)
        {
            Error = ErrorMessage.For(error);
            Rows = null;
            IsEmpty = false;
            HasRows = false;
        }
    }

    public void OpenDay(GameDate date) => openDay(date);

    public void Dispose() => runner.PropertyChanged -= OnRunnerChanged;

    private async void OnRunnerChanged(object? sender, PropertyChangedEventArgs change)
    {
        if (change.PropertyName == nameof(BackfillRunner.Run) && runner.Run is null)
        {
            await LoadAsync();
        }
    }
}
