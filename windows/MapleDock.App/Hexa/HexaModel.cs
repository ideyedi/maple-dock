using System.Globalization;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using MapleDock.App.Shared;
using MapleDock.Core.Models;

namespace MapleDock.App.Hexa;

/// <param name="next">다 올렸거나 드는 수를 모르면 null.</param>
internal sealed partial class HexaCoreCardModel(HexaCore core, HexaNextLevel? next) : ObservableObject
{
    public string Name => core.Name;
    public string LevelText => core.LevelText;
    public double Progress => core.Progress;
    public IBrush AccentBrush => core.IsMaxed ? ThemeBrushes.Star : ThemeBrushes.Maple;
    public string? NextText => next?.Text;

    /// <summary>적은 조각으로 다음 레벨까지 올릴 수 있다.</summary>
    [ObservableProperty]
    public partial bool IsAffordable { get; private set; }

    public void Show(long? owned) => IsAffordable = next is not null && next.Cost.Fragments <= owned;
}

internal sealed record HexaCoreGroupModel(string Title, string CountText, IReadOnlyList<HexaCoreCardModel> Cores);

internal sealed record HexaStatLineModel(string Label, string Value);

internal sealed record HexaStatCardModel(string Title, string? GradeText, IReadOnlyList<HexaStatLineModel> Lines)
{
    public bool HasGrade => GradeText is not null;
}

internal sealed record HexaStatSectionModel(string Title, IReadOnlyList<HexaStatCardModel> Cores);

internal sealed partial class HexaModel : ObservableObject
{
    public const string OwnedLabel = "가진 조각";
    public const string AffordableText = "올릴 수 있음";

    /// <summary>코어에 쓴 솔 에르다와 조각. 코어가 없으면 null.</summary>
    public HexaSpending? Spending { get; }
    public IReadOnlyList<HexaStatSectionModel> ActiveStatSections { get; }
    public IReadOnlyList<HexaCoreGroupModel> CoreGroups { get; }
    public IReadOnlyList<HexaStatSectionModel> PresetStatSections { get; }

    /// <summary>더 올릴 코어가 있어 가진 조각을 적을 만하다.</summary>
    public bool HasNext => Cores.Any(core => core.NextText is not null);

    /// <summary>적은 조각. 저장하지 않는다.</summary>
    [ObservableProperty]
    public partial string? OwnedFragments { get; set; }

    /// <summary>적은 조각으로 올릴 수 있는 코어의 수. 숫자를 적지 않았으면 null.</summary>
    [ObservableProperty]
    public partial string? AffordableSummary { get; private set; }

    private IEnumerable<HexaCoreCardModel> Cores => CoreGroups.SelectMany(group => group.Cores);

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
        [.. cores.Select(core => new HexaCoreCardModel(core, HexaSpending.NextOf(core)))]);

    partial void OnOwnedFragmentsChanged(string? value)
    {
        long? owned = long.TryParse(value?.Trim(), NumberStyles.AllowThousands, CultureInfo.InvariantCulture, out var number) ? number : null;
        foreach (var core in Cores) core.Show(owned);
        AffordableSummary = owned is null ? null : Cores.Count(core => core.IsAffordable) is > 0 and var count ? $"올릴 수 있는 코어 {count}개" : "올릴 수 있는 코어가 없습니다";
    }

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
