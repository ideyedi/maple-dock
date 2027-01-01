using Avalonia.Controls;
using Avalonia.Interactivity;
using MapleDock.App.Shared;
using MapleDock.Core.Models;

namespace MapleDock.App.Skills;

public sealed partial class SkillsView : UserControl
{
    /// <summary>이보다 좁으면 스킬 목록 옆에 설명을 둘 자리가 없다. 목록 칸 428 에 설명이 읽힐 만한 폭을 더한 값이다.</summary>
    internal const double SideBySideWidth = 760;

    private bool? isStacked;

    public SkillsView() => InitializeComponent();

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        var stacked = e.NewSize.Width < SideBySideWidth;
        if (stacked == isStacked) return;
        isStacked = stacked;
        SideBySide.Arrange(Layout, DetailPane, "428,*", stacked);
    }

    private void OnSelectSkill(object? sender, RoutedEventArgs e)
    {
        if (DataContext is SkillsModel model && sender is Button { Tag: Skill skill })
        {
            model.SelectCommand.Execute(skill);
            // 앞의 스킬을 내려 읽었어도 새 설명은 처음부터 보인다.
            DetailPane.Offset = default;
        }
    }

    /// <summary>누른 버튼이 사라지므로 초점을 검색칸에 둔다.</summary>
    private void OnClearQuery(object? sender, RoutedEventArgs e)
    {
        (DataContext as SkillsModel)?.ClearQueryCommand.Execute(null);
        SearchBox.Focus();
    }

    private void OnSelectGroup(object? sender, RoutedEventArgs e)
    {
        if (DataContext is SkillsModel model && sender is Button { Tag: string groupKey })
        {
            model.SelectGroupCommand.Execute(groupKey);
            // 묶음마다 길이가 달라, 민 자리를 두면 고른 묶음의 가운데부터 보인다.
            ListPane.Offset = default;
        }
    }
}
