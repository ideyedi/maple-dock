using System.Text.Json;

namespace MapleDock.Core.Models;

/// <param name="Effect">지금 레벨의 효과.</param>
public sealed record Skill(string Name, int Level, string? Summary, string? Effect, Uri? Icon)
{
    internal static Skill Read(JsonElement json) => new(
        json.Text("skill_name"),
        json.FlexibleInteger("skill_level") ?? 0,
        json.OptionalText("skill_description"),
        json.OptionalText("skill_effect"),
        json.OptionalUri("skill_icon"));
}

/// <summary>한 전직 차수의 스킬.</summary>
public sealed record CharacterSkills(IReadOnlyList<Skill> Skills)
{
    internal static CharacterSkills Read(JsonElement json) => new(json.OptionalItems("character_skill", Skill.Read) ?? []);
}

/// <param name="Received">다른 캐릭터에게서 받은 링크 스킬.</param>
/// <param name="Own">이 캐릭터의 링크 스킬.</param>
public sealed record LinkSkills(IReadOnlyList<Skill> Received, Skill? Own)
{
    internal static LinkSkills Read(JsonElement json) => new(
        json.OptionalItems("character_link_skill", Skill.Read) ?? [],
        json.OptionalObject("character_owned_link_skill") is { } own ? Skill.Read(own) : null);
}
