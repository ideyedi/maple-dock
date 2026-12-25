using System.Text.Json;

namespace MapleDock.Core.Models;

/// <summary>장착한 펫과 펫 장비 정보 (`character/pet-equipment`).</summary>
public sealed record PetEquipment(IReadOnlyList<EquippedPet> Pets)
{
    internal static PetEquipment Read(JsonElement json)
    {
        var pets = new List<EquippedPet>();
        for (var index = 1; index <= 3; index++)
        {
            var name = json.OptionalText($"pet_{index}_name");
            if (string.IsNullOrEmpty(name)) continue;
            var gear = json.OptionalObject($"pet_{index}_equipment");
            pets.Add(new EquippedPet(
                Slot: $"펫 {index}",
                Name: name,
                Nickname: json.OptionalText($"pet_{index}_nickname"),
                Icon: json.OptionalNonEmptyUri($"pet_{index}_icon"),
                Expiry: ItemExpiry.Read(json, $"pet_{index}_date_expire"),
                EquipmentName: gear is { } g1 ? g1.OptionalText("item_name") : null,
                EquipmentIcon: gear is { } g2 ? g2.OptionalNonEmptyUri("item_icon") : null,
                EquipmentExpiry: gear is { } g3 ? ItemExpiry.Read(g3, "item_date_expire") : null));
        }
        return new PetEquipment(pets);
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
public sealed record CashItemEquipment(
    int? ActivePreset,
    IReadOnlyList<CashItem> Base,
    IReadOnlyList<IReadOnlyList<CashItem>> Presets)
{
    internal static CashItemEquipment Read(JsonElement json) => new(
        json.OptionalInteger("preset_no"),
        json.OptionalItems("cash_item_equipment_base", CashItem.Read) ?? [],
        [.. Enumerable.Range(1, 3).Select(number => json.OptionalItems($"cash_item_equipment_preset_{number}", CashItem.Read) ?? [])]);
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
        null or < 0 => ExpirationUrgency.Expired,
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
            foreach (var item in cash.Base.Concat(cash.Presets.SelectMany(list => list)))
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

        items.Sort((a, b) => (a.Expiry.At, b.Expiry.At) switch
        {
            (null, not null) => -1,
            (not null, null) => 1,
            ({ } left, { } right) when left != right => left.CompareTo(right),
            _ => string.Compare(a.Name, b.Name, StringComparison.Ordinal),
        });
        return items;
    }
}
