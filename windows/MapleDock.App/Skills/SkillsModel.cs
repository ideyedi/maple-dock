using Avalonia;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MapleDock.App.Shared;
using MapleDock.Core.Models;

namespace MapleDock.App.Skills;

internal sealed class SkillGroupModel
{
    public required string Title { get; init; }
    public required IReadOnlyList<SkillCellModel> Skills { get; init; }
}

internal sealed record SkillCellModel(
    Skill Skill,
    bool IsSelected,
    IBrush Background,
    IBrush BorderBrush,
    Thickness BorderThickness)
{
    public string Name => Skill.Name;
    public int Level => Skill.Level;
    public Uri? Icon => Skill.Icon;
}

internal sealed partial class SkillsModel : ObservableObject
{
    private readonly IReadOnlyList<(string Title, IReadOnlyList<Skill> Skills)> source;

    [ObservableProperty]
    public partial Skill? Selected { get; private set; }

    [ObservableProperty]
    public partial IReadOnlyList<SkillGroupModel> Groups { get; private set; } = [];

    public SkillsModel(IReadOnlyList<(string Title, IReadOnlyList<Skill> Skills)> groups)
    {
        source = groups;
        Selected = groups.SelectMany(group => group.Skills).FirstOrDefault();
        Rebuild();
    }

    public bool HasEffect => Selected?.Effect is { Length: > 0 };
    public bool HasSummary => Selected?.Summary is { Length: > 0 };
    public string SelectedLevelText => Selected is { } skill ? $"Lv. {skill.Level}" : "";

    [RelayCommand]
    private void Select(Skill skill)
    {
        Selected = skill;
        OnPropertyChanged(nameof(HasEffect));
        OnPropertyChanged(nameof(HasSummary));
        OnPropertyChanged(nameof(SelectedLevelText));
        Rebuild();
    }

    private void Rebuild()
    {
        Groups =
        [
            .. source.Select(group => new SkillGroupModel
            {
                Title = group.Title,
                Skills =
                [
                    .. group.Skills.Select(skill =>
                    {
                        var isSelected = Equals(skill, Selected);
                        return new SkillCellModel(
                            skill,
                            isSelected,
                            isSelected ? ThemeBrushes.Raised : ThemeBrushes.Surface,
                            isSelected ? ThemeBrushes.SelectedBorder : ThemeBrushes.Line,
                            isSelected ? new Thickness(1.5) : new Thickness(1));
                    }),
                ],
            }),
        ];
    }
}
