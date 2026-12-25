using System.Text.Json;

namespace MapleDock.Core.Models;

/// <param name="ExperienceRate">현재 레벨에서 채운 경험치 비율(%). 응답 그대로의 문자열이고, 비어 오면 null.</param>
/// <param name="CreatedOn">생성일. 응답은 `2024-02-03T00:00+09:00` 형식이다.</param>
public sealed record CharacterBasic(
    string Name,
    string World,
    string Job,
    int Level,
    string? ExperienceRate,
    string? Guild,
    Uri? Image,
    GameDate? CreatedOn)
{
    /// <exception cref="NoCharacterDataException">오래 접속하지 않은 캐릭터는 모든 값이 null 로 온다.</exception>
    internal static CharacterBasic Read(JsonElement json) => new(
        json.OptionalText("character_name") ?? throw new NoCharacterDataException(),
        json.Text("world_name"),
        json.Text("character_class"),
        json.Integer("character_level"),
        json.OptionalText("character_exp_rate"),
        json.OptionalText("character_guild_name"),
        json.OptionalUri("character_image"),
        json.OptionalText("character_date_create") is { Length: >= 10 } text ? GameDate.Parse(text[..10]) : null);
}

/// <summary>응답은 왔지만 넥슨에 그 캐릭터의 정보가 없다.</summary>
public sealed class NoCharacterDataException() : JsonException("character_name: 값이 없음");
