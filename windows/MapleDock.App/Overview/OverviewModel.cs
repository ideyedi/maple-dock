using Avalonia.Media;
using Avalonia.Media.Immutable;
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
    IReadOnlyList<DiagnosticItem>? diagnostics = null,
    string? summaryText = null)
{
    public CharacterBasic Basic { get; } = basic;
    public string Affiliation { get; } = string.Join(
        " · ", new[] { basic.World, basic.Job, basic.Guild is { } guild ? $"{guild} 길드" : null }.OfType<string>());
    public string CombatPower { get; } = stat.CombatPower?.ToKoreanGrouped() ?? "-";
    public IReadOnlyList<IReadOnlyList<StatGroup>> Columns { get; } = StatGroup.Columns(stat);
    public Uri? WorldImage { get; } = MapleImage.World(basic.World);
    public string GuildText { get; } = basic.Guild is { } name ? $"{name} 길드" : "";
    public bool HasGuild => GuildText.Length > 0;
    public string? SummaryText { get; } = summaryText;
    public bool HasSummaryText => SummaryText is not null;
    public IReadOnlyList<DiagnosticRowModel> Diagnostics { get; } =
        diagnostics is { Count: > 0 } ? [.. diagnostics.Select(DiagnosticRowModel.From)] : [];
    public bool HasDiagnostics => Diagnostics.Count > 0;
}
