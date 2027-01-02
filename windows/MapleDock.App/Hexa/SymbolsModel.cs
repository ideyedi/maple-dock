using System.Globalization;
using MapleDock.Core.Models;

namespace MapleDock.App.Hexa;

internal sealed class SymbolCardModel
{
    public required string DisplayName { get; init; }
    public required Uri? Icon { get; init; }
    public required string LevelForceText { get; init; }
    public required string? StatText { get; init; }
    public required double Progress { get; init; }
    public required string ProgressText { get; init; }
    /// <summary>몇 퍼센트 찼는지. 반올림해도 다 차기 전에는 100 으로 적지 않는다. 다 찼으면 올릴 수 있다는 말이고, 최대 레벨이면 빈칸이다.</summary>
    public required string StateText { get; init; }
    public required bool CanLevelUp { get; init; }
    public required int GrowthLeft { get; init; }
    /// <summary>"480개 남음". 더 모을 것이 없으면 null.</summary>
    public string? LeftText => GrowthLeft > 0 ? string.Create(CultureInfo.InvariantCulture, $"{GrowthLeft:#,0}개 남음") : null;
    public required string? OtherEffect { get; init; }
    public required bool HasOtherEffect { get; init; }

    public bool HasStats => StatText is not null;
    public bool ShowsOtherEffect => !string.IsNullOrEmpty(OtherEffect);

    public static SymbolCardModel From(EquippedSymbol symbol)
    {
        var parts = new List<string>();
        if (symbol.Str > 0) parts.Add($"STR +{symbol.Str}");
        if (symbol.Dex > 0) parts.Add($"DEX +{symbol.Dex}");
        if (symbol.Int > 0) parts.Add($"INT +{symbol.Int}");
        if (symbol.Luk > 0) parts.Add($"LUK +{symbol.Luk}");
        if (symbol.Hp > 0) parts.Add($"HP +{symbol.Hp}");
        if (symbol.DropRate > 0) parts.Add($"드롭 +{symbol.DropRate}%");
        if (symbol.MesoRate > 0) parts.Add($"메소 +{symbol.MesoRate}%");
        if (symbol.ExpRate > 0) parts.Add($"경험치 +{symbol.ExpRate}%");

        return new SymbolCardModel
        {
            DisplayName = symbol.Name.Replace("아케인심볼 : ", "", StringComparison.Ordinal).Replace("어센틱심볼 : ", "", StringComparison.Ordinal),
            Icon = symbol.Icon,
            LevelForceText = $"Lv. {symbol.Level} · 포스 +{symbol.Force}",
            StatText = parts.Count > 0 ? string.Join(" · ", parts) : null,
            Progress = symbol.Progress,
            ProgressText = symbol.RequireGrowthCount > 0 ? string.Create(CultureInfo.InvariantCulture, $"성장 {symbol.GrowthCount:#,0} / {symbol.RequireGrowthCount:#,0}") : "최대 레벨",
            StateText = symbol.CanLevelUp ? "지금 올릴 수 있음" : symbol.RequireGrowthCount > 0 ? $"{Math.Min(99, (int)Math.Round(symbol.Progress * 100))}%" : "",
            CanLevelUp = symbol.CanLevelUp,
            GrowthLeft = symbol.GrowthLeft,
            OtherEffect = symbol.OtherEffect,
            HasOtherEffect = symbol.HasOtherEffect,
        };
    }
}

internal sealed record SymbolSectionModel(string Title, string ForceText, bool IsAuthentic, IReadOnlyList<SymbolCardModel> Items)
{
    /// <summary>더 모을 심볼이 있어 하루에 얻는 수를 적는 칸을 둔다.</summary>
    public bool IsGrowing => Items.Any(card => card.GrowthLeft > 0);

    /// <summary>화면 읽기가 읽는 칸의 이름. 구역마다 같은 칸이 있어 구역을 붙인다.</summary>
    public string DailyName => $"{Title} {SymbolDaily.Label}";
}

internal sealed class SymbolsModel
{
    public IReadOnlyList<SymbolSectionModel> Sections { get; }

    public SymbolsModel(SymbolEquipment equipment)
    {
        var sections = new List<SymbolSectionModel>();
        AddSection(sections, "어센틱심볼", true, [.. equipment.Symbols.Where(symbol => symbol.IsAuthentic)]);
        AddSection(sections, "아케인심볼", false, [.. equipment.Symbols.Where(symbol => !symbol.IsAuthentic)]);
        Sections = sections;
    }

    private static void AddSection(List<SymbolSectionModel> sections, string title, bool isAuthentic, List<EquippedSymbol> items)
    {
        if (items.Count == 0) return;
        var total = items.Sum(item => (long)item.Force);
        sections.Add(new SymbolSectionModel(title, $"포스 +{total}", isAuthentic, [.. items.Select(SymbolCardModel.From)]));
    }
}
