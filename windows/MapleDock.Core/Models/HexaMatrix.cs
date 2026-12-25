using System.Text.Json;

namespace MapleDock.Core.Models;

/// <summary>HEXA 코어 정보 (`character/hexamatrix`).</summary>
public sealed record HexaMatrix(IReadOnlyList<HexaCore> Cores)
{
    private static readonly string[] Types = ["스킬 코어", "마스터리 코어", "강화 코어", "공용 코어"];

    /// <summary>종류별로 묶은 코어. 모르는 종류는 끝의 "기타"에 모으고, 빈 묶음은 없다.</summary>
    public IReadOnlyList<(string Title, IReadOnlyList<HexaCore> Cores)> GroupCores() =>
    [
        .. from core in Cores
           let known = Array.IndexOf(Types, core.Type)
           group core by known < 0 ? Types.Length : known into cores
           orderby cores.Key
           select (cores.Key < Types.Length ? Types[cores.Key] : "기타", (IReadOnlyList<HexaCore>)[.. cores]),
    ];

    internal static HexaMatrix Read(JsonElement json) => new(
        json.OptionalItems("character_hexa_core_equipment", HexaCore.Read) ?? []);
}

/// <param name="EventLevel">이벤트로 받은 레벨. 제 레벨이 0 이어도 온다. 없으면 0.</param>
public sealed record HexaCore(string Name, int Level, int EventLevel, string Type, IReadOnlyList<string> LinkedSkills)
{
    private const int MaxLevel = 30;

    /// <summary>제 레벨과 이벤트 레벨은 더하지 않고 높은 쪽을 본다.</summary>
    private int HigherLevel => Math.Max(Level, EventLevel);

    public bool IsMaxed => HigherLevel >= MaxLevel;

    /// <summary>만렙까지 온 만큼. 0부터 1까지.</summary>
    public double Progress => Math.Clamp((double)HigherLevel / MaxLevel, 0, 1);

    public string LevelText => (Level, EventLevel) switch
    {
        (_, <= 0) => $"Lv. {Level}",
        ( <= 0, _) => $"이벤트 Lv. {EventLevel}",
        _ => $"Lv. {Level} · 이벤트 Lv. {EventLevel}",
    };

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
            json.FlexibleInteger("hexa_core_event_level") ?? 0,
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
    internal static HexaStatCore Read(JsonElement json) => new(
        json.StringOrInt("slot_id", "0"),
        json.OptionalText("main_stat_name") ?? "",
        json.FlexibleInteger("main_stat_level") ?? 0,
        json.OptionalText("sub_stat_name_1") ?? "",
        json.FlexibleInteger("sub_stat_level_1") ?? 0,
        json.OptionalText("sub_stat_name_2") ?? "",
        json.FlexibleInteger("sub_stat_level_2") ?? 0,
        json.FlexibleInteger("stat_grade") ?? 0);
}
