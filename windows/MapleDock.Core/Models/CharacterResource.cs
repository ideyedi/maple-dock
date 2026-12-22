using System.Text.Json;

namespace MapleDock.Core.Models;

/// <summary>캐릭터별로 조회하는 정보. 날짜별 기록을 남기는 단위이기도 하다.</summary>
public sealed class CharacterResource<T>
{
    internal CharacterResource(string name, Func<JsonElement, T> read, string? fullPath = null, params (string, string)[] query)
    {
        Name = name;
        FullPath = fullPath ?? $"character/{name}";
        Read = read;
        Query = query;
    }

    /// <summary>저장할 때 구분하는 이름.</summary>
    internal string Name { get; }
    internal string FullPath { get; }
    internal Func<JsonElement, T> Read { get; }
    internal (string, string)[] Query { get; }
}

public static class CharacterResource
{
    public static CharacterResource<CharacterBasic> Basic { get; } = new("basic", CharacterBasic.Read);
    public static CharacterResource<CharacterStat> Stat { get; } = new("stat", CharacterStat.Read);
    public static CharacterResource<ItemEquipment> ItemEquipment { get; } = new("item-equipment", Models.ItemEquipment.Read);
    public static CharacterResource<LinkSkills> LinkSkills { get; } = new("link-skill", Models.LinkSkills.Read);
    public static CharacterResource<SymbolEquipment> SymbolEquipment { get; } = new("symbol-equipment", Models.SymbolEquipment.Read);
    public static CharacterResource<HexaMatrix> HexaMatrix { get; } = new("hexamatrix", Models.HexaMatrix.Read);
    public static CharacterResource<HexaMatrixStat> HexaMatrixStat { get; } = new("hexamatrix-stat", Models.HexaMatrixStat.Read);
    public static CharacterResource<PetEquipment> PetEquipment { get; } = new("pet-equipment", Models.PetEquipment.Read);
    public static CharacterResource<CashItemEquipment> CashItemEquipment { get; } = new("cashitem-equipment", Models.CashItemEquipment.Read);
    public static CharacterResource<CharacterScheduler> Scheduler { get; } = new("scheduler", CharacterScheduler.Read, "scheduler/character-state");

    /// <param name="grade">전직 차수(0~6).</param>
    public static CharacterResource<CharacterSkills> Skills(int grade) => Skills($"{grade}");

    /// <param name="gradeKey">`0`, `1`, `1.5`, `2`, `2.5`, `3`, `4`, `5`, `6`, `hyperpassive`, `hyperactive`.</param>
    public static CharacterResource<CharacterSkills> Skills(string gradeKey) =>
        new($"skill-{gradeKey}", CharacterSkills.Read, "character/skill", ("character_skill_grade", gradeKey));
}
