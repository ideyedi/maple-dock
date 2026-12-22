using System.Text.Json;

namespace MapleDock.Core.Models;

/// <summary>장착한 아케인·어센틱 심볼 정보 (`character/symbol-equipment`).</summary>
public sealed record SymbolEquipment(IReadOnlyList<EquippedSymbol> Symbols)
{
    internal static SymbolEquipment Read(JsonElement json) => new(
        json.OptionalItems("symbol", EquippedSymbol.Read) ?? []);
}

public sealed record EquippedSymbol(
    string Name,
    Uri? Icon,
    string? Description,
    int Force,
    int Level,
    int Str,
    int Dex,
    int Int,
    int Luk,
    int Hp,
    int DropRate,
    int MesoRate,
    int ExpRate,
    int GrowthCount,
    int RequireGrowthCount)
{
    public bool IsAuthentic => Name.Contains("어센틱심볼", StringComparison.Ordinal) || Name.Contains("그랜드", StringComparison.Ordinal);

    public double Progress => RequireGrowthCount > 0
        ? Math.Clamp((double)GrowthCount / RequireGrowthCount, 0, 1)
        : 1;

    internal static EquippedSymbol Read(JsonElement json) => new(
        Name: json.OptionalText("symbol_name") ?? "",
        Icon: json.OptionalNonEmptyUri("symbol_icon"),
        Description: json.OptionalText("symbol_description"),
        Force: json.LenientInt("symbol_force"),
        Level: json.LenientInt("symbol_level"),
        Str: json.LenientInt("symbol_str"),
        Dex: json.LenientInt("symbol_dex"),
        Int: json.LenientInt("symbol_int"),
        Luk: json.LenientInt("symbol_luk"),
        Hp: json.LenientInt("symbol_hp"),
        // 실제 응답에서 `"5%"`, `"0%"`, `""`, `null` 등으로 온다.
        DropRate: json.PercentInt("symbol_drop_rate"),
        MesoRate: json.PercentInt("symbol_meso_rate"),
        ExpRate: json.PercentInt("symbol_exp_rate"),
        GrowthCount: json.LenientInt("symbol_growth_count"),
        RequireGrowthCount: json.LenientInt("symbol_require_growth_count"));
}
