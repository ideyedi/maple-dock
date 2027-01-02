using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace MapleDock.Core.Models;

/// <summary>장착한 아케인·어센틱 심볼 정보 (`character/symbol-equipment`).</summary>
public sealed record SymbolEquipment(IReadOnlyList<EquippedSymbol> Symbols)
{
    internal static SymbolEquipment Read(JsonElement json) => new(
        json.OptionalItems("symbol", EquippedSymbol.Read) ?? []);

    /// <summary>아케인포스와 어센틱포스는 쓰이는 지역이 달라 더하지 않는다. 심볼이 없는 쪽은 뺀다.</summary>
    internal IEnumerable<string> ForceTexts =>
        from symbol in Symbols
        group (long)symbol.Force by symbol.IsAuthentic into forces
        orderby forces.Key
        select $"{(forces.Key ? "어센틱포스" : "아케인포스")} +{forces.Sum()}";
}

public sealed partial record EquippedSymbol(
    string Name,
    Uri? Icon,
    string? Description,
    string? OtherEffect,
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

    /// <summary>성장치를 다 채워 메소만 내면 레벨이 오른다. 최대 레벨이면 필요한 성장치가 0 이다.</summary>
    public bool CanLevelUp => RequireGrowthCount > 0 && GrowthCount >= RequireGrowthCount;

    /// <summary>다음 레벨까지 더 모을 성장치. 지금 올릴 수 있거나 최대 레벨이면 0.</summary>
    public int GrowthLeft => Math.Max(0, RequireGrowthCount - Math.Max(0, GrowthCount));

    /// <summary>부가 효과의 레벨에 닿았는가. 그 레벨은 "성장 레벨 11 이상: …"처럼 글에만 있어, 읽지 못하면 닿았다고 하지 않는다.</summary>
    public bool HasOtherEffect =>
        OtherEffectLevel().Match(OtherEffect ?? "") is { Success: true } match && Level >= int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);

    [GeneratedRegex("성장 레벨 ([0-9]{1,3}) 이상")]
    private static partial Regex OtherEffectLevel();

    internal static EquippedSymbol Read(JsonElement json) => new(
        Name: json.OptionalText("symbol_name") ?? "",
        Icon: json.OptionalNonEmptyUri("symbol_icon"),
        Description: json.OptionalText("symbol_description"),
        OtherEffect: json.OptionalText("symbol_other_effect_description"),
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
