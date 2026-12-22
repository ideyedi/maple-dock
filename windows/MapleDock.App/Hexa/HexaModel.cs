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
    private static readonly string[] TypeOrder = ["스킬 코어", "마스터리 코어", "강화 코어", "공용 코어"];

    public IReadOnlyList<HexaStatSectionModel> ActiveStatSections { get; }
    public IReadOnlyList<HexaCoreGroupModel> CoreGroups { get; }
    public IReadOnlyList<HexaStatSectionModel> PresetStatSections { get; }

    public HexaModel(HexaMatrix? matrix, HexaMatrixStat? stat)
    {
        ActiveStatSections = stat is { ActiveCores.Count: > 0 }
            ? [new HexaStatSectionModel("적용 중인 HEXA 스탯", [.. stat.ActiveCores.Select(ToStatCard)])]
            : [];
        PresetStatSections = stat is { PresetCores.Count: > 0 }
            ? [new HexaStatSectionModel("프리셋 HEXA 스탯", [.. stat.PresetCores.Select(ToStatCard)])]
            : [];

        var groups = new List<HexaCoreGroupModel>();
        if (matrix is { Cores.Count: > 0 })
        {
            foreach (var type in TypeOrder)
            {
                var items = matrix.Cores.Where(core => core.Type == type).ToList();
                if (items.Count > 0) groups.Add(ToCoreGroup(type, items));
            }
            var others = matrix.Cores.Where(core => !TypeOrder.Contains(core.Type)).ToList();
            if (others.Count > 0) groups.Add(ToCoreGroup("기타", others));
        }
        CoreGroups = groups;
    }

    private static HexaCoreGroupModel ToCoreGroup(string title, List<HexaCore> cores) => new(
        title,
        $"{cores.Count}개",
        [
            .. cores.Select(core => new HexaCoreCardModel(
                core.Name,
                $"Lv. {core.Level}",
                Math.Min(core.Level / 30.0, 1.0),
                core.Level >= 30 ? ThemeBrushes.Star : ThemeBrushes.Maple)),
        ]);

    private static HexaStatCardModel ToStatCard(HexaStatCore core)
    {
        var lines = new List<HexaStatLineModel> { new($"메인 · {core.MainStatName}", $"Lv. {core.MainStatLevel}") };
        if (core.SubStatName1.Length > 0) lines.Add(new($"부가 · {core.SubStatName1}", $"Lv. {core.SubStatLevel1}"));
        if (core.SubStatName2.Length > 0) lines.Add(new($"부가 · {core.SubStatName2}", $"Lv. {core.SubStatLevel2}"));
        return new HexaStatCardModel(
            $"슬롯 {core.SlotId}",
            core.StatGrade > 0 ? $"등급 {core.StatGrade}" : null,
            lines);
    }
}
