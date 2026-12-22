using Avalonia;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MapleDock.App.Shared;
using MapleDock.Core.Models;

namespace MapleDock.App.Equipment;

internal sealed partial class EquipmentModel : ObservableObject
{
    private readonly ItemEquipment equipment;

    [ObservableProperty]
    public partial int Preset { get; private set; }

    [ObservableProperty]
    public partial string? SelectedSlot { get; private set; } = "무기";

    [ObservableProperty]
    public partial IReadOnlyList<PresetTab> PresetTabs { get; private set; } = [];

    [ObservableProperty]
    public partial string DifferenceText { get; private set; } = "";

    [ObservableProperty]
    public partial IReadOnlyList<SlotCellModel> Slots { get; private set; } = [];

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
    public partial ItemDetailModel? SelectedDetail { get; private set; }

    [ObservableProperty]
    public partial string EmptyDetailText { get; private set; } = "";

    [ObservableProperty]
    public partial IReadOnlyList<PresetComparisonRow> Comparisons { get; private set; } = [];

    public EquipmentModel(ItemEquipment equipment)
    {
        this.equipment = equipment;
        Preset = equipment.ActivePreset ?? 1;
        Rebuild();
    }

    [RelayCommand]
    private void SelectPreset(int number)
    {
        if (number == Preset || number is < 1 or > 3) return;
        Preset = number;
        Rebuild();
    }

    [RelayCommand]
    private void SelectSlot(string? slot)
    {
        if (slot is null) return;
        SelectedSlot = slot;
        Rebuild();
    }

    private IReadOnlyList<EquippedItem> ItemsInPreset(int number) =>
        number >= 1 && number <= equipment.Presets.Count ? equipment.Presets[number - 1] : [];

    private void Rebuild()
    {
        var activeNumber = equipment.ActivePreset ?? 1;
        var items = ItemsInPreset(Preset);
        var active = ItemsInPreset(activeNumber);

        PresetTabs =
        [
            .. Enumerable.Range(1, 3).Select(number => new PresetTab(
                number,
                number == equipment.ActivePreset ? $"프리셋 {number} 적용 중" : $"프리셋 {number}",
                number == Preset)),
        ];

        if (equipment.ActivePreset is { } activePreset && Preset != activePreset)
        {
            var differing = DifferingSlotCount(Preset, activePreset);
            DifferenceText = differing == 0
                ? $"프리셋 {activePreset}과 같습니다."
                : $"프리셋 {activePreset}과 다른 자리 {differing}곳을 점으로 표시했습니다.";
        }
        else
        {
            DifferenceText = "지금 적용 중인 장비입니다.";
        }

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
                    IsSelected: isSelected,
                    Differs: !SameGear(item, activeItem),
                    Background: isSelected ? ThemeBrushes.Raised : ThemeBrushes.Surface,
                    BorderBrush: isSelected ? ThemeBrushes.SelectedBorder : ThemeBrushes.Grade(item?.Potential?.Grade),
                    BorderThickness: isSelected ? new Thickness(1.5) : new Thickness(1));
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
        OptionTotalRows =
        [
            .. stats.OptionTotals.Select(row => new OptionTotalRowModel(
                row.Label,
                $"+{row.Value}{row.Unit}",
                row.Delta != 0 ? $"({(row.Delta > 0 ? "+" : "")}{row.Delta}{row.Unit})" : "",
                row.Delta > 0 ? ThemeBrushes.Maple : ThemeBrushes.Secondary)),
        ];
        HasOptionTotals = OptionTotalRows.Count > 0;

        var selectedItem = items.FirstOrDefault(candidate => candidate.Slot == SelectedSlot);
        SelectedDetail = selectedItem is null ? null : ItemDetailModel.From(selectedItem);
        EmptyDetailText = SelectedSlot is { } slot ? $"{slot} 자리가 비어 있습니다." : "장비를 고르면 옵션이 나옵니다.";

        Comparisons =
        [
            .. Enumerable.Range(1, 3).Select(number =>
            {
                var presetItem = ItemsInPreset(number).FirstOrDefault(candidate => candidate.Slot == SelectedSlot);
                return new PresetComparisonRow(
                    Label: number == equipment.ActivePreset ? $"{number} 적용 중" : $"{number}",
                    Name: presetItem?.Name ?? "비어 있음",
                    StarforceText: presetItem is { Starforce: > 0 } ? $"★{presetItem.Starforce}" : "",
                    GradeText: presetItem?.Potential?.Grade ?? "",
                    GradeBrush: ThemeBrushes.GradeText(presetItem?.Potential?.Grade));
            }),
        ];
    }

    private int DifferingSlotCount(int leftNumber, int rightNumber)
    {
        var left = ItemsInPreset(leftNumber);
        var right = ItemsInPreset(rightNumber);
        return left.Concat(right).Select(item => item.Slot).Distinct(StringComparer.Ordinal)
            .Count(slot => !SameGear(
                left.FirstOrDefault(item => item.Slot == slot),
                right.FirstOrDefault(item => item.Slot == slot)));
    }

    private static bool SameGear(EquippedItem? a, EquippedItem? b) =>
        (a is null && b is null)
        || (a is not null && b is not null
            && a.Name == b.Name
            && a.Starforce == b.Starforce
            && Equals(a.Potential, b.Potential)
            && Equals(a.AdditionalPotential, b.AdditionalPotential));
}

internal sealed record PresetTab(int Number, string Title, bool IsSelected)
{
    public IBrush Background => IsSelected ? ThemeBrushes.Raised : ThemeBrushes.Surface;
    public IBrush BorderBrush => IsSelected ? ThemeBrushes.Maple : ThemeBrushes.Line;
}

internal sealed record SlotCellModel(
    string? Slot,
    bool IsVisible,
    EquippedItem? Item,
    bool IsSelected,
    bool Differs,
    IBrush Background,
    IBrush BorderBrush,
    Thickness BorderThickness)
{
    public bool HasItem => Item is not null;
    public bool ShowsPlaceholder => IsVisible && Item is null;
    public bool HasStarforce => Item is { Starforce: > 0 };
    public string StarforceText => Item is { Starforce: > 0 } item ? $"★{item.Starforce}" : "";
    public Uri? Icon => Item?.Icon;
    public string Tooltip => Item is { } item ? $"{Slot}: {item.Name}" : Slot ?? "";

    public static SlotCellModel Empty() => new(null, false, null, false, false, ThemeBrushes.Surface, ThemeBrushes.Line, new Thickness(0));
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

internal sealed record PresetComparisonRow(string Label, string Name, string StarforceText, string GradeText, IBrush GradeBrush)
{
    public bool HasStarforce => StarforceText.Length > 0;
    public bool HasGrade => GradeText.Length > 0;
}

internal sealed record ItemOptionRow(string Label, string Total, string Base, string Additional, string Scroll, string StarforceBonus);

internal sealed class ItemDetailModel
{
    private static readonly (ItemOption Key, string Label, string Unit)[] OptionLabels =
    [
        (ItemOption.Str, "STR", ""), (ItemOption.Dex, "DEX", ""), (ItemOption.Int, "INT", ""), (ItemOption.Luk, "LUK", ""),
        (ItemOption.AllStat, "올스탯", "%"), (ItemOption.MaxHp, "최대 HP", ""), (ItemOption.MaxMp, "최대 MP", ""),
        (ItemOption.MaxHpRate, "최대 HP", "%"), (ItemOption.MaxMpRate, "최대 MP", "%"),
        (ItemOption.AttackPower, "공격력", ""), (ItemOption.MagicPower, "마력", ""), (ItemOption.Armor, "방어력", ""),
        (ItemOption.Speed, "이동속도", ""), (ItemOption.Jump, "점프력", ""),
        (ItemOption.BossDamage, "보스 데미지", "%"), (ItemOption.IgnoreArmor, "방어율 무시", "%"), (ItemOption.Damage, "데미지", "%"),
    ];

    public required string Name { get; init; }
    public required Uri? Icon { get; init; }
    public required IBrush GradeBorderBrush { get; init; }
    public required bool HasStarforce { get; init; }
    public required IReadOnlyList<string> StarGroups { get; init; }
    public required int Starforce { get; init; }
    public required string Summary { get; init; }
    public required string? ExpiryText { get; init; }
    public required IReadOnlyList<ItemOptionRow> Options { get; init; }
    public required PotentialSectionModel? Potential { get; init; }
    public required PotentialSectionModel? AdditionalPotential { get; init; }
    public required string? SoulName { get; init; }
    public required string? SoulOption { get; init; }

    public bool HasOptions => Options.Count > 0;
    public bool HasExpiry => ExpiryText is not null;
    public bool HasPotential => Potential is not null;
    public bool HasAdditionalPotential => AdditionalPotential is not null;
    public bool HasSoul => SoulName is not null;
    public bool HasSoulOption => SoulOption is not null;

    public static ItemDetailModel From(EquippedItem item)
    {
        var summaryParts = new List<string> { item.Part };
        if (item.ScrollUpgrades > 0 || item.ScrollUpgradesLeft > 0)
        {
            summaryParts.Add($"주문서 {item.ScrollUpgrades}회, 남은 횟수 {item.ScrollUpgradesLeft}");
        }

        var stars = Math.Min(Math.Max(item.Starforce, 0), 30);
        var starGroups = new List<string>();
        for (var start = 0; start < stars; start += 5)
        {
            starGroups.Add(new string('★', Math.Min(5, stars - start)));
        }

        var optionRows = OptionLabels
            .Where(row => item.Total[row.Key] != 0)
            .Select(row => new ItemOptionRow(
                row.Label,
                $"+{item.Total[row.Key]}{row.Unit}",
                FormatPart(item.Base[row.Key], row.Unit),
                FormatPart(item.Additional[row.Key], row.Unit),
                FormatPart(item.Scroll[row.Key], row.Unit),
                FormatPart(item.StarforceBonus[row.Key], row.Unit)))
            .ToList();

        return new ItemDetailModel
        {
            Name = item.Name,
            Icon = item.Icon,
            GradeBorderBrush = ThemeBrushes.Grade(item.Potential?.Grade),
            HasStarforce = item.Starforce > 0,
            StarGroups = starGroups,
            Starforce = item.Starforce,
            Summary = string.Join(" · ", summaryParts),
            ExpiryText = item.Expiry is { } expiry
                ? expiry.At is { } at ? $"{at.LocalTimeText()}까지" : "기간 만료"
                : null,
            Options = optionRows,
            Potential = item.Potential is { } pot ? PotentialSectionModel.From("잠재능력", pot) : null,
            AdditionalPotential = item.AdditionalPotential is { } addPot ? PotentialSectionModel.From("에디셔널 잠재능력", addPot) : null,
            SoulName = item.SoulName,
            SoulOption = item.SoulOption,
        };
    }

    private static string FormatPart(int value, string unit) => value == 0 ? "" : $"{value}{unit}";
}

internal sealed record PotentialSectionModel(string Title, string Grade, IBrush GradeBrush, IReadOnlyList<string> Lines)
{
    public static PotentialSectionModel From(string title, Potential potential) =>
        new(title, potential.Grade, ThemeBrushes.GradeText(potential.Grade), potential.Lines);
}
