using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MapleDock.App.Shared;
using MapleDock.Core.Models;

namespace MapleDock.App.Equipment;

internal sealed partial class EquipmentModel : ObservableObject
{
    private ItemEquipment equipment;
    /// <summary>사용자가 고른 프리셋. 고르지 않았으면 적용 중인 것을 따른다.</summary>
    private int? chosen;

    [ObservableProperty]
    public partial int Preset { get; private set; }

    [ObservableProperty]
    public partial string? SelectedSlot { get; private set; } = "무기";

    [ObservableProperty]
    public partial IReadOnlyList<PresetTab> PresetTabs { get; private set; } = [];

    [ObservableProperty]
    public partial string DifferenceText { get; private set; } = "";

    [ObservableProperty]
    public partial string SetsText { get; private set; } = "";

    [ObservableProperty]
    public partial string SetsNote { get; private set; } = "";

    [ObservableProperty]
    public partial ObservableCollection<SlotCellModel> Slots { get; private set; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<StarforceBarModel> StarforceRows { get; private set; } = [];

    [ObservableProperty]
    public partial string TotalStarforceText { get; private set; } = "";

    [ObservableProperty]
    public partial IReadOnlyList<GradeRowModel> GradeRows { get; private set; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<OptionTotalRowModel> OptionTotalRows { get; private set; } = [];

    [ObservableProperty]
    public partial bool HasOptionTotals { get; private set; }

    [ObservableProperty]
    public partial IReadOnlyList<OptionTotalRowModel> PotentialTotalRows { get; private set; } = [];

    [ObservableProperty]
    public partial bool HasPotentialTotals { get; private set; }

    [ObservableProperty]
    public partial string? MissedPotentialText { get; private set; }

    [ObservableProperty]
    public partial ItemDetail? SelectedDetail { get; private set; }

    [ObservableProperty]
    public partial string EmptyDetailText { get; private set; } = "";

    [ObservableProperty]
    public partial IReadOnlyList<PresetComparison> Comparisons { get; private set; } = [];

    public EquipmentModel(ItemEquipment equipment) => Update(equipment);

    /// <summary>새 값이나 다른 날의 장비로 바꾼다. 고른 칸과 프리셋은 남긴다.</summary>
    [MemberNotNull(nameof(equipment))]
    public void Update(ItemEquipment equipment)
    {
        this.equipment = equipment;
        // 프리셋이 생기기 전의 날에는 고른 프리셋이 비어 있다. 그날만 적용 중인 것을 보인다.
        Preset = chosen is { } number && equipment.Preset(number).Count > 0 ? number : equipment.ActivePreset ?? 1;
        Rebuild();
    }

    [RelayCommand]
    private void SelectPreset(int number)
    {
        if (number == Preset || number is < 1 or > 3) return;
        Preset = number;
        chosen = number;
        Rebuild();
    }

    [RelayCommand]
    private void SelectSlot(string? slot)
    {
        if (slot is null) return;
        SelectedSlot = slot;
        // 고른 표시가 달라진 칸만 바꾼다. 칸과 합계는 어느 칸을 골라도 그대로다.
        for (var index = 0; index < Slots.Count; index++)
        {
            var isSelected = Slots[index].Slot == slot;
            if (Slots[index].IsSelected != isSelected) Slots[index] = Slots[index] with { IsSelected = isSelected };
        }
        ShowSelected();
    }

    private void Rebuild()
    {
        var items = equipment.Preset(Preset);
        var active = equipment.Preset(equipment.ActivePreset ?? 1);

        PresetTabs =
        [
            .. Enumerable.Range(1, 3).Select(number => new PresetTab(number, equipment.PresetTitle(number), number == Preset)),
        ];

        DifferenceText = equipment.DifferenceText(Preset);
        SetsText = equipment.SetsText(Preset);
        SetsNote = equipment.SetsNote(Preset);

        Slots =
        [
            .. EquipmentSlots.Arranged(items).Select(name =>
            {
                if (name is null) return SlotCellModel.Empty();
                var item = items.FirstOrDefault(candidate => candidate.Slot == name);
                var activeItem = active.FirstOrDefault(candidate => candidate.Slot == name);
                var isSelected = SelectedSlot == name;
                return new SlotCellModel(
                    Slot: name,
                    IsVisible: true,
                    Item: item,
                    Cover: ItemEquipment.Cover(items, name),
                    IsSelected: isSelected,
                    Differs: !EquippedItem.IsSameGear(item, activeItem),
                    BorderBrush: ThemeBrushes.Grade(item?.Potential?.Grade));
            }),
        ];

        var stats = EquipmentStatistics.From([.. items], equipment.ActivePreset is not null ? [.. active] : null);
        TotalStarforceText = $"합계 {stats.TotalStarforce}";
        var most = Math.Max(stats.Starforce.Select(row => row.Count).DefaultIfEmpty(0).Max(), 1);
        StarforceRows =
        [
            .. stats.Starforce.Select(row => new StarforceBarModel(row.Label, row.Count, most, ThemeBrushes.CountBrush(row.Count))),
        ];
        GradeRows =
        [
            .. stats.Grades.Select(row => new GradeRowModel(
                row.Name,
                ThemeBrushes.GradeText(row.Name),
                row.Potential,
                ThemeBrushes.CountBrush(row.Potential),
                row.AdditionalPotential,
                ThemeBrushes.CountBrush(row.AdditionalPotential))),
        ];
        OptionTotalRows = Rows(stats.OptionTotals);
        HasOptionTotals = OptionTotalRows.Count > 0;
        var potential = PotentialTotals.From(equipment, Preset);
        PotentialTotalRows = Rows(potential.Rows);
        HasPotentialTotals = potential.HasAny;
        MissedPotentialText = potential.MissedText;
        ShowSelected();

        static IReadOnlyList<OptionTotalRowModel> Rows(IEnumerable<OptionTotal> totals) =>
        [
            .. totals.Select(row => new OptionTotalRowModel(row.Label, row.ValueText, row.DeltaText, row.IsGain ? ThemeBrushes.Maple : ThemeBrushes.Secondary)),
        ];
    }

    /// <summary>고른 칸의 상세와 프리셋 비교.</summary>
    private void ShowSelected()
    {
        var items = equipment.Preset(Preset);
        var selectedItem = items.FirstOrDefault(candidate => candidate.Slot == SelectedSlot);
        SelectedDetail = selectedItem is null ? null : ItemDetail.From(selectedItem, equipment.Job);
        EmptyDetailText = SelectedSlot is { } slot ? ItemEquipment.EmptyText(items, slot) : "장비를 고르면 옵션이 나옵니다.";

        Comparisons = equipment.ComparePresets(SelectedSlot);
    }
}

internal sealed record PresetTab(int Number, string Title, bool IsSelected);

internal sealed record SlotCellModel(
    string? Slot,
    bool IsVisible,
    EquippedItem? Item,
    string? Cover,
    bool IsSelected,
    bool Differs,
    IBrush BorderBrush)
{
    public IBrush Background => IsSelected ? ThemeBrushes.Raised : ThemeBrushes.Surface;
    public bool HasItem => Item is not null;
    public bool ShowsPlaceholder => IsVisible && Item is null;
    public bool HasStarforce => StarforceText.Length > 0;
    public string StarforceText => Item?.StarforceText ?? "";
    public Uri? Icon => Item?.Icon;
    public string? Placeholder => Cover ?? Slot;
    public string Tooltip => (Item?.Name ?? Cover) is { } name ? $"{Slot}: {name}" : Slot ?? "";

    public static SlotCellModel Empty() => new(null, false, null, null, false, false, ThemeBrushes.Line);
}

internal sealed record StarforceBarModel(string Label, int Count, int Most, IBrush CountBrush);

internal sealed record GradeRowModel(
    string Name,
    IBrush NameBrush,
    int Potential,
    IBrush PotentialBrush,
    int AdditionalPotential,
    IBrush AdditionalBrush);

internal sealed record OptionTotalRowModel(string Label, string Value, string DeltaText, IBrush DeltaBrush)
{
    public bool HasDelta => DeltaText.Length > 0;
}
