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


    /// <summary>앞의 스킬을 내려 읽었어도 새 설명은 처음부터 보인다.</summary>
    [AvaloniaFact]
    public void 스킬을_바꾸면_설명이_맨_위부터_보이고_검색을_지우면_검색칸에_남는다()
    {
        var text = string.Join('\n', Enumerable.Range(1, 80).Select(index => $"{index}번째 줄"));
        var model = new SkillsModel([("5차 스킬", [new Skill("가", 1, null, text, null, null), new Skill("나", 1, null, text, null, null)])]);
        var window = new Window { Width = 1000, Height = 500, Content = new SkillsView { DataContext = model } };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var detail = window.GetVisualDescendants().OfType<ScrollViewer>().Single(viewer => viewer.Name == "DetailPane");
        detail.Offset = new Vector(0, 300);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(300, detail.Offset.Y);
        Press(button => button.Tag is Skill { Name: "나" });
        Assert.Equal(("나", 0), (model.Selected?.Name, detail.Offset.Y));

        model.Query = "가";
        Dispatcher.UIThread.RunJobs();
        Press(button => button.Content is "지우기");
        Assert.Equal("", model.Query);
        Assert.True(window.GetVisualDescendants().OfType<TextBox>().Single(box => box.Name == "SearchBox").IsFocused);
        window.Close();

        void Press(Func<Button, bool> wanted)
        {
            window.GetVisualDescendants().OfType<Button>().First(wanted).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Dispatcher.UIThread.RunJobs();
        }
    }

    [Fact]
    public void 새로_받은_뒤에도_고른_스킬을_같은_묶음에서_찾는다()
    {
        var model = new SkillsModel(Groups(1));
        var picked = Groups(1);
        model.Update(picked);
        model.SelectCommand.Execute(picked[1].Item2[0]);
        var next = Groups(2);
        model.Update(next);
        Assert.Same(next[1].Item2[0], model.Selected);

        static List<(string, IReadOnlyList<Skill>)> Groups(int level) => [("5차 스킬", [new Skill("같은 이름", level, "5차", null, null, null)]), ("6차 스킬", [new Skill("같은 이름", level, "6차", null, null, null)])];
    }
}
