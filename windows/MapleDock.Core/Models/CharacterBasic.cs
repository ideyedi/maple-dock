using System.Text.Json;

namespace MapleDock.Core.Models;

/// <param name="ExperienceRate">현재 레벨에서 채운 경험치 비율(%). 응답 그대로의 문자열이다.</param>
/// <param name="CreatedOn">생성일. 응답은 `2024-02-03T00:00+09:00` 형식이다.</param>
public sealed record CharacterBasic(
    string Name,
    string World,
    string Job,
    int Level,
    long Experience,
    string ExperienceRate,
    string? Guild,
    Uri? Image,
    GameDate? CreatedOn)
{
    internal static CharacterBasic Read(JsonElement json) => new(
        json.Text("character_name"),
        json.Text("world_name"),
        json.Text("character_class"),
        (int)json.Integer("character_level"),
        json.Integer("character_exp"),
        json.Text("character_exp_rate"),
        json.OptionalText("character_guild_name"),
        json.OptionalUri("character_image"),
        json.OptionalText("character_date_create") is { Length: >= 10 } text ? GameDate.Parse(text[..10]) : null);
}
