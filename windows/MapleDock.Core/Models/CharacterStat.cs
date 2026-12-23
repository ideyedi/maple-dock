using System.Text.Json;

namespace MapleDock.Core.Models;

/// <summary>조회한 시점에 적용된 프리셋의 스탯만 온다.</summary>
public sealed record CharacterStat(IReadOnlyList<CharacterStat.Stat> Stats)
{
    public sealed record Stat(string Name, string Value);

    public string? this[string name] => Stats.FirstOrDefault(stat => stat.Name == name)?.Value;

    public long? CombatPower => long.TryParse(this["전투력"], out var power) ? power : null;

    /// <summary>직업에 없는 스탯은 값이 null 로 온다(MP 가 없는 데몬어벤져의 최대 MP). 그 스탯만 뺀다.</summary>
    internal static CharacterStat Read(JsonElement json) => new(
        [.. json.Items("final_stat", stat => (Name: stat.OptionalText("stat_name"), Value: stat.OptionalText("stat_value")))
            .Where(stat => !string.IsNullOrEmpty(stat.Name) && !string.IsNullOrEmpty(stat.Value))
            .Select(stat => new Stat(stat.Name!, stat.Value!))]);
}
