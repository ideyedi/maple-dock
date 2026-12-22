using System.Text.Json;

namespace MapleDock.Core.Models;

/// <summary>HEXA 코어 정보 (`character/hexamatrix`).</summary>
public sealed record HexaMatrix(IReadOnlyList<HexaCore> Cores)
{
    internal static HexaMatrix Read(JsonElement json) => new(
        json.OptionalItems("character_hexa_core_equipment", HexaCore.Read) ?? []);
}

public sealed record HexaCore(string Name, int Level, string Type, IReadOnlyList<string> LinkedSkills)
{
    internal static HexaCore Read(JsonElement json)
    {
        var linked = new List<string>();
        if (json.TryGetProperty("linked_skill", out var array) && array.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in array.EnumerateArray())
            {
                if (item.ValueKind == JsonValueKind.String && item.GetString() is { } text) linked.Add(text);
                else if (item.ValueKind == JsonValueKind.Object && item.OptionalText("hexa_skill_id") is { } id) linked.Add(id);
            }
        }
        return new HexaCore(
            json.OptionalText("hexa_core_name") ?? "",
            json.FlexibleInteger("hexa_core_level") ?? 0,
            json.OptionalText("hexa_core_type") ?? "",
            linked);
    }
}

/// <summary>HEXA 매트릭스 설정 스탯 정보 (`character/hexamatrix-stat`).</summary>
public sealed record HexaMatrixStat(IReadOnlyList<HexaStatCore> ActiveCores, IReadOnlyList<HexaStatCore> PresetCores)
{
    internal static HexaMatrixStat Read(JsonElement json) => new(
        ReadCores(json, "character_hexa_stat_core", "character_hexa_stat_core_2", "character_hexa_stat_core_3", "character_hexa_stat_core_4"),
        ReadCores(json, "preset_hexa_stat_core", "preset_hexa_stat_core_2", "preset_hexa_stat_core_3", "preset_hexa_stat_core_4"));

    private static List<HexaStatCore> ReadCores(JsonElement json, params string[] keys)
    {
        var cores = new List<HexaStatCore>();
        foreach (var key in keys)
        {
            if (json.OptionalItems(key, HexaStatCore.Read) is { } list) cores.AddRange(list);
        }
        return cores;
    }
}

public sealed record HexaStatCore(
    string SlotId,
    string MainStatName,
    int MainStatLevel,
    string SubStatName1,
    int SubStatLevel1,
    string SubStatName2,
    int SubStatLevel2,
    int StatGrade)
{
    internal static HexaStatCore Read(JsonElement json)
    {
        var slotId = "0";
        if (json.TryGetProperty("slot_id", out var slot))
        {
            if (slot.ValueKind == JsonValueKind.String && slot.GetString() is { } text) slotId = text;
            else if (slot.ValueKind == JsonValueKind.Number && slot.TryGetInt32(out var num)) slotId = num.ToString();
        }
        return new HexaStatCore(
            slotId,
            json.OptionalText("main_stat_name") ?? "",
            json.FlexibleInteger("main_stat_level") ?? 0,
            json.OptionalText("sub_stat_name_1") ?? "",
            json.FlexibleInteger("sub_stat_level_1") ?? 0,
            json.OptionalText("sub_stat_name_2") ?? "",
            json.FlexibleInteger("sub_stat_level_2") ?? 0,
            json.FlexibleInteger("stat_grade") ?? 0);
    }
}
