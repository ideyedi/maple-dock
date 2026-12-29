using System.Text.Json;
using System.Text.Json.Serialization;
using MapleDock.Core.Bosses;
using MapleDock.Core.Models;
using MapleDock.Core.OpenApi;

namespace MapleDock.Web;

/// <summary>브라우저에 저장해 둔 허수딜 기록이나 도구에서 적고 있는 것. 피해량과 시간은 사람이 적은 글자 그대로다.</summary>
public sealed class DummyInput
{
    public string? Damage { get; init; }
    public string? Time { get; init; }

    /// <summary>지금 켠 물약의 이름. 기록과 함께 두지 않고 일정 탭과 나눠 쓴다.</summary>
    public IReadOnlyList<string?>? Potions { get; init; }

    /// <summary>저장한 날(한국 시각).</summary>
    public string? Date { get; init; }

    /// <summary>저장할 때 서버가 풀어 준 스탯. 브라우저는 뜻을 모른 채 두었다 돌려준다.</summary>
    public DummyState? State { get; init; }

    /// <summary>받아 둔 스탯의 응답.</summary>
    public JsonElement? Stat { get; init; }

    /// <summary>받아 둔 장비의 응답. 공격력%를 읽는 데만 쓴다.</summary>
    [JsonPropertyName("item-equipment")]
    public JsonElement? Gear { get; init; }

    public static DummyInput Read(ReadOnlySpan<byte> json) => JsonSerializer.Deserialize<DummyInput>(json, JsonSerializerOptions.Web) ?? throw new JsonException();

    public IReadOnlyList<Potion> PickedPotions => Potion.Of((Potions ?? []).OfType<string>());

    /// <summary>셈에 쓸 스탯. 저장한 것에 공격력%가 없으면 받아 둔 장비에서 채운다. 받은 적이 없으면 null.</summary>
    /// <exception cref="JsonException">저장한 스탯이 우리가 준 것이 아니다.</exception>
    public DummyState? ReadState()
    {
        if (State is { Power: <= 0 } or { Damage.Attack: <= 0 } or { Damage.AttackPercent.Value: not (>= 0 and <= GearAttackPercent.Most) }) throw new JsonException();
        var received = Stat is null ? null
            : Fragments.DecodeReadable(CharacterResource.Stat, Stat, "stat", []) is { } stat ? DummyState.From(stat, Fragments.DecodeReadable(CharacterResource.ItemEquipment, Gear, "item-equipment", []))
            : new DummyState(null, null, null);
        return State is { Damage: { AttackPercent: null } damage } ? State with { Damage = damage with { AttackPercent = received?.Damage?.AttackPercent } } : State ?? received;
    }

    /// <summary>적은 것이 모두 읽혔을 때만 있다.</summary>
    public DummyDamage? Record(DummyState? state) =>
        DummyDamage.ReadTotal(Damage) is { } total && DummyDamage.ReadSeconds(Time) is { } seconds && (double)total / seconds >= DummyDamage.LeastPerSecond
            ? new DummyDamage(total, seconds, state)
            : null;
}
