using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using MapleDock.App.Characters;
using MapleDock.Core.Bosses;
using MapleDock.Core.Models;

namespace MapleDock.App.Overview;

/// <param name="Rest">받지 않은 자료를 적은 칸에 둔다. 나머지 칸은 null.</param>
public sealed record DiagnosticRowModel(string Title, string Detail, bool IsWarning, bool IsOk, RestButton? Rest = null)
{
    public static DiagnosticRowModel From(DiagnosticItem item, RestButton? rest) =>
        new(item.Title, item.Detail, item.Severity == DiagnosticSeverity.Warning, item.Severity == DiagnosticSeverity.Ok, rest);
}

/// <summary>점검에서 빠진 자료를 한꺼번에 받는 버튼. 받는 동안에는 글만 바꿔 누른 버튼이 그대로 남는다.</summary>
/// <param name="count">받지 않은 자료의 수. 자료마다 한 건이다.</param>
public sealed partial class RestButton(int count, ICommand command) : ObservableObject
{
    public ICommand Command { get; } = command;
    public string Text => IsFetching ? DiagnosticItem.FetchingText : DiagnosticItem.FetchText(count);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Text))]
    public partial bool IsFetching { get; set; }
}

/// <param name="fetchedText">배너에 적을 조회 시각. 지난 기록이면 비어 있다.</param>
/// <param name="dps">배너의 전투력 아래에 둘 한 줄. 지난 기록이면 null.</param>
/// <param name="nextBoss">지난 기록이거나 목표로 삼을 보스가 없으면 null.</param>
/// <param name="bossCommand">일정을 보스부터 보이게 연다.</param>
/// <param name="huntingText">어빌리티가 사냥용일 때 다음 목표 보스에 적는 한 줄. 아니면 null.</param>
/// <param name="rest">받지 않은 자료가 있고 내 키로 받을 수 있을 때만 둔다.</param>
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
    string? huntingText = null,
    RestButton? rest = null)
{
    public BannerModel Banner { get; } = BannerModel.Full(basic, fetchedText, stat.CombatPower?.ToKoreanGrouped() ?? "-", summaryText, dps, dummyCommand);
    public NextBoss? NextBoss { get; } = nextBoss;
    public string? HuntingText { get; } = huntingText;
    public ICommand? BossCommand { get; } = bossCommand;
    public IReadOnlyList<IReadOnlyList<StatGroup>> Columns { get; } = StatGroup.Columns(stat);
    public IReadOnlyList<DiagnosticRowModel> Diagnostics { get; } =
        diagnostics is { Count: > 0 } ? [.. diagnostics.Select(item => DiagnosticRowModel.From(item, item == diagnostics[^1] ? rest : null))] : [];
    public RestButton? Rest { get; } = rest;
    public bool HasDiagnostics => Diagnostics.Count > 0;
}
