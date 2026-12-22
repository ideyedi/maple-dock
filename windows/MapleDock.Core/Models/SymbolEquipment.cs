using System.Globalization;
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
        Icon: ParseOptionalUri(json, "symbol_icon"),
        Description: json.OptionalText("symbol_description"),
        Force: ParseStatInt(json, "symbol_force"),
        Level: ParseStatInt(json, "symbol_level"),
        Str: ParseStatInt(json, "symbol_str"),
        Dex: ParseStatInt(json, "symbol_dex"),
        Int: ParseStatInt(json, "symbol_int"),
        Luk: ParseStatInt(json, "symbol_luk"),
        Hp: ParseStatInt(json, "symbol_hp"),
        // 실제 응답에서 `"5%"`, `"0%"`, `""`, `null` 등으로 온다.
        DropRate: ParsePercentInt(json, "symbol_drop_rate"),
        MesoRate: ParsePercentInt(json, "symbol_meso_rate"),
        ExpRate: ParsePercentInt(json, "symbol_exp_rate"),
        GrowthCount: ParseStatInt(json, "symbol_growth_count"),
        RequireGrowthCount: ParseStatInt(json, "symbol_require_growth_count"));

    private static Uri? ParseOptionalUri(JsonElement json, string name)
    {
        var text = json.OptionalText(name);
        return string.IsNullOrWhiteSpace(text) ? null : Uri.TryCreate(text, UriKind.Absolute, out var uri) ? uri : null;
    }

    private static int ParseStatInt(JsonElement json, string name)
    {
        if (!json.TryGetProperty(name, out var value) || value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined) return 0;
        if (value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number)) return number;
        if (value.ValueKind == JsonValueKind.String)
        {
            var text = value.GetString()?.Trim();
            if (string.IsNullOrEmpty(text)) return 0;
            if (int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed)) return parsed;
        }
        return 0;
    }

    private static int ParsePercentInt(JsonElement json, string name)
    {
        if (!json.TryGetProperty(name, out var value) || value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined) return 0;
        if (value.ValueKind == JsonValueKind.Number)
        {
            if (value.TryGetInt32(out var number)) return number;
            if (value.TryGetDouble(out var d) && double.IsFinite(d)) return (int)Math.Round(d);
        }
        if (value.ValueKind == JsonValueKind.String)
        {
            var cleaned = value.GetString()?.Trim().Replace("%", "", StringComparison.Ordinal);
            if (string.IsNullOrEmpty(cleaned)) return 0;
            if (int.TryParse(cleaned, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed)) return parsed;
            if (double.TryParse(cleaned, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) && double.IsFinite(d))
            {
                return (int)Math.Round(d);
            }
        }
        return 0;
    }
}
