using System.Text.Json;

namespace MapleDock.Core.Models;

/// <summary>조회한 시점에 적용된 프리셋의 스탯만 온다.</summary>
public sealed record CharacterStat(IReadOnlyList<CharacterStat.Stat> Stats)
{
    public sealed record Stat(string Name, string Value);

    public string? this[string name] => Stats.FirstOrDefault(stat => stat.Name == name)?.Value;

    public long? CombatPower => long.TryParse(this["전투력"], out var power) ? power : null;

    internal static CharacterStat Read(JsonElement json) => new(
        json.Items("final_stat", stat => new Stat(stat.Text("stat_name"), stat.Text("stat_value"))));
}
