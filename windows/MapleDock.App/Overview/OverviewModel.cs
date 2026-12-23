using Avalonia.Media;
using Avalonia.Media.Immutable;
using MapleDock.App.Characters;
using MapleDock.App.Shared;
using MapleDock.Core.Models;

namespace MapleDock.App.Overview;

public sealed record DiagnosticRowModel(string Title, string Detail, string Glyph, IBrush AccentBrush)
{
    private static readonly IBrush OkBrush = new ImmutableSolidColorBrush(Color.Parse("#6BCC5C"));

    public static DiagnosticRowModel From(DiagnosticItem item) => item.Severity switch
    {
        DiagnosticSeverity.Warning => new(item.Title, item.Detail, "!", ThemeBrushes.Maple),
        DiagnosticSeverity.Ok => new(item.Title, item.Detail, "✓", OkBrush),
        _ => new(item.Title, item.Detail, "i", ThemeBrushes.Secondary),
    };
}

public sealed class OverviewModel(
    CharacterBasic basic,
    CharacterStat stat,
    string fetchedText,
    IReadOnlyList<DiagnosticItem>? diagnostics = null,
    string? summaryText = null)
{
    public BannerModel Banner { get; } = BannerModel.Full(basic, stat.CombatPower?.ToKoreanGrouped() ?? "-", summaryText);

    /// <summary>조회 시각. 지난 기록이면 비어 있다.</summary>
    public string FetchedText { get; } = fetchedText;
    public IReadOnlyList<IReadOnlyList<StatGroup>> Columns { get; } = StatGroup.Columns(stat);
    public IReadOnlyList<DiagnosticRowModel> Diagnostics { get; } =
        diagnostics is { Count: > 0 } ? [.. diagnostics.Select(DiagnosticRowModel.From)] : [];
    public bool HasDiagnostics => Diagnostics.Count > 0;
}
