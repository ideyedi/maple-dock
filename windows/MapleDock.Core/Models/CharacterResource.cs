using System.Text.Json;

namespace MapleDock.Core.Models;

/// <summary>캐릭터별로 조회하는 정보. 날짜별 기록을 남기는 단위이기도 하다.</summary>
public sealed class CharacterResource<T>
{
    internal CharacterResource(string name, Func<JsonElement, T> read, Func<T, bool> isEmpty, string? fullPath = null, params (string, string)[] query)
    {
        Name = name;
        FullPath = fullPath ?? $"character/{name}";
        Read = read;
        IsEmpty = isEmpty;
        Query = query;
    }

    /// <summary>저장할 때 구분하는 이름.</summary>
    internal string Name { get; }
    internal string FullPath { get; }
    internal Func<JsonElement, T> Read { get; }
    /// <summary>형식은 맞지만 보여 줄 것이 없는 값. 접속하지 않은 캐릭터는 `{}` 나 null 로 오기도 한다.</summary>
    internal Func<T, bool> IsEmpty { get; }
    internal (string, string)[] Query { get; }
}

public static class CharacterResource
{
    public static CharacterResource<CharacterBasic> Basic { get; } = new("basic", CharacterBasic.Read, _ => false);
    public static CharacterResource<CharacterStat> Stat { get; } = new("stat", CharacterStat.Read, stat => stat.Stats.Count == 0);
    public static CharacterResource<ItemEquipment> ItemEquipment { get; } = new("item-equipment", Models.ItemEquipment.Read, gear => gear.Equipped.Count == 0 && gear.Presets.All(items => items.Count == 0));
    public static CharacterResource<LinkSkills> LinkSkills { get; } = new("link-skill", Models.LinkSkills.Read, links => links.Own is null && links.Received.Count == 0);
    public static CharacterResource<SymbolEquipment> SymbolEquipment { get; } = new("symbol-equipment", Models.SymbolEquipment.Read, symbols => symbols.Symbols.Count == 0);
    public static CharacterResource<HexaMatrix> HexaMatrix { get; } = new("hexamatrix", Models.HexaMatrix.Read, matrix => matrix.Cores.Count == 0);
    public static CharacterResource<HexaMatrixStat> HexaMatrixStat { get; } = new("hexamatrix-stat", Models.HexaMatrixStat.Read, stat => stat.ActiveCores.Count == 0 && stat.PresetCores.Count == 0);
    public static CharacterResource<HyperStat> HyperStat { get; } = new("hyper-stat", Models.HyperStat.Read, stat => stat.IsEmpty);
    public static CharacterResource<Ability> Ability { get; } = new("ability", Models.Ability.Read, ability => ability.IsEmpty);
    public static CharacterResource<SetEffect> SetEffect { get; } = new("set-effect", Models.SetEffect.Read, effect => effect.IsEmpty);
    public static CharacterResource<PetEquipment> PetEquipment { get; } = new("pet-equipment", Models.PetEquipment.Read, pets => pets.Pets.Count == 0);
    public static CharacterResource<CashItemEquipment> CashItemEquipment { get; } = new("cashitem-equipment", Models.CashItemEquipment.Read, cash => cash.Base.Count == 0 && cash.Presets.All(items => items.Count == 0) && cash.Extra.Count == 0);
    public static CharacterResource<CharacterScheduler> Scheduler { get; } = new("scheduler", CharacterScheduler.Read, scheduler => scheduler.IsEmpty, "scheduler/character-state");
    public static CharacterResource<Union> Union { get; } = new("union", Models.Union.Read, union => union.IsEmpty, "user/union");
    public static CharacterResource<UnionRaider> UnionRaider { get; } = new("union-raider", Models.UnionRaider.Read, raider => raider.IsEmpty, "user/union-raider");
    public static CharacterResource<UnionArtifact> UnionArtifact { get; } = new("union-artifact", Models.UnionArtifact.Read, artifact => artifact.IsEmpty, "user/union-artifact");
    public static CharacterResource<UnionChampion> UnionChampion { get; } = new("union-champion", Models.UnionChampion.Read, champion => champion.IsEmpty, "user/union-champion");

    /// <summary>버튼을 눌러야만 받는 것. 하루 한 번 갱신에서 뺀다.</summary>
    internal static IReadOnlyList<string> OnRequest { get; } = [Union.Name, UnionRaider.Name, UnionArtifact.Name, UnionChampion.Name];

    /// <param name="grade">전직 차수(0~6).</param>
    public static CharacterResource<CharacterSkills> Skills(int grade) => Skills($"{grade}");

    /// <param name="gradeKey">`0`, `1`, `1.5`, `2`, `2.5`, `3`, `4`, `5`, `6`, `hyperpassive`, `hyperactive`.</param>
    public static CharacterResource<CharacterSkills> Skills(string gradeKey) =>
        new($"skill-{gradeKey}", CharacterSkills.Read, skills => skills.Skills.Count == 0, "character/skill", ("character_skill_grade", gradeKey));
}
