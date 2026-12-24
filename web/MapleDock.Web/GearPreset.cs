using MapleDock.Core.Models;

namespace MapleDock.Web;

/// <summary>프리셋 하나의 장비. 같은 자리에 둘이 오면 앞의 것을 쓴다.</summary>
public sealed class GearPreset(int number, IReadOnlyList<EquippedItem> items)
{
    private readonly Dictionary<string, EquippedItem> worn = items.DistinctBy(item => item.Slot).ToDictionary(item => item.Slot);

    public int Number => number;
    public IReadOnlyList<EquippedItem> Items => items;

    public EquippedItem? this[string slot] => worn.GetValueOrDefault(slot);

    public bool Differs(GearPreset other, string slot) => !EquipmentRules.SameGear(this[slot], other[slot]);

    public int DifferingSlots(GearPreset other) => worn.Keys.Union(other.worn.Keys).Count(slot => Differs(other, slot));
}
