using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using MapleDock.App;
using MapleDock.App.Characters;
using MapleDock.Core.Storage;

namespace MapleDock.Tests.App;

public class CharacterPickerTests : StoreTests
{
    [Fact]
    public async Task 숨긴_수는_고른_월드의_것만_적고_없으면_버튼을_두지_않는다()
    {
        var app = await Ready();
        app.Main.Selected = app.Main.Worlds.Single(world => world.Name == "스카니아");
        var picker = Assert.IsType<CharacterPickerModel>(app.Main.Detail);
        Assert.Null(picker.HiddenTitle);
        await app.Main.ToggleListedCommand.ExecuteAsync(app.Row("시험둘"));
        Assert.Equal(("숨김 1명", "숨긴 캐릭터 1명 펼치기"), (picker.HiddenTitle, picker.HiddenName));
        Assert.Empty(picker.HiddenCards);

        app.Main.ToggleHiddenCommand.Execute(null);
        Assert.Equal(("숨김 1명 접기", "숨긴 캐릭터 1명 접기"), (picker.HiddenTitle, picker.HiddenName));
        Assert.Equal(["시험둘"], picker.HiddenCards.Select(card => card.Item.Character.Name));

        app.Main.Selected = app.Main.Worlds.Single(world => world.Name == "크로아");
        Assert.Null(picker.HiddenTitle);
    }

    /// <summary>카드가 많아도 제목 옆에서 펼치면 숨긴 캐릭터가 보이고, 키보드로는 이어서 그 카드로 간다.</summary>
    [AvaloniaFact]
    public async Task 숨긴_캐릭터를_펼치면_화면과_초점이_그_자리로_간다()
    {
        var store = Open();
        for (var index = 0; index < 60; index++)
        {
            await store.SaveCharacterAsync(new SavedCharacter($"many-{index}", $"시험{index}", "스카니아", "비숍", 290 - index, CharacterOrigin.Account));
            if (index >= 40) await store.SetHiddenAsync(true, $"many-{index}");
        }
        var app = new TestApp(store, new MemoryKeyStore(), Server.Fixtures());
        var window = new MainWindow { DataContext = app.Main, Width = 1040, Height = 680 };
        window.Show();
        await Until(() => app.Names.Any());
        app.Main.Selected = app.Main.Worlds[0];
        Dispatcher.UIThread.RunJobs();
        var button = Find<Button>("HiddenButton");
        var note = Find<TextBlock>("HiddenNote");
        var scroller = Find<ScrollViewer>("Scroller");
        Assert.True(Top(button) < Top(scroller));
        Assert.False(note.IsEffectivelyVisible);
        Assert.Equal("숨긴 캐릭터 20명 펼치기", AutomationProperties.GetName(button));

        button.Focus(NavigationMethod.Tab);
        Press(PhysicalKey.Enter);
        Assert.Same(note, window.FocusManager!.GetFocusedElement());
        Assert.InRange(Top(note) - Top(scroller), -1, 24);
        Press(PhysicalKey.Tab);
        Assert.Equal("many-40", Assert.IsType<Button>(window.FocusManager.GetFocusedElement()).Tag);

        // 접으면 버튼에 그대로 남는다.
        button.Focus(NavigationMethod.Tab);
        Press(PhysicalKey.Enter);
        Assert.False(note.IsEffectivelyVisible);
        Assert.Same(button, window.FocusManager.GetFocusedElement());
        window.Close();

        T Find<T>(string name) where T : Control => window.GetVisualDescendants().OfType<T>().Single(control => control.Name == name);
        double Top(Control control) => control.TranslatePoint(default, window)!.Value.Y;
        void Press(PhysicalKey key)
        {
            window.KeyPressQwerty(key, RawInputModifiers.None);
            window.KeyReleaseQwerty(key, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
        }
    }

    [Fact]
    public async Task 목록에_있는_이름은_넥슨에_묻지_않고_열며_숨겼으면_다시_보인다()
    {
        var server = Server.Fixtures();
        var app = await Ready(server);
        await app.Main.ToggleListedCommand.ExecuteAsync(app.Row("시험둘"));
        Assert.DoesNotContain("시험둘", app.Names);

        app.Main.NewName = " 시험둘 ";
        await app.Main.AddCommand.ExecuteAsync(null);
        Assert.Equal("ocid-2", Assert.IsType<CharacterModel>(app.Main.Detail).Ocid);
        Assert.Contains("시험둘", app.Names);
        Assert.DoesNotContain("id", Resources());

        // 같은 이름이 둘이면 어느 쪽인지 알 수 없어 묻는다.
        await app.Library.SyncAccountAsync();
        var store = Open();
        await store.SaveCharacterAsync(new SavedCharacter("ocid-8", "시험둘", "루나", "비숍", 210, CharacterOrigin.Manual));
        await app.Library.LoadAsync();
        app.Main.NewName = "시험둘";
        await app.Main.AddCommand.ExecuteAsync(null);
        Assert.Single(Resources(), "id");

        IEnumerable<string> Resources() => server.Requests.Select(request => request.Address.Resource());
    }

    private async Task<TestApp> Ready(StubTransport? server = null)
    {
        var app = new TestApp(Open(), new MemoryKeyStore("dummy"), server ?? Server.Fixtures());
        await app.Main.OpenAsync();
        await Until(() => app.Names.Any() && !app.Library.IsLoading);
        return app;
    }

    private static async Task Until(Func<bool> condition)
    {
        for (var i = 0; i < 300 && !condition(); i++) await Task.Delay(10, Cancellation);
        Assert.True(condition());
    }
}
