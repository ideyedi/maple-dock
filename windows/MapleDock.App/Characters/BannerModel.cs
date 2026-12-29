using System.Windows.Input;
using Avalonia.Media;
using MapleDock.App.Shared;
using MapleDock.Core.Bosses;
using MapleDock.Core.Models;

namespace MapleDock.App.Characters;

/// <summary>탭 줄 아래의 배너. 개요에서는 전투력과 내 캐릭터까지, 다른 탭에서는 이름만 얇게 보인다. 조회 시각은 어디서나 월드와 직업 옆에 둔다.</summary>
public sealed record BannerModel
{
    public required string Name { get; init; }
    public required string Affiliation { get; init; }
    public required string Job { get; init; }
    public Uri? WorldImage { get; init; }

    /// <summary>조회 시각이나 받는 중이라는 안내. 없으면 빈 문자열.</summary>
    public string Note { get; init; } = "";

    /// <summary>비어 있으면 얇은 배너.</summary>
    public string? CombatPower { get; init; }
    public string? SummaryText { get; init; }
    public Uri? CharacterImage { get; init; }

    /// <summary>전투력 아래의 한 줄. 최신 값에만 있다.</summary>
    public DpsLine? Dps { get; init; }

    /// <summary>그 줄의 도움말에서 허수딜 기록을 연다. 없으면 버튼을 보이지 않는다.</summary>
    public ICommand? DummyCommand { get; init; }

    public bool IsFull => CombatPower is not null;
    public bool HasSummaryText => SummaryText is not null;
    public Uri? JobCard => MapleImage.JobCard(Job);
    public Uri? JobIllustration => MapleImage.JobIllustration(Job);
    public IImage Backdrop => AppAssets.Hero(MapleImage.Branch(Job));

    /// <summary>방패 그림을 받기 전이나 받지 못했을 때 보일 방패의 색.</summary>
    public IBrush? ShieldBrush => ThemeBrushes.Branch(MapleImage.Branch(Job));
    public bool HasShield => ShieldBrush is not null;

    public static BannerModel Full(CharacterBasic basic, string note, string combatPower, string? summaryText, DpsLine? dps, ICommand? dummyCommand) =>
        From(basic, note) with { CombatPower = combatPower, SummaryText = summaryText, CharacterImage = basic.Image, Dps = dps, DummyCommand = dummyCommand };

    public static BannerModel Thin(CharacterBasic basic, string note) => From(basic, note);

    private static BannerModel From(CharacterBasic basic, string note) => new()
    {
        Name = basic.Name,
        Affiliation = string.Join(" · ", new[] { basic.World, basic.Job, basic.Guild is { } guild ? $"{guild} 길드" : null }.OfType<string>()),
        Job = basic.Job,
        Note = note,
        WorldImage = MapleImage.World(basic.World),
    };
}
