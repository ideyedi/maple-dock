using MapleDock.App.Shared;
using MapleDock.Core.Models;

namespace MapleDock.App.Overview;

public sealed class OverviewModel(CharacterBasic basic, CharacterStat stat)
{
    public CharacterBasic Basic { get; } = basic;
    public string Affiliation { get; } = string.Join(
        " · ", new[] { basic.World, basic.Job, basic.Guild is { } guild ? $"{guild} 길드" : null }.OfType<string>());
    public string CombatPower { get; } = stat.CombatPower?.ToKoreanGrouped() ?? "-";
    public IReadOnlyList<IReadOnlyList<StatGroup>> Columns { get; } = StatGroup.Columns(stat);
    public Uri? WorldImage { get; } = MapleImage.World(basic.World);
    public Uri? JobImage { get; } = MapleImage.Job(basic.Job);
}
