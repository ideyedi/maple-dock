using System.Text.Json;

namespace MapleDock.Core.Models;

/// <summary>캐릭터별로 조회하는 정보. 날짜별 기록을 남기는 단위이기도 하다.</summary>
public sealed class CharacterResource<T>
{
    internal CharacterResource(string name, Func<JsonElement, T> read, string? path = null, params (string, string)[] query)
    {
        Name = name;
        Path = path ?? name;
        Read = read;
        Query = query;
    }

    /// <summary>저장할 때 구분하는 이름.</summary>
    internal string Name { get; }
    internal string Path { get; }
    internal Func<JsonElement, T> Read { get; }
    internal (string, string)[] Query { get; }
}

public static class CharacterResource
{
    public static CharacterResource<CharacterBasic> Basic { get; } = new("basic", CharacterBasic.Read);
    public static CharacterResource<CharacterStat> Stat { get; } = new("stat", CharacterStat.Read);
    public static CharacterResource<ItemEquipment> ItemEquipment { get; } = new("item-equipment", Models.ItemEquipment.Read);
    public static CharacterResource<LinkSkills> LinkSkills { get; } = new("link-skill", Models.LinkSkills.Read);

    /// <param name="grade">전직 차수(4, 5, 6).</param>
    public static CharacterResource<CharacterSkills> Skills(int grade) =>
        new($"skill-{grade}", CharacterSkills.Read, "skill", ("character_skill_grade", $"{grade}"));
}
