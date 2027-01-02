using System.Text.Json;

namespace MapleDock.Core.Models;

public enum ItemOption
{
    Str, Dex, Int, Luk, MaxHp, MaxMp, MaxHpRate, MaxMpRate, AttackPower, MagicPower,
    Armor, Speed, Jump, BossDamage, IgnoreArmor, Damage, AllStat,
}

/// <summary>장비 옵션 수치. 옵션 종류마다 오는 항목이 달라 없는 항목은 0 으로 본다.</summary>
public sealed class ItemOptions
{
    private static readonly (ItemOption Option, string Name)[] Names =
    [
        (ItemOption.Str, "str"), (ItemOption.Dex, "dex"), (ItemOption.Int, "int"), (ItemOption.Luk, "luk"),
        (ItemOption.MaxHp, "max_hp"), (ItemOption.MaxMp, "max_mp"),
        (ItemOption.MaxHpRate, "max_hp_rate"), (ItemOption.MaxMpRate, "max_mp_rate"),
        (ItemOption.AttackPower, "attack_power"), (ItemOption.MagicPower, "magic_power"),
        (ItemOption.Armor, "armor"), (ItemOption.Speed, "speed"), (ItemOption.Jump, "jump"),
        (ItemOption.BossDamage, "boss_damage"), (ItemOption.IgnoreArmor, "ignore_monster_armor"),
        (ItemOption.Damage, "damage"), (ItemOption.AllStat, "all_stat"),
    ];

    private readonly Dictionary<ItemOption, int> values = [];

    public int this[ItemOption option] => values.GetValueOrDefault(option);

    /// <summary>붙은 것이 하나라도 있는가.</summary>
    public bool HasAny => values.Count > 0;

    /// <summary>모든 옵션의 수치가 같은가.</summary>
    public bool IsSame(ItemOptions other) => Names.All(entry => this[entry.Option] == other[entry.Option]);

    internal static ItemOptions Read(JsonElement? json)
    {
        var options = new ItemOptions();
        if (json is not { } element) return options;
        foreach (var (option, name) in Names)
        {
            if (element.FlexibleInteger(name) is { } value and not 0) options.values[option] = value;
        }
        return options;
    }
}
