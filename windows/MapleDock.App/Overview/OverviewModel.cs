using MapleDock.App.Characters;
using MapleDock.Core.Models;

namespace MapleDock.App.Overview;

public sealed record DiagnosticRowModel(string Title, string Detail, bool IsWarning, bool IsOk)
{
    public static DiagnosticRowModel From(DiagnosticItem item) =>
        new(item.Title, item.Detail, item.Severity == DiagnosticSeverity.Warning, item.Severity == DiagnosticSeverity.Ok);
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
