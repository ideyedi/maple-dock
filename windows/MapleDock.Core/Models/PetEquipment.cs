using System.Text.Json;

namespace MapleDock.Core.Models;

/// <summary>장착한 펫과 펫 장비 정보 (`character/pet-equipment`).</summary>
/// <param name="Pets">캐릭터의 펫과, 켜 두었으면 월드 공유 펫이나 월드 링크 펫.</param>
public sealed record PetEquipment(IReadOnlyList<EquippedPet> Pets)
{
    internal static PetEquipment Read(JsonElement json)
    {
        var pets = ReadPets(json, "pet", "펫");
        switch (json.OptionalText("pet_activate_flag"))
        {
            case "1": pets.AddRange(ReadPets(json, "world_share_pet", "월드 공유 펫")); break;
            case "2": pets.AddRange(ReadPets(json, "world_link_pet", "월드 링크 펫")); break;
        }
        return new PetEquipment(pets);
    }

    private static List<EquippedPet> ReadPets(JsonElement json, string prefix, string title)
    {
        var pets = new List<EquippedPet>();
        for (var index = 1; index <= 3; index++)
        {
            var name = json.OptionalText($"{prefix}_{index}_name");
            if (string.IsNullOrEmpty(name)) continue;
            var gear = json.OptionalObject($"{prefix}_{index}_equipment");
            pets.Add(new EquippedPet(
                Slot: $"{title} {index}",
                Name: name,
                Nickname: json.OptionalText($"{prefix}_{index}_nickname"),
                Icon: json.OptionalNonEmptyUri($"{prefix}_{index}_icon"),
                Expiry: ItemExpiry.Read(json, $"{prefix}_{index}_date_expire"),
                EquipmentName: gear is { } g1 ? g1.OptionalText("item_name") : null,
                EquipmentIcon: gear is { } g2 ? g2.OptionalNonEmptyUri("item_icon") : null,
                EquipmentExpiry: gear is { } g3 ? ItemExpiry.Read(g3, "item_date_expire") : null));
        }
        return pets;
    }
}

public sealed record EquippedPet(
    string Slot,
    string Name,
    string? Nickname,
    Uri? Icon,
    ItemExpiry? Expiry,
    string? EquipmentName,
    Uri? EquipmentIcon,
    ItemExpiry? EquipmentExpiry);

/// <summary>장착한 캐시 장비 정보 (`character/cashitem-equipment`).</summary>
/// <param name="Extra">제로의 베타와 엔젤릭버스터의 드레스 업 모드에서 입은 것, 켜 둔 월드 공유 마스터라벨. 자리 앞에 어디의 것인지 붙인다.</param>
public sealed record CashItemEquipment(
    int? ActivePreset,
    IReadOnlyList<CashItem> Base,
    IReadOnlyList<IReadOnlyList<CashItem>> Presets,
    IReadOnlyList<CashItem> Extra)
{
    internal static CashItemEquipment Read(JsonElement json)
    {
        List<CashItem> Items(string name) => json.OptionalItems(name, CashItem.Read) ?? [];
        IEnumerable<CashItem> Titled(string title, string name) => Items(name).Select(item => item with { Slot = $"{title} {item.Slot}" });

        var look = json.OptionalText("character_class") == "제로" ? "베타" : "드레스 업";
        return new(
            json.OptionalInteger("preset_no"),
            Items("cash_item_equipment_base"),
            [.. Enumerable.Range(1, 3).Select(number => Items($"cash_item_equipment_preset_{number}"))],
            [
                .. new[] { "base", "preset_1", "preset_2", "preset_3" }.SelectMany(name => Titled(look, $"additional_cash_item_equipment_{name}")),
                .. json.OptionalText("world_share_master_label_activate_flag") == "1" ? Titled("월드 공유", "world_share_master_label_base") : [],
            ]);
    }
}

public sealed record CashItem(
    string Part,
    string Slot,
    string Name,
    Uri? Icon,
    ItemExpiry? Expiry,
    ItemExpiry? OptionExpiry,
    string? Label)
{
    internal static CashItem Read(JsonElement json)
    {
        var part = json.OptionalText("cash_item_equipment_part") ?? "";
        return new CashItem(
            Part: part,
            Slot: json.OptionalText("cash_item_equipment_slot") ?? part,
            Name: json.OptionalText("cash_item_name") ?? "",
            Icon: json.OptionalNonEmptyUri("cash_item_icon"),
            Expiry: ItemExpiry.Read(json, "date_expire"),
            OptionExpiry: ItemExpiry.Read(json, "date_option_expire"),
            Label: json.OptionalText("cash_item_label"));
    }
}

public enum ExpirationCategory
{
    Equipment,
    Pet,
    Cash,
}

public enum ExpirationUrgency
{
    Expired,
    Soon,
    Upcoming,
    Later,
}

public sealed record ExpirationSummary(int Expired, int WithinWeek, int WithinMonth)
{
    public int UrgentCount => Expired + WithinWeek;

    /// <summary>다음에 끝나는 때. 이때가 지나면 날이 그대로여도 다시 세야 한다. 더 끝날 것이 없으면 null.</summary>
    public static DateTimeOffset? NextEnd(IEnumerable<ExpirationItem> items, DateTimeOffset now) => items.Select(item => item.Expiry.End).Where(end => end > now).Min();

    /// <summary>다음에 끝날 때까지 남은 밀리초. 때를 그대로 보내면 시계가 서버와 다른 기기에서 어긋난다.</summary>
    public static long? EndsIn(IEnumerable<ExpirationItem> items, DateTimeOffset now) => NextEnd(items, now) is { } end ? (long)Math.Ceiling((end - now).TotalMilliseconds) : null;

    public static ExpirationSummary From(IEnumerable<ExpirationItem> items, DateTimeOffset? now = null)
    {
        var at = now ?? DateTimeOffset.UtcNow;
        var expired = 0;
        var week = 0;
        var month = 0;
        foreach (var item in items)
        {
            switch (item.Urgency(at))
            {
                case ExpirationUrgency.Expired: expired++; break;
                case ExpirationUrgency.Soon: week++; break;
                case ExpirationUrgency.Upcoming: month++; break;
            }
        }
        return new ExpirationSummary(expired, week, month);
    }
}

/// <summary>장비·펫·캐시 응답에서 모은 기간 만료 항목.</summary>
public sealed record ExpirationItem(
    string Id,
    ExpirationCategory Category,
    string Slot,
    string Name,
    Uri? Icon,
    ItemExpiry Expiry)
{
    public ExpirationUrgency Urgency(DateTimeOffset now) => Expiry.DaysLeft(now) switch
    {
        null => ExpirationUrgency.Expired,
        <= 7 => ExpirationUrgency.Soon,
        <= 30 => ExpirationUrgency.Upcoming,
        _ => ExpirationUrgency.Later,
    };

    public string CategoryLabel => Category switch
    {
        ExpirationCategory.Equipment => "장비",
        ExpirationCategory.Pet => "펫",
        ExpirationCategory.Cash => "캐시",
        _ => "",
    };

    /// <summary>만료된 것을 앞에, 남은 기간이 짧은 순으로 정렬한다.</summary>
    public static List<ExpirationItem> Collect(ItemEquipment? equipment, PetEquipment? pets, CashItemEquipment? cash)
    {
        var items = new List<ExpirationItem>();

        if (equipment is not null)
        {
            foreach (var item in equipment.Equipped)
            {
                if (item.Expiry is not { } expiry) continue;
                items.Add(new ExpirationItem($"eq:{item.Slot}:{item.Name}", ExpirationCategory.Equipment, item.Slot, item.Name, item.Icon, expiry));
            }
            // 같은 반지나 펜던트가 프리셋마다 다른 자리에 있을 수 있어, 자리가 아니라 이름과 끝나는 때로 가린다.
            var seen = equipment.Equipped.Select(item => (item.Name, item.Expiry)).ToHashSet();
            foreach (var number in Enumerable.Range(1, 3))
            {
                foreach (var item in equipment.Preset(number))
                {
                    if (item.Expiry is not { } expiry || !seen.Add((item.Name, expiry))) continue;
                    items.Add(new ExpirationItem($"eq-{number}:{item.Slot}:{item.Name}", ExpirationCategory.Equipment, $"프리셋 {number} {item.Slot}", item.Name, item.Icon, expiry));
                }
            }
            if (equipment.Title is { } title)
            {
                if (title.Expiry is { } expiry) items.Add(new ExpirationItem("title", ExpirationCategory.Equipment, "칭호", title.Name, title.Icon, expiry));
                if (title.OptionExpiry is { } optionExpiry) items.Add(new ExpirationItem("title-opt", ExpirationCategory.Equipment, "칭호 옵션", title.Name, title.Icon, optionExpiry));
            }
        }

        if (pets is not null)
        {
            foreach (var pet in pets.Pets)
            {
                if (pet.Expiry is { } expiry)
                {
                    var displayName = string.IsNullOrEmpty(pet.Nickname) ? pet.Name : $"{pet.Nickname} ({pet.Name})";
                    items.Add(new ExpirationItem($"pet:{pet.Slot}:{pet.Name}", ExpirationCategory.Pet, pet.Slot, displayName, pet.Icon, expiry));
                }
                if (pet.EquipmentExpiry is { } gearExpiry && !string.IsNullOrEmpty(pet.EquipmentName))
                {
                    items.Add(new ExpirationItem($"pet-eq:{pet.Slot}:{pet.EquipmentName}", ExpirationCategory.Pet, $"{pet.Slot} 장비", pet.EquipmentName, pet.EquipmentIcon, gearExpiry));
                }
            }
        }

        if (cash is not null)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var item in cash.Base.Concat(cash.Presets.SelectMany(list => list)).Concat(cash.Extra))
            {
                var key = $"{item.Slot}:{item.Name}";
                if (!seen.Add(key)) continue;
                if (item.Expiry is { } expiry)
                {
                    items.Add(new ExpirationItem($"cash:{key}", ExpirationCategory.Cash, item.Slot, item.Name, item.Icon, expiry));
                }
                if (item.OptionExpiry is { } optionExpiry)
                {
                    items.Add(new ExpirationItem($"cash-opt:{key}", ExpirationCategory.Cash, $"{item.Slot} 옵션", item.Name, item.Icon, optionExpiry));
                }
            }
        }

        items.Sort((a, b) => (a.Expiry.End, b.Expiry.End) switch
        {
            (null, not null) => -1,
            (not null, null) => 1,
            ({ } left, { } right) when left != right => left.CompareTo(right),
            _ => string.Compare(a.Name, b.Name, StringComparison.Ordinal),
        });
        return items;
    }
}
