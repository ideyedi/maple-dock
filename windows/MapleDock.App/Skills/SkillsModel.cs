using System.Collections.ObjectModel;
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
    public required string CountText { get; init; }
    public required ObservableCollection<SkillCellModel> Skills { get; init; }

    /// <summary>고른 표시가 달라진 칸만 바꾼다. 목록을 새로 만들면 백여 칸을 모두 다시 그린다.</summary>
    public void Mark(Skill selected)
    {
        for (var index = 0; index < Skills.Count; index++)
        {
            var isSelected = Equals(Skills[index].Skill, selected);
            if (Skills[index].IsSelected != isSelected) Skills[index] = Skills[index] with { IsSelected = isSelected };
        }
    }
}

internal sealed record SkillFilterChip(string Key, string Label, bool IsSelected);

internal sealed record SkillCellModel(Skill Skill, bool IsSelected)
{
    public IBrush Background => IsSelected ? ThemeBrushes.Raised : ThemeBrushes.Surface;
    public IBrush BorderBrush => IsSelected ? ThemeBrushes.Primary : ThemeBrushes.Line;
    public Thickness BorderThickness => new(IsSelected ? 1.5 : 1);
    public IBrush NameBrush => IsSelected ? ThemeBrushes.Primary : ThemeBrushes.Secondary;
    public string Name => Skill.Name;
    public int Level => Skill.Level;
    public Uri? Icon => Skill.Icon;
}

internal sealed partial class SkillsModel : ObservableObject
{
    public const string AllGroup = "전체";

    private IReadOnlyList<(string Title, IReadOnlyList<Skill> Skills)> source;

    [ObservableProperty]
    public partial Skill? Selected { get; private set; }

    [ObservableProperty]
    public partial string Query { get; set; } = "";

    [ObservableProperty]
    public partial string SelectedGroup { get; private set; } = AllGroup;

    [ObservableProperty]
    public partial IReadOnlyList<SkillFilterChip> FilterChips { get; private set; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<SkillGroupModel> Groups { get; private set; } = [];

    [ObservableProperty]
    public partial bool IsFilteredEmpty { get; private set; }

    public SkillsModel(IReadOnlyList<(string Title, IReadOnlyList<Skill> Skills)> groups)
    {
        source = groups;
        Selected = groups.SelectMany(group => group.Skills).FirstOrDefault();
        Rebuild();
    }

    /// <summary>고른 스킬과 묶음, 검색어를 두고 목록만 바꾼다.</summary>
    public void Update(IReadOnlyList<(string Title, IReadOnlyList<Skill> Skills)> groups)
    {
        source = groups;
        if (SelectedGroup != AllGroup && groups.All(group => group.Title != SelectedGroup)) SelectedGroup = AllGroup;
        // 레벨이 오르면 값이 달라지므로 이름으로 찾는다.
        if (Selected is { } old) Selected = groups.SelectMany(group => group.Skills).FirstOrDefault(skill => skill.Name == old.Name);
        NotifySelection();
        Rebuild();
    }

    public bool HasSelected => Selected is not null;
    public bool HasEffect => Selected?.Effect is { Length: > 0 };
    public bool HasNextEffect => Selected?.NextEffect is { Length: > 0 };
    public bool HasSummary => Selected?.Summary is { Length: > 0 };
    public bool HasClearQuery => Query.Length > 0;
    public string SelectedLevelText => Selected is { } skill ? $"Lv. {skill.Level}" : "";

    public static string TitleForGradeKey(string gradeKey) => gradeKey switch
    {
        "6" => "6차 스킬",
        "5" => "5차 스킬",
        "hyperactive" => "하이퍼 액티브",
        "hyperpassive" => "하이퍼 패시브",
        "4" => "4차 스킬",
        "3" => "3차 스킬",
        "2" => "2차 스킬",
        "1" => "1차 스킬",
        "0" => "0차 스킬",
        _ => $"{gradeKey}차 스킬",
    };

    public static string ShortTitleForTitle(string title) => title switch
    {
        "하이퍼 액티브" => "하이퍼A",
        "하이퍼 패시브" => "하이퍼P",
        "링크 스킬" => "링크",
        _ when title.EndsWith(" 스킬", StringComparison.Ordinal) => title[..^3],
        _ => title,
    };

    partial void OnQueryChanged(string value)
    {
        OnPropertyChanged(nameof(HasClearQuery));
        Rebuild();
    }

    [RelayCommand]
    private void ClearQuery() => Query = "";

    [RelayCommand]
    private void SelectGroup(string groupKey)
    {
        SelectedGroup = groupKey;
        Rebuild();
    }

    [RelayCommand]
    private void Select(Skill skill)
    {
        Selected = skill;
        NotifySelection();
        foreach (var group in Groups) group.Mark(skill);
    }

    private void NotifySelection()
    {
        OnPropertyChanged(nameof(HasSelected));
        OnPropertyChanged(nameof(HasEffect));
        OnPropertyChanged(nameof(HasNextEffect));
        OnPropertyChanged(nameof(HasSummary));
        OnPropertyChanged(nameof(SelectedLevelText));
    }

    private void Rebuild()
    {
        var chips = new List<SkillFilterChip>
        {
            new(AllGroup, AllGroup, SelectedGroup == AllGroup),
        };
        foreach (var group in source)
        {
            chips.Add(new SkillFilterChip(group.Title, ShortTitleForTitle(group.Title), SelectedGroup == group.Title));
        }
        FilterChips = chips;

        var trimmed = Query.Trim();
        var filtered = new List<(string Title, List<Skill> Skills)>();
        foreach (var group in source)
        {
            if (SelectedGroup != AllGroup && group.Title != SelectedGroup) continue;
            var matched = trimmed.Length == 0
                ? group.Skills.ToList()
                : group.Skills.Where(skill => Matches(skill, trimmed)).ToList();
            if (matched.Count > 0) filtered.Add((group.Title, matched));
        }

        if (Selected is null || !filtered.Any(group => group.Skills.Contains(Selected)))
        {
            Selected = filtered.SelectMany(group => group.Skills).FirstOrDefault();
            NotifySelection();
        }

        Groups =
        [
            .. filtered.Select(group => new SkillGroupModel
            {
                Title = group.Title,
                CountText = $"{group.Skills.Count}개",
                Skills = [.. group.Skills.Select(skill => new SkillCellModel(skill, Equals(skill, Selected)))],
            }),
        ];
        IsFilteredEmpty = Groups.Count == 0;
    }

    private static bool Matches(Skill skill, string query)
    {
        if (skill.Name.Contains(query, StringComparison.OrdinalIgnoreCase)) return true;
        if (skill.Effect?.Contains(query, StringComparison.OrdinalIgnoreCase) == true) return true;
        if (skill.Summary?.Contains(query, StringComparison.OrdinalIgnoreCase) == true) return true;
        return false;
    }
}
