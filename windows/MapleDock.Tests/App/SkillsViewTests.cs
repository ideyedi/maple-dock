using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using MapleDock.App.Skills;
using MapleDock.Core.Models;

namespace MapleDock.Tests.App;

public class SkillsViewTests
{
    [AvaloniaFact]
    public void 묶음을_고르면_목록이_맨_위부터_보인다()
    {
        var model = new SkillsModel([("5차 스킬", Skills("가")), ("6차 스킬", Skills("나"))]);
        var window = new Window { Width = 1000, Height = 500, Content = new SkillsView { DataContext = model } };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var list = window.GetVisualDescendants().OfType<ScrollViewer>().Single(viewer => viewer.Name == "ListPane");

        foreach (var group in new[] { "6차 스킬", SkillsModel.AllGroup })
        {
            list.Offset = new Vector(0, 300);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(300, list.Offset.Y);
            // 스킬을 누를 때는 보던 자리에 남는다.
            Press(button => button.Tag is Skill);
            Assert.Equal(300, list.Offset.Y);
            Press(button => Equals(button.Tag, group));
            Assert.Equal((group, 0), (model.SelectedGroup, list.Offset.Y));
        }
        window.Close();

        void Press(Func<Button, bool> wanted)
        {
            window.GetVisualDescendants().OfType<Button>().First(wanted).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Dispatcher.UIThread.RunJobs();
        }
    }

    private static List<Skill> Skills(string name) => [.. Enumerable.Range(1, 60).Select(index => new Skill($"{name} {index}", 1, null, null, null, null))];
}
