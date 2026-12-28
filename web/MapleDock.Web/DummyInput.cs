using System.Text.Json;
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

    /// <summary>방금 받은 스탯의 응답. 저장한 것이 없을 때만 온다.</summary>
    public JsonElement? Stat { get; init; }

    public static DummyInput Read(ReadOnlySpan<byte> json) => JsonSerializer.Deserialize<DummyInput>(json, JsonSerializerOptions.Web) ?? throw new JsonException();

    public IReadOnlyList<Potion> PickedPotions => Potion.Of((Potions ?? []).OfType<string>());

    /// <summary>적은 것이 모두 읽혔을 때만 있다.</summary>
    /// <exception cref="JsonException">저장한 스탯이 우리가 준 것이 아니다.</exception>
    public DummyDamage? Record()
    {
        var state = State ?? (Stat is null ? null : Fragments.DecodeReadable(CharacterResource.Stat, Stat, "stat", []) is { } stat ? DummyState.From(stat) : new DummyState(null, null, null));
        if (state is { Power: <= 0 } or { Damage.Attack: <= 0 }) throw new JsonException();
        return DummyDamage.ReadTotal(Damage) is { } total && DummyDamage.ReadSeconds(Time) is { } seconds && (double)total / seconds >= DummyDamage.LeastPerSecond
                ? new DummyDamage(total, seconds, state)
                : null;
    }
}
