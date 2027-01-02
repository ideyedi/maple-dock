using System.Globalization;
using System.Text.Json;

namespace MapleDock.Core.Models;

/// <param name="ActivePreset">적용 중인 프리셋 번호(1~3).</param>
/// <param name="Presets">프리셋 1~3 의 장비. 순서가 번호와 같다.</param>
/// <param name="Title">적용 중인 칭호. 없으면 null.</param>
public sealed record ItemEquipment(
    int? ActivePreset,
    IReadOnlyList<EquippedItem> Equipped,
    IReadOnlyList<IReadOnlyList<EquippedItem>> Presets,
    EquippedTitle? Title)
{
    /// <summary>이 장비를 낀 캐릭터의 직업. 오지 않았으면 null.</summary>
    public string? Job { get; init; }

    internal static ItemEquipment Read(JsonElement json)
    {
        var active = json.OptionalInteger("preset_no");
        var equipped = Named(json.Items("item_equipment", EquippedItem.Read));
        List<EquippedItem>[] presets = [.. Enumerable.Range(1, 3).Select(number => Named(json.OptionalItems($"item_equipment_preset_{number}", EquippedItem.Read) ?? []))];
        // 장비 프리셋은 2024-01-19 에 생겨, 그 전의 응답에는 끼고 있던 장비만 있다. 그것을 프리셋 1 로 본다.
        if (active is null && equipped.Count > 0 && presets.All(items => items.Count == 0)) (active, presets[0]) = (1, equipped);
        return new(active, equipped, presets, json.OptionalObject("title") is { } title ? EquippedTitle.Read(title) : null)
        {
            Job = json.OptionalText("character_class"),
        };
    }

    /// <summary>프리셋 1~3 의 장비. 다른 번호면 비어 있다.</summary>
    public IReadOnlyList<EquippedItem> Preset(int number) => number >= 1 && number <= Presets.Count ? Presets[number - 1] : [];

    public string PresetTitle(int number) => number == ActivePreset ? $"프리셋 {number} 적용 중" : $"프리셋 {number}";

    /// <summary>적용 중인 프리셋과 몇 자리가 다른지 적은 말.</summary>
    public string DifferenceText(int number)
    {
        if (ActivePreset is not { } active || number == active) return "지금 적용 중인 장비입니다.";
        var differing = DifferingSlots(Preset(number), Preset(active));
        // 일과, 이와, 삼과.
        var and = active == 2 ? "와" : "과";
        return differing == 0 ? $"프리셋 {active}{and} 같습니다." : $"프리셋 {active}{and} 다른 자리 {differing}곳을 점으로 표시했습니다.";
    }

    /// <summary>그 프리셋에서 맞춘 세트. 장비가 없는 프리셋이면 빈칸.</summary>
    public string SetsText(int number) => Preset(number) is not { Count: > 0 } items ? ""
        : GearSets.Of(items) is { Count: > 0 } sets ? string.Join(" · ", sets.Select(set => set.Text))
        : "맞춘 세트가 없습니다.";

    /// <summary>세트를 셀 때 뺀 것. 장비가 없는 프리셋이면 빈칸.</summary>
    public string SetsNote(int number) => Preset(number) is not { Count: > 0 } items ? ""
        : GearSets.HasZeroWeapon(items) ? "제로 무기와 이벤트 세트는 빼고 셌습니다."
        : "이벤트 세트는 빼고 셌습니다.";

    /// <summary>장비가 오지 않은 자리를 덮은 것. 한벌옷은 상의 자리로만 오고 하의 자리까지 차지한다. 그저 비었으면 null.</summary>
    public static string? Cover(IReadOnlyList<EquippedItem> items, string? slot) =>
        slot == "하의" && items.Any(item => item.Part == Overall) ? Overall : null;

    private const string Overall = "한벌옷";

    public static string EmptyText(IReadOnlyList<EquippedItem> items, string slot) =>
        Cover(items, slot) is { } cover ? $"{cover}이 {slot} 자리까지 차지합니다." : $"{slot} 자리가 비어 있습니다.";

    /// <summary>한 자리의 장비를 프리셋 셋에서 나란히 견준다.</summary>
    public IReadOnlyList<PresetComparison> ComparePresets(string? slot)
    {
        // 적용 중인 프리셋을 모르면 칸의 점처럼 1번과 견준다.
        var active = Preset(ActivePreset ?? 1).FirstOrDefault(candidate => candidate.Slot == slot);
        return
        [
            .. Enumerable.Range(1, 3).Select(number =>
            {
                var items = Preset(number);
                var item = items.FirstOrDefault(candidate => candidate.Slot == slot);
                // 이름이 다르면 줄만 봐도 다른 장비라 나머지를 늘어놓지 않는다.
                var differences = item is not null && active is not null && item.Name == active.Name ? EquippedItem.Differences(item, active) : [];
                return new PresetComparison(
                    number == ActivePreset ? $"{number} 적용 중" : $"{number}",
                    item?.Name ?? Cover(items, slot) ?? "비어 있음",
                    item?.StarforceText ?? "",
                    item?.Potential?.Grade ?? "",
                    item?.AdditionalPotential?.Grade ?? "",
                    differences.Count > 0 ? $"다른 점: {string.Join(", ", differences)}" : "");
            }),
        ];
    }

    private static int DifferingSlots(IReadOnlyList<EquippedItem> left, IReadOnlyList<EquippedItem> right) =>
        left.Concat(right).Select(item => item.Slot).Distinct(StringComparer.Ordinal)
            .Count(slot => !EquippedItem.IsSameGear(
                left.FirstOrDefault(item => item.Slot == slot),
                right.FirstOrDefault(item => item.Slot == slot)));

    /// <summary>자리나 이름이 비어 온 장비는 놓을 곳이 없어 뺀다.</summary>
    private static List<EquippedItem> Named(List<EquippedItem> items) => [.. items.Where(item => item.Slot.Length > 0 && item.Name.Length > 0)];
}

/// <param name="Expiry">칭호가 끝나는 때. 기간이 없으면 null.</param>
/// <param name="OptionExpiry">칭호에 붙은 옵션이 끝나는 때. 기간이 없으면 null.</param>
public sealed record EquippedTitle(string Name, Uri? Icon, ItemExpiry? Expiry, ItemExpiry? OptionExpiry)
{
    /// <summary>칭호를 달지 않았으면 이름이 비어 온다.</summary>
    internal static EquippedTitle? Read(JsonElement json) => json.OptionalText("title_name") is { Length: > 0 } name
        ? new(name, json.OptionalNonEmptyUri("title_icon"), ItemExpiry.Read(json, "date_expire"), ItemExpiry.Read(json, "date_option_expire"))
        : null;
}

/// <summary>한 자리의 장비를 프리셋끼리 견준 한 줄. 스타포스나 잠재능력이 없으면 빈칸이다.</summary>
/// <param name="Difference">적용 중인 것과 이름이 같은데 다른 장비면 무엇이 다른지.</param>
public sealed record PresetComparison(string Label, string Name, string StarforceText, string Grade, string AdditionalGrade, string Difference)
{
    public bool HasStarforce => StarforceText.Length > 0;
    public bool HasGrade => Grade.Length > 0;
    public bool HasAdditionalGrade => AdditionalGrade.Length > 0;
    public bool HasDifference => Difference.Length > 0;
    public bool HasMore => HasAdditionalGrade || HasDifference;
    public string AdditionalGradeText => HasAdditionalGrade ? $"에디셔널 {AdditionalGrade}" : "";
}

/// <summary>잠재능력. 줄의 내용까지 같아야 같은 것으로 본다.</summary>
public sealed record Potential(string Grade, IReadOnlyList<string> Lines)
{
    public bool Equals(Potential? other) => other is not null && Grade == other.Grade && Lines.SequenceEqual(other.Lines);

    public override int GetHashCode() => Lines.Aggregate(Grade.GetHashCode(), HashCode.Combine);

    /// <param name="prefix">`potential_option` 또는 `additional_potential_option`.</param>
    internal static Potential? Read(JsonElement json, string prefix) =>
        json.OptionalText($"{prefix}_grade") is { } grade ? new Potential(grade, ReadLines(json, prefix)) : null;

    /// <summary>등급의 이름이 다른 잠재능력과 달리 `soul_potential_option_grade` 가 아니다.</summary>
    internal static Potential? ReadSoul(JsonElement json) =>
        json.OptionalText("soul_potential_grade") is { Length: > 0 } grade ? new Potential(grade, ReadLines(json, "soul_potential_option")) : null;

    private static IReadOnlyList<string> ReadLines(JsonElement json, string prefix) =>
        [.. Enumerable.Range(1, 3).Select(line => json.OptionalText($"{prefix}_{line}")).OfType<string>()];
}

/// <param name="At">끝나는 때. 이미 끝났으면 null.</param>
public sealed record ItemExpiry(DateTimeOffset? At)
{
    /// <summary>기간이 없으면 null.</summary>
    internal static ItemExpiry? Read(JsonElement json, string name) => json.OptionalText(name) is { } text ? Parse(text) : null;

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

    /// <summary>끝난 것으로 치기 시작하는 때. 한국 시각 00:00 으로 온 것은 시각을 적지 않은 것으로 보고 그날까지 센다.</summary>
    internal static DateTimeOffset EndOf(DateTimeOffset at) => at.ToOffset(GameDate.Korea).TimeOfDay == TimeSpan.Zero ? at.AddDays(1) : at;

    /// <summary>끝난 것으로 치기 시작하는 때. 이미 끝났다고 왔으면 null.</summary>
    internal DateTimeOffset? End => At is { } at ? EndOf(at) : null;

    /// <summary>끝나는 날까지 남은 날. 기기가 어디에 있든 한국 날짜로 센다. 끝났으면 null.</summary>
    public int? DaysLeft(DateTimeOffset now) =>
        At is { } at && now < End ? GameDate.Containing(at).Date.DayNumber - GameDate.Containing(now).Date.DayNumber : null;

    /// <summary>한국 시각으로 `2026년 12월 21일 14:30`. 이미 끝났다고 왔으면 "기간 만료".</summary>
    public string DateText => At is { } at ? at.ToOffset(GameDate.Korea).ToString("yyyy년 M월 d일 HH:mm", CultureInfo.InvariantCulture) : "기간 만료";

    /// <summary>"D-3"처럼 짧게.</summary>
    public string BadgeText(DateTimeOffset now) => DaysLeft(now) switch
    {
        null => "만료됨",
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
    /// <summary>착용 레벨. 오지 않았으면 0.</summary>
    public required int Level { get; init; }
    public required int Starforce { get; init; }
    public required ItemOptions Total { get; init; }
    public required ItemOptions Base { get; init; }
    /// <summary>추가 옵션.</summary>
    public required ItemOptions Additional { get; init; }
    /// <summary>주문서 등으로 오른 옵션.</summary>
    public required ItemOptions Scroll { get; init; }
    public required ItemOptions StarforceBonus { get; init; }
    /// <summary>익셉셔널 강화로 붙은 옵션.</summary>
    public required ItemOptions Exceptional { get; init; }
    public required int ExceptionalUpgrades { get; init; }
    public required Potential? Potential { get; init; }
    public required Potential? AdditionalPotential { get; init; }
    public required bool IsPotentialSealed { get; init; }
    public required bool IsAdditionalPotentialSealed { get; init; }
    public required Potential? SoulPotential { get; init; }
    /// <summary>소울 증폭 단계. 없으면 0.</summary>
    public required int SoulAmplification { get; init; }
    /// <summary>주문서로 강화한 횟수.</summary>
    public required int ScrollUpgrades { get; init; }
    public required int ScrollUpgradesLeft { get; init; }
    /// <summary>실패한 주문서를 되돌려 다시 바를 수 있는 횟수.</summary>
    public required int RecoverableUpgrades { get; init; }
    /// <summary>특수 반지(시드링)의 레벨. 다른 장비는 0 으로 온다.</summary>
    public required int SpecialRingLevel { get; init; }
    /// <summary>카르마의 가위를 더 쓸 수 있는 횟수. 횟수가 없는 장비는 null.</summary>
    public required int? ScissorsLeft { get; init; }
    public required string? SoulName { get; init; }
    public required string? SoulOption { get; init; }
    /// <summary>기간제 장비가 아니면 null.</summary>
    public required ItemExpiry? Expiry { get; init; }

    /// <summary>"★22"처럼 짧게. 스타포스가 없으면 빈칸.</summary>
    public string StarforceText => Starforce > 0 ? $"★{Starforce}" : "";

    /// <summary>이름이 같고 다른 것이 없으면(<see cref="Differences"/>) 같은 장비로 본다. 둘 다 비어 있어도 같다.</summary>
    public static bool IsSameGear(EquippedItem? a, EquippedItem? b) =>
        (a is null && b is null)
        || (a is not null && b is not null && a.Name == b.Name && Differences(a, b).Count == 0);

    /// <summary>두 장비에서 서로 다른 것의 이름. 특수 반지 레벨, 가위 횟수, 봉인, 소울 잠재능력, 익셉셔널은 보지 않는다.</summary>
    internal static List<string> Differences(EquippedItem a, EquippedItem b) =>
    [
        .. new (bool IsSame, string Name)[]
        {
            (a.Starforce == b.Starforce, "스타포스"),
            (Equals(a.Potential, b.Potential), "잠재능력"),
            (Equals(a.AdditionalPotential, b.AdditionalPotential), "에디셔널"),
            (a.Additional.IsSame(b.Additional), "추가옵션"),
            (a.Scroll.IsSame(b.Scroll), "주문서"),
            // 소울이 없는 것은 null 로도 빈 글로도 올 수 있다.
            ((a.SoulName ?? "") == (b.SoulName ?? "") && (a.SoulOption ?? "") == (b.SoulOption ?? ""), "소울"),
        }.Where(part => !part.IsSame).Select(part => part.Name),
    ];

    internal static EquippedItem Read(JsonElement json) => new()
    {
        Slot = json.OptionalText("item_equipment_slot") ?? "",
        Part = json.OptionalText("item_equipment_part") ?? "",
        Name = json.OptionalText("item_name") ?? "",
        Icon = json.OptionalUri("item_icon"),
        Level = json.OptionalObject("item_base_option")?.LenientInt("base_equipment_level") ?? 0,
        Starforce = json.FlexibleInteger("starforce") ?? 0,
        Total = ItemOptions.Read(json.OptionalObject("item_total_option")),
        Base = ItemOptions.Read(json.OptionalObject("item_base_option")),
        Additional = ItemOptions.Read(json.OptionalObject("item_add_option")),
        Scroll = ItemOptions.Read(json.OptionalObject("item_etc_option")),
        StarforceBonus = ItemOptions.Read(json.OptionalObject("item_starforce_option")),
        Exceptional = ItemOptions.Read(json.OptionalObject("item_exceptional_option")),
        ExceptionalUpgrades = json.OptionalObject("item_exceptional_option")?.LenientInt("exceptional_upgrade") ?? 0,
        Potential = Models.Potential.Read(json, "potential_option"),
        AdditionalPotential = Models.Potential.Read(json, "additional_potential_option"),
        IsPotentialSealed = json.Flag("potential_option_flag") == true,
        IsAdditionalPotentialSealed = json.Flag("additional_potential_option_flag") == true,
        SoulPotential = Models.Potential.ReadSoul(json),
        SoulAmplification = json.LenientInt("soul_potential_amplified_grade"),
        ScrollUpgrades = json.FlexibleInteger("scroll_upgrade") ?? 0,
        ScrollUpgradesLeft = json.FlexibleInteger("scroll_upgradeable_count") ?? 0,
        RecoverableUpgrades = json.FlexibleInteger("scroll_resilience_count") ?? 0,
        SpecialRingLevel = json.FlexibleInteger("special_ring_level") ?? 0,
        // 교환할 수 없거나 가위 횟수가 없는 장비는 255 로 온다.
        ScissorsLeft = json.FlexibleInteger("cuttable_count") is >= 0 and < 255 and var left ? left : null,
        SoulName = json.OptionalText("soul_name"),
        SoulOption = json.OptionalText("soul_option"),
        Expiry = ItemExpiry.Read(json, "date_expire"),
    };
}
