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
/// <param name="PresetCores">코어마다 갈아 끼울 수 있는 칸. 쓰지 않는 칸은 이름이 비어 와서 뺀다.</param>
public sealed record HexaMatrixStat(IReadOnlyList<HexaStatCore> ActiveCores, IReadOnlyList<HexaStatCore> PresetCores)
{
    internal static HexaMatrixStat Read(JsonElement json) => new(
        ReadCores(json, "character_hexa_stat_core"),
        [.. ReadCores(json, "preset_hexa_stat_core").Where(core => core.MainStatName.Length > 0)]);

    /// <summary>첫 코어의 이름에만 번호가 없다.</summary>
    private static List<HexaStatCore> ReadCores(JsonElement json, string name) =>
    [
        .. Enumerable.Range(1, 4).SelectMany(number =>
            json.OptionalItems(number == 1 ? name : $"{name}_{number}", item => HexaStatCore.Read(item, number)) ?? []),
    ];
}

/// <param name="Number">몇 번째 HEXA 스탯인지(1~4). 응답의 항목 이름에서 안다.</param>
/// <param name="Slot">그 코어 안의 칸. 0 부터이고 코어마다 다시 센다.</param>
public sealed record HexaStatCore(
    int Number,
    int Slot,
    string MainStatName,
    int MainStatLevel,
    string SubStatName1,
    int SubStatLevel1,
    string SubStatName2,
    int SubStatLevel2,
    int StatGrade)
{
    public string Title => $"HEXA 스탯 {(Number switch { 1 => "I", 2 => "II", 3 => "III", _ => "IV" })}";

    public string PresetTitle => $"{Title} · 프리셋 {Slot + 1}";

    internal static HexaStatCore Read(JsonElement json, int number) => new(
        number,
        json.LenientInt("slot_id"),
        json.OptionalText("main_stat_name") ?? "",
        json.FlexibleInteger("main_stat_level") ?? 0,
        json.OptionalText("sub_stat_name_1") ?? "",
        json.FlexibleInteger("sub_stat_level_1") ?? 0,
        json.OptionalText("sub_stat_name_2") ?? "",
        json.FlexibleInteger("sub_stat_level_2") ?? 0,
        json.FlexibleInteger("stat_grade") ?? 0);
}
