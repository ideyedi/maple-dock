using Avalonia.Controls;
using Avalonia.Interactivity;
using MapleDock.App.Shared;
using MapleDock.Core.Models;

namespace MapleDock.App.Skills;

public sealed partial class SkillsView : UserControl
{
    /// <summary>이보다 좁으면 스킬 목록 옆에 설명을 둘 자리가 없다. 목록 칸 516 에 설명이 읽힐 만한 폭을 더한 값이다.</summary>
    internal const double SideBySideWidth = 860;

    private bool? isStacked;

    public SkillsView() => InitializeComponent();

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        var stacked = e.NewSize.Width < SideBySideWidth;
        if (stacked == isStacked) return;
        isStacked = stacked;
        SideBySide.Arrange(Layout, ListPane, DetailPane, "516,*", stacked);
    }

    private void OnSelectSkill(object? sender, RoutedEventArgs e)
    {
        if (DataContext is SkillsModel model && sender is Button { Tag: Skill skill })
        {
            model.SelectCommand.Execute(skill);
        }
    }

    private void OnSelectGroup(object? sender, RoutedEventArgs e)
    {
        if (DataContext is SkillsModel model && sender is Button { Tag: string groupKey })
        {
            model.SelectGroupCommand.Execute(groupKey);
        }
    }
}
