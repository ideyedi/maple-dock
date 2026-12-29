using Avalonia.Media;
using MapleDock.App.Shared;
using MapleDock.Core.Models;

namespace MapleDock.App.Hexa;

internal sealed record HexaCoreCardModel(string Name, string LevelText, double Progress, IBrush AccentBrush);

internal sealed record HexaCoreGroupModel(string Title, string CountText, IReadOnlyList<HexaCoreCardModel> Cores);

internal sealed record HexaStatLineModel(string Label, string Value);

internal sealed record HexaStatCardModel(string Title, string? GradeText, IReadOnlyList<HexaStatLineModel> Lines)
{
    public bool HasGrade => GradeText is not null;
}

internal sealed record HexaStatSectionModel(string Title, IReadOnlyList<HexaStatCardModel> Cores);

internal sealed class HexaModel
{
    /// <summary>코어에 쓴 솔 에르다와 조각. 코어가 없으면 null.</summary>
    public HexaSpending? Spending { get; }
    public IReadOnlyList<HexaStatSectionModel> ActiveStatSections { get; }
    public IReadOnlyList<HexaCoreGroupModel> CoreGroups { get; }
    public IReadOnlyList<HexaStatSectionModel> PresetStatSections { get; }

    public HexaModel(HexaMatrix? matrix, HexaMatrixStat? stat)
    {
        Spending = HexaSpending.Of(matrix);
        ActiveStatSections = stat is { ActiveCores.Count: > 0 }
            ? [new HexaStatSectionModel("적용 중인 HEXA 스탯", [.. stat.ActiveCores.Select(core => ToStatCard(core, core.Title))])]
            : [];
        PresetStatSections = stat is { PresetCores.Count: > 0 }
            ? [new HexaStatSectionModel("프리셋 HEXA 스탯", [.. stat.PresetCores.Select(core => ToStatCard(core, core.PresetTitle))])]
            : [];

        CoreGroups = matrix is null ? [] : [.. matrix.GroupCores().Select(group => ToCoreGroup(group.Title, group.Cores))];
    }

    private static HexaCoreGroupModel ToCoreGroup(string title, IReadOnlyList<HexaCore> cores) => new(
        title,
        $"{cores.Count}개",
        [
            .. cores.Select(core => new HexaCoreCardModel(
                core.Name,
                core.LevelText,
                core.Progress,
                core.IsMaxed ? ThemeBrushes.Star : ThemeBrushes.Maple)),
        ]);

    private static HexaStatCardModel ToStatCard(HexaStatCore core, string title)
    {
        var lines = new List<HexaStatLineModel> { new($"메인 · {core.MainStatName}", $"Lv. {core.MainStatLevel}") };
        if (core.SubStatName1.Length > 0) lines.Add(new($"부가 · {core.SubStatName1}", $"Lv. {core.SubStatLevel1}"));
        if (core.SubStatName2.Length > 0) lines.Add(new($"부가 · {core.SubStatName2}", $"Lv. {core.SubStatLevel2}"));
        return new HexaStatCardModel(
            title,
            core.StatGrade > 0 ? $"등급 {core.StatGrade}" : null,
            lines);
    }
}
