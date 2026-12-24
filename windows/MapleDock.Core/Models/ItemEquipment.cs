using System.Globalization;
using System.Text.Json;

namespace MapleDock.Core.Models;

/// <param name="ActivePreset">적용 중인 프리셋 번호(1~3).</param>
/// <param name="Presets">프리셋 1~3 의 장비. 순서가 번호와 같다.</param>
public sealed record ItemEquipment(
    int? ActivePreset,
    IReadOnlyList<EquippedItem> Equipped,
    IReadOnlyList<IReadOnlyList<EquippedItem>> Presets)
{
    internal static ItemEquipment Read(JsonElement json) => new(
        json.OptionalInteger("preset_no"),
        Named(json.Items("item_equipment", EquippedItem.Read)),
        [.. Enumerable.Range(1, 3).Select(number => Named(json.OptionalItems($"item_equipment_preset_{number}", EquippedItem.Read) ?? []))]);

    /// <summary>자리나 이름이 비어 온 장비는 놓을 곳이 없어 뺀다.</summary>
    private static List<EquippedItem> Named(List<EquippedItem> items) => [.. items.Where(item => item.Slot.Length > 0 && item.Name.Length > 0)];
}

/// <summary>잠재능력. 줄의 내용까지 같아야 같은 것으로 본다.</summary>
public sealed record Potential(string Grade, IReadOnlyList<string> Lines)
{
    public bool Equals(Potential? other) => other is not null && Grade == other.Grade && Lines.SequenceEqual(other.Lines);

    public override int GetHashCode() => Lines.Aggregate(Grade.GetHashCode(), HashCode.Combine);

    /// <param name="prefix">`potential_option` 또는 `additional_potential_option`.</param>
    internal static Potential? Read(JsonElement json, string prefix) =>
        json.OptionalText($"{prefix}_grade") is { } grade
            ? new Potential(grade, [.. Enumerable.Range(1, 3).Select(line => json.OptionalText($"{prefix}_{line}")).OfType<string>()])
            : null;
}

/// <param name="At">끝나는 때. 이미 끝났으면 null.</param>
public sealed record ItemExpiry(DateTimeOffset? At)
{
    internal static ItemExpiry? Parse(string text)
    {
        var trimmed = text.Trim();
        if (trimmed.Length == 0) return null;
        if (trimmed == "expired") return new ItemExpiry((DateTimeOffset?)null);
        if (!DateTimeOffset.TryParse(trimmed, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var at)) return null;
        // 시간대가 없으면 기기의 시간대가 아니라 한국 시각으로 본다.
        var hasZone = !DateTime.TryParse(trimmed, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var time) || time.Kind != DateTimeKind.Unspecified;
        var ticks = hasZone ? at.UtcTicks : at.UtcTicks - GameDate.Korea.Ticks;
        // 한국 시각으로 적을 수 없는 1년과 9999년의 끝은 만료일로 보지 않는다.
        return ticks >= 0 && ticks <= DateTime.MaxValue.Ticks - GameDate.Korea.Ticks ? new ItemExpiry(new DateTimeOffset(ticks, TimeSpan.Zero)) : null;
    }

    /// <summary>끝나는 날까지 남은 날. 기기가 어디에 있든 한국 날짜로 센다. 지난 날이면 음수, 이미 끝났다고 왔으면 null.</summary>
    public int? DaysLeft(DateTimeOffset now) =>
        At is { } at ? GameDate.Containing(at).Date.DayNumber - GameDate.Containing(now).Date.DayNumber : null;

    /// <summary>한국 시각으로 `2026년 12월 21일 14:30`. 이미 끝났다고 왔으면 "기간 만료".</summary>
    public string DateText => At is { } at ? at.ToOffset(GameDate.Korea).ToString("yyyy년 M월 d일 HH:mm", CultureInfo.InvariantCulture) : "기간 만료";

    /// <summary>"D-3"처럼 짧게.</summary>
    public string BadgeText(DateTimeOffset now) => DaysLeft(now) switch
    {
        null or < 0 => "만료됨",
        0 => "오늘 만료",
        { } days => $"D-{days}",
    };
}

public sealed class EquippedItem
{
    public required string Slot { get; init; }
    public required string Part { get; init; }
    public required string Name { get; init; }
    public required Uri? Icon { get; init; }
    public required int Starforce { get; init; }
    public required ItemOptions Total { get; init; }
    public required ItemOptions Base { get; init; }
    /// <summary>추가 옵션.</summary>
    public required ItemOptions Additional { get; init; }
    /// <summary>주문서 등으로 오른 옵션.</summary>
    public required ItemOptions Scroll { get; init; }
    public required ItemOptions StarforceBonus { get; init; }
    public required Potential? Potential { get; init; }
    public required Potential? AdditionalPotential { get; init; }
    /// <summary>주문서로 강화한 횟수.</summary>
    public required int ScrollUpgrades { get; init; }
    public required int ScrollUpgradesLeft { get; init; }
    public required string? SoulName { get; init; }
    public required string? SoulOption { get; init; }
    /// <summary>기간제 장비가 아니면 null.</summary>
    public required ItemExpiry? Expiry { get; init; }

    internal static EquippedItem Read(JsonElement json) => new()
    {
        Slot = json.OptionalText("item_equipment_slot") ?? "",
        Part = json.OptionalText("item_equipment_part") ?? "",
        Name = json.OptionalText("item_name") ?? "",
        Icon = json.OptionalUri("item_icon"),
        Starforce = json.FlexibleInteger("starforce") ?? 0,
        Total = ItemOptions.Read(json.OptionalObject("item_total_option")),
        Base = ItemOptions.Read(json.OptionalObject("item_base_option")),
        Additional = ItemOptions.Read(json.OptionalObject("item_add_option")),
        Scroll = ItemOptions.Read(json.OptionalObject("item_etc_option")),
        StarforceBonus = ItemOptions.Read(json.OptionalObject("item_starforce_option")),
        Potential = Models.Potential.Read(json, "potential_option"),
        AdditionalPotential = Models.Potential.Read(json, "additional_potential_option"),
        ScrollUpgrades = json.FlexibleInteger("scroll_upgrade") ?? 0,
        ScrollUpgradesLeft = json.FlexibleInteger("scroll_upgradeable_count") ?? 0,
        SoulName = json.OptionalText("soul_name"),
        SoulOption = json.OptionalText("soul_option"),
        Expiry = json.OptionalText("date_expire") is { } text ? ItemExpiry.Parse(text) : null,
    };
}
