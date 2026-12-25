using System.Text.Json;

namespace MapleDock.Core.Models;

/// <param name="Effect">지금 레벨의 효과.</param>
/// <param name="NextEffect">다음 레벨의 효과. 더 올릴 수 없는 스킬과 내 링크 스킬은 비어 온다.</param>
public sealed record Skill(string Name, int Level, string? Summary, string? Effect, string? NextEffect, Uri? Icon)
{
    internal static Skill Read(JsonElement json) => new(
        json.OptionalText("skill_name")?.Trim() ?? "",
        json.FlexibleInteger("skill_level") ?? 0,
        json.OptionalText("skill_description"),
        json.OptionalText("skill_effect"),
        json.OptionalText("skill_effect_next"),
        json.OptionalNonEmptyUri("skill_icon"));
}

/// <summary>스킬 묶음의 이름.</summary>
public static class SkillTitles
{
    public const string Link = "링크 스킬";

    /// <param name="gradeKey">넥슨 API 의 전직 차수.</param>
    public static string Of(string gradeKey) => gradeKey switch
    {
        "hyperactive" => "하이퍼 액티브",
        "hyperpassive" => "하이퍼 패시브",
        _ => $"{gradeKey}차 스킬",
    };

    /// <summary>묶음을 고르는 버튼의 글자.</summary>
    public static string Short(string title) => title switch
    {
        "하이퍼 액티브" => "하이퍼A",
        "하이퍼 패시브" => "하이퍼P",
        _ when title.EndsWith(" 스킬", StringComparison.Ordinal) => title[..^3],
        _ => title,
    };
}

/// <summary>한 전직 차수의 스킬.</summary>
public sealed record CharacterSkills(IReadOnlyList<Skill> Skills)
{
    internal static CharacterSkills Read(JsonElement json) => new(
        [.. (json.OptionalItems("character_skill", Skill.Read) ?? []).Where(skill => skill.Name.Length > 0)]);
}

/// <param name="Received">다른 캐릭터에게서 받은 링크 스킬.</param>
/// <param name="Own">이 캐릭터의 링크 스킬. Lv.70 미만 등 아직 열리지 않아 비어 오면 null.</param>
public sealed record LinkSkills(IReadOnlyList<Skill> Received, Skill? Own)
{
    internal static LinkSkills Read(JsonElement json)
    {
        var received = (json.OptionalItems("character_link_skill", Skill.Read) ?? [])
            .Where(skill => skill.Name.Length > 0)
            .ToList();
        var own = json.OptionalObject("character_owned_link_skill") is { } rawOwn ? Skill.Read(rawOwn) : null;
        return new(received, own is { Name.Length: > 0 } ? own : null);
    }
}
