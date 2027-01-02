using System.Windows.Input;
using MapleDock.App.Characters;
using MapleDock.Core.Bosses;
using MapleDock.Core.Models;

namespace MapleDock.App.Overview;

public sealed record DiagnosticRowModel(string Title, string Detail, bool IsWarning, bool IsOk)
{
    public static DiagnosticRowModel From(DiagnosticItem item) =>
        new(item.Title, item.Detail, item.Severity == DiagnosticSeverity.Warning, item.Severity == DiagnosticSeverity.Ok);
}

/// <param name="fetchedText">배너에 적을 조회 시각. 지난 기록이면 비어 있다.</param>
/// <param name="dps">배너의 전투력 아래에 둘 한 줄. 지난 기록이면 null.</param>
/// <param name="nextBoss">지난 기록이거나 목표로 삼을 보스가 없으면 null.</param>
/// <param name="bossCommand">일정을 보스부터 보이게 연다.</param>
/// <param name="huntingText">어빌리티가 사냥용일 때 다음 목표 보스에 적는 한 줄. 아니면 null.</param>
public sealed class OverviewModel(
    CharacterBasic basic,
    CharacterStat stat,
    string fetchedText,
    IReadOnlyList<DiagnosticItem>? diagnostics = null,
    string? summaryText = null,
    DpsLine? dps = null,
    ICommand? dummyCommand = null,
    NextBoss? nextBoss = null,
    ICommand? bossCommand = null,
    string? huntingText = null)
{
    public BannerModel Banner { get; } = BannerModel.Full(basic, fetchedText, stat.CombatPower?.ToKoreanGrouped() ?? "-", summaryText, dps, dummyCommand);
    public NextBoss? NextBoss { get; } = nextBoss;
    public string? HuntingText { get; } = huntingText;
    public ICommand? BossCommand { get; } = bossCommand;
    public IReadOnlyList<IReadOnlyList<StatGroup>> Columns { get; } = StatGroup.Columns(stat);
    public IReadOnlyList<DiagnosticRowModel> Diagnostics { get; } =
        diagnostics is { Count: > 0 } ? [.. diagnostics.Select(DiagnosticRowModel.From)] : [];
    public bool HasDiagnostics => Diagnostics.Count > 0;
}
