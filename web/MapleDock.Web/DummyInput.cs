using System.Runtime.InteropServices;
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

    /// <summary>저장한 기록을 다시 그릴 때만 오는 바로 앞의 기록. 깨졌어도 적은 것은 셈해야 해 따로 읽는다.</summary>
    public JsonElement? Before { get; init; }

    /// <summary>받아 둔 스탯의 응답.</summary>
    public JsonElement? Stat { get; init; }

    /// <summary>받아 둔 장비의 응답. 공격력%를 읽는 데만 쓴다.</summary>
    [JsonPropertyName("item-equipment")]
    public JsonElement? Gear { get; init; }

    public static DummyInput Read(ReadOnlySpan<byte> json) => JsonSerializer.Deserialize<DummyInput>(json, JsonSerializerOptions.Web) ?? throw new JsonException();

    public IReadOnlyList<Potion> PickedPotions => Potion.Of((Potions ?? []).OfType<string>());

    public DummyEntry Entry => new(Damage ?? "", Time ?? "");

    /// <summary>셈에 쓸 스탯. 저장한 것에 공격력%가 없으면 받아 둔 장비에서 채운다. 받은 적이 없으면 null.</summary>
    /// <exception cref="JsonException">저장한 스탯이 우리가 준 것이 아니다.</exception>
    public DummyState? ReadState()
    {
        if (State is { IsBroken: true }) throw new JsonException();
        var received = Stat is null ? null
            : Fragments.DecodeReadable(CharacterResource.Stat, Stat, "stat", []) is { } stat ? DummyState.From(stat, Fragments.DecodeReadable(CharacterResource.ItemEquipment, Gear, "item-equipment", []))
            : new DummyState(null, null, null);
        return State?.Fill(received?.Damage?.AttackPercent) ?? received;
    }

    /// <summary>바로 앞의 기록과 견준 한 줄. 앞의 것이 없거나 읽지 못하면 null.</summary>
    public string? ChangeText(DummyDamage now)
    {
        try
        {
            return Before is { } json && Read(JsonMarshal.GetRawUtf8Value(json)) is var before && GameDate.Parse(before.Date ?? "") is { } day && before.Record(before.ReadState()) is { } last
                ? new DummyDamageModel(now).ChangeSince(last, day, GameDate.Containing(DateTimeOffset.UtcNow))
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>적은 것이 모두 읽혔을 때만 있다.</summary>
    public DummyDamage? Record(DummyState? state) => Entry.Record(state);
}
