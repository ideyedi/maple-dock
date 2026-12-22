using Avalonia.Controls;
using Avalonia.Interactivity;
using MapleDock.Core.Models;

namespace MapleDock.App.Skills;

public sealed partial class SkillsView : UserControl
{
    public SkillsView() => InitializeComponent();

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
