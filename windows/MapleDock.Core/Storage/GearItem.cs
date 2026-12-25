using System.Text.Json;
using System.Text.Json.Serialization;
using MapleDock.Core.Models;

namespace MapleDock.Core.Storage;

/// <summary>한 자리에 낀 장비에서 변화를 찾는 데 쓰는 값.</summary>
/// <param name="Additional">추가 옵션(<see cref="ItemDetail.OptionsText"/>). 붙지 않았으면 빈 글자, 받지 않았으면 null.</param>
/// <param name="SpecialRingLevel">특수 반지가 아니거나 받지 않았으면 null.</param>
public sealed record GearState(
    string Name, int Starforce, Potential? Potential, Potential? AdditionalPotential, string? Additional = null, int? SpecialRingLevel = null)
{
    /// <summary>한쪽에서 받지 않은 값은 달라졌는지 알 수 없어 견주지 않는다.</summary>
    internal bool IsSame(GearState other) => this == other || KnownTo(other) == other.KnownTo(this);

    private GearState KnownTo(GearState other) => this with
    {
        Additional = other.Additional is null ? null : Additional,
        SpecialRingLevel = other.SpecialRingLevel is null ? null : SpecialRingLevel,
    };
}

/// <summary>하루치 장비. 여러 프리셋이 같은 장비를 쓰면 하나로 묶는다.</summary>
internal sealed record GearItem(string Slot, GearState State, IReadOnlyList<int> Presets)
{
    /// <summary>같은 장비면 늘 같은 순서가 되게 해, 묶은 결과끼리 그대로 비교할 수 있다.</summary>
    public static List<GearItem> Group(IReadOnlyList<IReadOnlyList<(string Slot, GearState State)>> presets) =>
    [
        .. presets
            .SelectMany((items, index) => items.Select(item => (item.Slot, item.State, Preset: index + 1)))
            .GroupBy(item => (item.Slot, item.State), item => item.Preset)
            .Select(group => new GearItem(group.Key.Slot, group.Key.State, [.. group]))
            .OrderBy(item => item.Slot, StringComparer.Ordinal).ThenBy(item => item.Presets[0]),
    ];

    /// <summary>프리셋이 하나도 오지 않았으면 null.</summary>
    /// <param name="read">장비 하나를 읽는 법. 응답에서는 <see cref="ReadState"/> 다.</param>
    public static List<GearItem>? Read(JsonElement json, Func<JsonElement, (string Slot, GearState State)> read)
    {
        List<(string, GearState)>[] presets =
            [.. Enumerable.Range(1, 3).Select(number => json.OptionalItems($"item_equipment_preset_{number}", read) ?? [])];
        return presets.Any(items => items.Count > 0) ? Group(presets) : null;
    }

    // 자리나 이름이 비면 그날 장비를 통째로 모르는 것으로 둔다. 그 장비만 빼면 벗은 것으로 남는다.
    public static (string Slot, GearState State) ReadState(JsonElement json) => (
        json.Text("item_equipment_slot"),
        new GearState(
            json.Text("item_name"),
            json.FlexibleInteger("starforce") ?? 0,
            Potential.Read(json, "potential_option"),
            Potential.Read(json, "additional_potential_option"),
            json.OptionalObject("item_add_option") is { } options ? ItemDetail.OptionsText(ItemOptions.Read(options)) : null,
            json.FlexibleInteger("special_ring_level") is > 0 and var level ? level : null));
}

[JsonSerializable(typeof(List<GearItem>))]
[JsonSourceGenerationOptions(DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
internal sealed partial class GearJson : JsonSerializerContext;

/// <summary>한 자리에서 바뀐 장비. 여러 프리셋이 똑같이 바뀌었으면 하나로 묶는다.</summary>
/// <param name="Presets">바뀐 프리셋 번호.</param>
/// <param name="Before">비어 있던 자리면 null.</param>
/// <param name="After">벗었으면 null.</param>
public sealed record GearChange(string Slot, IReadOnlyList<int> Presets, GearState? Before, GearState? After)
{
    /// <summary>같은 번호의 프리셋끼리 비교한다. 적용 중인 장비끼리 비교하면 프리셋을 바꾼 날 전부 바뀐 것으로 나온다.</summary>
    internal static List<GearChange> Between(List<GearItem> old, List<GearItem> current) =>
    [
        .. Enumerable.Range(1, 3)
            .SelectMany(preset => Differences(old, current, preset))
            .GroupBy(change => (change.Slot, change.Before, change.After), change => change.Preset)
            .Select(group => new GearChange(group.Key.Slot, [.. group], group.Key.Before, group.Key.After))
            .OrderBy(change => change.Slot, StringComparer.Ordinal).ThenBy(change => change.Presets[0]),
    ];

    private static IEnumerable<(string Slot, GearState? Before, GearState? After, int Preset)> Differences(
        List<GearItem> old, List<GearItem> current, int preset)
    {
        var (before, after) = (States(old, preset), States(current, preset));
        // 처음 채우거나 통째로 비운 프리셋은 장비를 바꾼 것으로 보지 않는다.
        if (before.Count == 0 || after.Count == 0) return [];
        return before.Keys.Union(after.Keys)
            .Select(slot => (Slot: slot, Before: before.GetValueOrDefault(slot), After: after.GetValueOrDefault(slot), preset))
            .Where(change => change.Before is null || change.After is null || !change.Before.IsSame(change.After));
    }

    private static Dictionary<string, GearState> States(List<GearItem> items, int preset)
    {
        var states = new Dictionary<string, GearState>();
        foreach (var item in items.Where(item => item.Presets.Contains(preset))) states.TryAdd(item.Slot, item.State);
        return states;
    }
}
