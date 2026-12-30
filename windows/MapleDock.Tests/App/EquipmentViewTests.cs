using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using MapleDock.App.Equipment;
using MapleDock.App.Shared;
using MapleDock.Core.Models;
using MapleDock.Core.OpenApi;

namespace MapleDock.Tests.App;

public class EquipmentViewTests
{
    /// <summary>웹의 browser.test.mjs 와 같은 자리로 본다.</summary>
    [Theory]
    [InlineData(0, 1, 2), InlineData(4, 1, 4), InlineData(5, -1, 5), InlineData(9, -1, 7), InlineData(6, -5, 6), InlineData(0, 5, 5), InlineData(5, 5, 10), InlineData(10, 5, 10), InlineData(10, 1, 10)]
    public void 화살표는_빈_자리를_건너뛰고_줄과_판을_넘지_않는다(int from, int step, int expected)
    {
        bool[] cells = [true, false, true, false, true, true, true, true, false, true, true];
        Assert.Equal(expected, EquipmentView.Neighbor(cells, from, step));
    }

    [AvaloniaFact]
    public async Task 화살표를_누르면_옆_칸이_골라지고_초점이_따라간다()
    {
        // 배치에 없는 칸은 판의 뒤에 붙는다.
        var equipment = Endpoint.Character(CharacterResource.ItemEquipment, "x").Decode(Stub.Utf8("""{"item_equipment":[{"item_equipment_slot":"시험 칸","item_name":"시험 장비"}]}"""));
        var model = new EquipmentModel(equipment);
        // 판이 다 들지 않는 높이라 아래 칸은 화면 밖에 있다.
        var window = new Window { Width = 1000, Height = 260, Content = new EquipmentView { DataContext = model } };
        FocusKeeper.Attach(window);
        window.Show();
        Dispatcher.UIThread.RunJobs();
        Cell("무기").Focus(NavigationMethod.Tab);

        await Press(PhysicalKey.ArrowLeft, "반지1");
        await Press(PhysicalKey.ArrowLeft, "반지1");
        await Press(PhysicalKey.ArrowUp, "반지2");
        await Press(PhysicalKey.ArrowUp, "반지3");
        await Press(PhysicalKey.ArrowUp, "반지4");
        await Press(PhysicalKey.ArrowUp, "반지4");
        await Press(PhysicalKey.ArrowRight, "모자");
        await Press(PhysicalKey.ArrowRight, "엠블렘");
        await Press(PhysicalKey.ArrowRight, "엠블렘");
        await Press(PhysicalKey.ArrowDown, "뱃지");
        await Press(PhysicalKey.ArrowLeft, "얼굴장식");
        foreach (var slot in new[] { "눈장식", "상의", "하의", "신발", "신발" }) await Press(PhysicalKey.ArrowDown, slot);
        await Press(PhysicalKey.ArrowLeft, "예비 특수 반지");
        await Press(PhysicalKey.ArrowDown, "시험 칸");
        Assert.Equal("시험 장비", model.SelectedDetail?.Name);

        // 고르지 않은 칸에 초점만 있으면 그 칸에서 옮긴다.
        Cell("망토").Focus(NavigationMethod.Tab);
        await Press(PhysicalKey.ArrowLeft, "장갑");
        window.Close();

        Button Cell(string slot) => window.GetVisualDescendants().OfType<Button>().Single(button => Equals(button.Tag, slot));

        async Task Press(PhysicalKey key, string expected)
        {
            window.KeyPressQwerty(key, RawInputModifiers.None);
            window.KeyReleaseQwerty(key, RawInputModifiers.None);
            // 초점을 되돌리는 FocusKeeper 가 뒤늦게 옮기지 않는지까지 본다.
            for (var i = 0; i < 3; i++)
            {
                await Task.Delay(10, TestContext.Current.CancellationToken);
                Dispatcher.UIThread.RunJobs();
            }
            Assert.Equal(expected, model.SelectedSlot);
            var focused = Assert.IsType<Button>(window.FocusManager?.GetFocusedElement());
            Assert.Equal((expected, true), (focused.Tag, focused.Classes.Contains(":focus-visible")));
            var viewer = focused.FindAncestorOfType<ScrollViewer>()!;
            Assert.InRange(focused.TranslatePoint(default, viewer)!.Value.Y, 0, viewer.Bounds.Height - focused.Bounds.Height);
        }
    }
}
