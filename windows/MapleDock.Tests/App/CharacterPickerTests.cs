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
using MapleDock.App.Settings;
using MapleDock.App.Shared;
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

    /// <summary>레벨 250 미만은 처음부터 숨는다. 즐겨찾기와 다시 보이게 한 것, 닉네임으로 추가한 것은 숨지 않는다.</summary>
    [Fact]
    public async Task 레벨이_낮은_캐릭터는_처음부터_숨기고_다시_보이게_할_수_있다()
    {
        var (store, settings) = (Open(), new AppSettings { FavoriteOcids = ["star"] });
        foreach (var (ocid, level) in new[] { ("high", 250), ("low", 249), ("lower", 210), ("star", 200) }) await Save(ocid, level);
        await Save("added", 100, CharacterOrigin.Manual);
        var app = new TestApp(store, new MemoryKeyStore(), Server.Fixtures(), settings);
        await app.Library.LoadAsync();
        Assert.Equal(["star", "high", "added"], app.Names);
        app.Main.Selected = app.Main.Worlds[0];
        var picker = Assert.IsType<CharacterPickerModel>(app.Main.Detail);
        Assert.Equal(("숨김 2명", 3), (picker.HiddenTitle, picker.World?.Count));

        app.Main.ToggleHiddenCommand.Execute(null);
        Assert.Equal(["low", "lower"], picker.HiddenCards.Select(card => card.Item.Character.Name));
        Assert.Equal("다시 보이기", app.Row("low").MenuText);
        await app.Main.ToggleListedCommand.ExecuteAsync(app.Row("low"));
        Assert.Equal(["star", "high", "low", "added", "lower"], app.Names);
        // 즐겨찾기에 넣었다 빼도 사라지지 않는다.
        app.Main.ToggleFavoriteCommand.Execute("lower");
        app.Main.ToggleFavoriteCommand.Execute("lower");
        Assert.Null(picker.HiddenTitle);

        // 다시 숨기면 직접 숨긴 것이라 250 이 되어도 숨어 있다.
        await app.Main.ToggleListedCommand.ExecuteAsync(app.Row("low"));
        await Save("low", 250);
        await app.Library.LoadAsync();
        Assert.Equal(["low"], picker.HiddenCards.Select(card => card.Item.Character.Name));
        // 다시 켜도 남는다.
        var next = new TestApp(store, new MemoryKeyStore(), Server.Fixtures(), settings);
        await next.Library.LoadAsync();
        Assert.Equal(["star", "high", "lower", "added"], next.Names);

        Task Save(string ocid, int level, CharacterOrigin origin = CharacterOrigin.Account) =>
            store.SaveCharacterAsync(new SavedCharacter(ocid, ocid, "스카니아", "비숍", level, origin));
    }

    /// <summary>닉네임으로 추가해 둔 캐릭터가 나중에 계정의 목록에 들어와도 추가한 것이라 숨기지 않는다.</summary>
    [Fact]
    public async Task 닉네임으로_추가한_캐릭터는_계정의_목록에_있어도_레벨로_숨기지_않는다()
    {
        var store = Open();
        var added = new SavedCharacter("added", "added", "스카니아", "비숍", 200, CharacterOrigin.Manual);
        await store.SaveCharacterAsync(added);
        var own = added with { Origin = CharacterOrigin.Account };
        await store.ReplaceAccountCharactersAsync([own, own with { Ocid = "high", Name = "high", Level = 280 }, own with { Ocid = "low", Name = "low" }]);
        var app = new TestApp(store, new MemoryKeyStore(), Server.Fixtures());
        await app.Library.LoadAsync();
        Assert.Equal(["high", "added"], app.Names);
        // 직접 숨기면 숨는다.
        await app.Main.ToggleListedCommand.ExecuteAsync(app.Row("added"));
        Assert.Equal(["high"], app.Names);
    }

    [Fact]
    public async Task 계정에_250_이상이_없으면_모두_보이다가_생기면_낮은_것을_숨긴다()
    {
        var store = Open();
        await Save("a", 249);
        await Save("b", 200);
        // 추가한 캐릭터의 레벨은 보지 않는다.
        await store.SaveCharacterAsync(new SavedCharacter("added", "added", "스카니아", "비숍", 280, CharacterOrigin.Manual));
        var app = new TestApp(store, new MemoryKeyStore(), Server.Fixtures());
        await app.Library.LoadAsync();
        Assert.Equal(["added", "a", "b"], app.Names);
        await Save("a", 250);
        await app.Library.ReloadQuietlyAsync();
        Assert.Equal(["added", "a"], app.Names);
        await Save("b", 250);
        await app.Library.ReloadQuietlyAsync();
        Assert.Equal(["added", "a", "b"], app.Names);

        Task Save(string ocid, int level) => store.SaveCharacterAsync(new SavedCharacter(ocid, ocid, "스카니아", "비숍", level, CharacterOrigin.Account));
    }

    [Fact]
    public async Task 레벨이_낮아_숨은_캐릭터는_그림을_받지_않고_닉네임으로_찾으면_다시_보인다()
    {
        var server = new StubTransport(address => address.Resource() == "list"
            ? (200, """
                {"account_list":[{"account_id":"account","character_list":[
                  {"ocid":"ocid-1","character_name":"시험하나","world_name":"스카니아","character_class":"비숍","character_level":251},
                  {"ocid":"ocid-4","character_name":"시험넷","world_name":"스카니아","character_class":"아란","character_level":120}]}]}
                """)
            : Server.Answer(address));
        var app = await Ready(server);
        await Until(() => app.Main.Detail is CharacterModel { IsRefreshing: false });
        app.Main.Selected = app.Main.Worlds[0];
        app.Main.ToggleHiddenCommand.Execute(null);
        await Until(() => Assert.IsType<CharacterPickerModel>(app.Main.Detail).Cards.All(card => card.Image is not null));
        await Task.Delay(100, Cancellation);
        Assert.DoesNotContain(server.Requests, request => request.Address.Query("ocid") == "ocid-4");

        app.Main.NewName = "시험넷";
        await app.Main.AddCommand.ExecuteAsync(null);
        Assert.Equal("ocid-4", Assert.IsType<CharacterModel>(app.Main.Detail).Ocid);
        Assert.False(app.Row("시험넷").Character.IsHidden);
        Assert.DoesNotContain(server.Requests, request => request.Address.Resource() == "id");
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
        // 그림과 월드만 흐리고 이름과 별은 또렷하다.
        Assert.Equal((0.6, 0.6), (Shown<RemoteImage>(image => image.Name == "Look"), Shown<RemoteImage>(image => image.Classes.Contains("world"))));
        Assert.Equal((1.0, 1.0), (Shown<TextBlock>(text => text.Name == "CardName"), Shown<Button>(button => button.Classes.Contains("star"))));
        Press(PhysicalKey.Tab);
        Assert.Equal("many-40", Assert.IsType<Button>(window.FocusManager.GetFocusedElement()).Tag);

        // 접으면 버튼에 그대로 남는다.
        button.Focus(NavigationMethod.Tab);
        Press(PhysicalKey.Enter);
        Assert.False(note.IsEffectivelyVisible);
        Assert.Same(button, window.FocusManager.GetFocusedElement());
        window.Close();

        // 숨긴 카드의 것이 실제로 보이는 짙기.
        double Shown<T>(Func<T, bool> isWanted) where T : Control => Find<ItemsControl>("HiddenList").GetVisualDescendants().OfType<T>().First(isWanted)
            .GetSelfAndVisualAncestors().Aggregate(1.0, (opacity, visual) => opacity * visual.Opacity);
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


    [AvaloniaFact]
    public async Task 카드의_버튼은_올리거나_초점이_오면_보이고_누르면_숨긴다()
    {
        var app = await Ready();
        await app.Main.OpenAsync();
        await Until(() => !app.Library.IsLoading);
        app.Main.Selected = app.Main.Worlds[0];
        var window = new MainWindow { DataContext = app.Main, Width = 1200, Height = 800 };
        window.Show();
        // 기본 정보가 오면 카드를 새로 놓는다.
        await Until(() => Assert.IsType<CharacterPickerModel>(app.Main.Detail).Cards.All(card => card.Image is not null) && !app.Library.IsLoading);
        Dispatcher.UIThread.RunJobs();
        var count = app.Main.Items.Count;
        var hide = Hides()[0];
        Assert.Equal(("숨기기", "시험하나 숨기기", 0), (hide.Content, AutomationProperties.GetName(hide), hide.Opacity));
        hide.Focus(NavigationMethod.Tab);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(1, hide.Opacity);
        // 글이 별과 겹치지 않는다.
        var star = window.GetVisualDescendants().OfType<Button>().First(button => button.Classes.Contains("star"));
        Assert.True(Left(hide) + hide.Bounds.Width <= Left(star), $"{Left(hide) + hide.Bounds.Width} > {Left(star)}");
        window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        window.KeyReleaseQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        await Until(() => app.Main.Items.Count == count - 1);
        // 누른 카드가 사라져도 키보드로 이어 쓸 수 있다.
        await Until(() => window.FocusManager?.GetFocusedElement() is Button { IsEffectivelyVisible: true });
        window.Close();

        List<Button> Hides() => [.. window.GetVisualDescendants().OfType<Button>().Where(button => button.Classes.Contains("hide"))];
        double Left(Control control) => control.TranslatePoint(default, window)!.Value.X;
    }
}
