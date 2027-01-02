using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using MapleDock.App.Auction;
using MapleDock.App.Characters;
using MapleDock.App.Overview;
using MapleDock.App.Settings;
using MapleDock.Core.Models;
using MapleDock.Core.OpenApi;

namespace MapleDock.Tests.App;

public class SettingsTests : StoreTests
{
    [Fact]
    public async Task 키를_저장하면_입력_칸을_비우고_지울_때는_한_번_더_묻는다()
    {
        var access = new ApiAccess(new MemoryKeyStore(), new MemoryUsageStore(), new AppSettings());
        var model = new KeyForm(access);
        Assert.False(model.SaveCommand.CanExecute(null));
        model.Text = "키 아님";
        await model.SaveCommand.ExecuteAsync(null);
        Assert.StartsWith("키 형식이 아닙니다", model.Error);

        model.Text = " dummy ";
        await model.SaveCommand.ExecuteAsync(null);
        Assert.True(model.HasKey);
        Assert.Null(model.Text);
        Assert.Null(model.Error);

        model.AskDeleteCommand.Execute(null);
        Assert.True(model.IsConfirmingDelete);
        Assert.True(model.HasKey);
        await model.DeleteCommand.ExecuteAsync(null);
        Assert.False(model.HasKey);
        Assert.Null(access.Client);
    }

    [AvaloniaFact]
    public async Task 키를_읽는_동안_연_설정에도_다_읽으면_키가_있다고_보인다()
    {
        var app = new TestApp(Open(), new MemoryKeyStore("dummy"), Server.Fixtures());
        app.Main.Selected = app.PageRow(Destination.Settings);
        var settings = Assert.IsType<SettingsModel>(app.Main.Detail);
        var window = new Window { Width = 800, Height = 700, Content = new SettingsView { DataContext = settings } };
        window.Show();
        Assert.False(IsShown("키가 저장되어 있습니다"));
        await app.Access.LoadAsync();
        Dispatcher.UIThread.RunJobs();
        Assert.Same(settings, app.Main.Detail);
        Assert.True(IsShown("키가 저장되어 있습니다"));
        window.Close();

        bool IsShown(string text) => window.GetVisualDescendants().OfType<TextBlock>().Any(block => block.IsEffectivelyVisible && block.Text?.StartsWith(text, StringComparison.Ordinal) == true);
    }

    [Fact]
    public async Task 키를_바꾸거나_지우면_오늘_쓴_횟수도_그_키의_것으로_바뀐다()
    {
        var app = new TestApp(Open(), new MemoryKeyStore("dummy"), Server.Fixtures());
        await app.Main.OpenAsync();
        // 받기 시작하기 전에도 받는 중이 아니라고 하므로, 목록과 개요의 셋을 다 부를 때까지 기다린다.
        await Until(() => app.Access.UsedToday >= 4 && app.Main.Detail is CharacterModel { IsRefreshing: false });
        app.Main.Selected = app.PageRow(Destination.Settings);
        var settings = Assert.IsType<SettingsModel>(app.Main.Detail);
        // 화면이 마지막으로 읽은 값.
        var shown = settings.UsedToday;
        settings.PropertyChanged += (_, change) =>
        {
            if (change.PropertyName == nameof(SettingsModel.UsedToday)) shown = settings.UsedToday;
        };
        var before = app.Access.UsedToday;
        settings.Key.Text = "other";
        await settings.Key.SaveCommand.ExecuteAsync(null);
        await Until(() => app.Access.UsedToday > 0 && !app.Library.IsLoading && shown == $"{app.Access.UsedToday}회");
        Assert.True(app.Access.UsedToday < before);

        await settings.Key.DeleteCommand.ExecuteAsync(null);
        Assert.Same(settings, app.Main.Detail);
        Assert.Equal("0회", shown);
    }

    /// <summary>"dummy" 로 캐릭터를 보던 앱의 설정. check 는 새 키로 목록을 물을 때의 답이다.</summary>
    private async Task<(TestApp App, MemoryKeyStore Keys, SettingsModel Settings, StubTransport Server)> Opened(Func<(int, string)> check)
    {
        var (keys, isNew) = (new MemoryKeyStore("dummy"), false);
        var server = new StubTransport(address => isNew && address.Resource() == "list" ? check() : Server.Answer(address));
        var app = new TestApp(Open(), keys, server);
        await app.Main.OpenAsync();
        await Until(() => app.Main.Detail is CharacterModel { IsRefreshing: false });
        app.Access.Confirm(AccountId.Parse("mine")!, app.Access.Client!);
        app.Main.Selected = app.PageRow(Destination.Settings);
        isNew = true;
        return (app, keys, Assert.IsType<SettingsModel>(app.Main.Detail), server);
    }

    private static async Task AssertKept(TestApp app, MemoryKeyStore keys, OpenApiClient client)
    {
        Assert.Equal("dummy", (await keys.LoadAsync())?.Value);
        Assert.Same(client, app.Access.Client);
        Assert.Equal("mine", app.Access.Account?.Ouid);
        Assert.Equal(["시험하나", "시험둘", "시험셋"], app.Names);
        await client.GetAsync(Endpoint.CharacterList, cancellation: Cancellation);
    }

    [Theory]
    [InlineData(400, "OPENAPI00005", "API 키가 올바르지 않습니다. 키를 다시 복사해 붙여 넣어 주세요. 쓰던 키는 그대로입니다.")]
    [InlineData(503, "OPENAPI00011", "넥슨 점검 중입니다. 쓰던 키는 그대로입니다.")]
    [InlineData(0, "", "네트워크에 연결하지 못했습니다. 쓰던 키는 그대로입니다.")]
    public async Task 바꿀_키를_확인하지_못하면_쓰던_키와_보던_캐릭터를_그대로_둔다(int status, string code, string reason)
    {
        var fails = true;
        var (app, keys, settings, server) = await Opened(() => !fails ? Server.Answer(new("https://nexon.test/v1/character/list"))
            : status == 0 ? throw new HttpRequestException() : (status, Stub.Error(code)));
        var (client, shown, calls) = (app.Access.Client!, app.Main.SwitcherName, server.Requests.Count);
        settings.Key.Text = "wrong";
        await settings.Key.SaveCommand.ExecuteAsync(null);
        await Until(() => !app.Library.IsLoading && settings.Key.SaveText == "저장");
        Assert.Equal((reason, "wrong", true), (settings.Key.Error, settings.Key.Text, settings.Key.HasKey));
        Assert.Equal(["wrong"], server.Requests.Skip(calls).Select(request => request.Key));
        Assert.Same(settings, app.Main.Detail);
        Assert.Equal(shown, app.Main.SwitcherName);
        // 까닭은 칸 아래에 적었다.
        Assert.Null(app.Library.Error);
        fails = false;
        await AssertKept(app, keys, client);
    }

    [Fact]
    public async Task 바꿀_키가_받아지면_목록을_한_번만_받고_저장한다()
    {
        var (app, keys, settings, server) = await Opened(() => Server.Answer(new("https://nexon.test/v1/character/list")));
        var calls = server.Requests.Count;
        settings.Key.Text = "other";
        await settings.Key.SaveCommand.ExecuteAsync(null);
        await Until(() => !app.Library.IsLoading && settings.Key.SaveText == "저장");
        Assert.Equal("other", (await keys.LoadAsync())?.Value);
        Assert.Equal((null, null), (settings.Key.Error, settings.Key.Text));
        Assert.NotEqual("mine", app.Access.Account?.Ouid);
        Assert.Equal(["other"], server.Requests.Skip(calls).Where(request => request.Address.Resource() == "list").Select(request => request.Key));
        // 확인하며 부른 것도 새 키의 몫이다.
        Assert.Equal($"{server.Requests.Count(request => request.Key == "other")}회", settings.UsedToday);
    }

    /// <summary>키 보관함을 잠시 읽지 못한 것일 수 있어, 읽지 못한 키도 확인하기 전에는 덮지 않는다.</summary>
    [Theory]
    [InlineData(200, "other", null)]
    [InlineData(400, "dummy", "API 키가 올바르지 않습니다. 키를 다시 복사해 붙여 넣어 주세요. 쓰던 키는 그대로입니다.")]
    public async Task 저장된_키를_읽지_못했어도_새_키가_받아져야_바꾼다(int status, string kept, string? reason)
    {
        var keys = new MemoryKeyStore("dummy") { IsBroken = true };
        var app = new TestApp(Open(), keys, new StubTransport(address => status == 200 ? Server.Answer(address) : (status, Stub.Error("OPENAPI00005"))));
        await app.Main.OpenAsync();
        keys.IsBroken = false;
        app.Main.Selected = app.PageRow(Destination.Settings);
        var settings = Assert.IsType<SettingsModel>(app.Main.Detail);
        settings.Key.Text = "other";
        await settings.Key.SaveCommand.ExecuteAsync(null);
        await Until(() => !app.Library.IsLoading && settings.Key.SaveText == "저장");
        Assert.Equal((kept, reason), ((await keys.LoadAsync())?.Value, settings.Key.Error));
        Assert.Equal(status == 200 ? KeyState.Ready : KeyState.Unavailable, app.Access.KeyState);
    }

    /// <summary>쓰던 키로 하루 한도를 다 써서 바꾸는 사람도 있다.</summary>
    [Fact]
    public async Task 쓰던_키의_한도를_다_썼어도_새_키로_바꾼다()
    {
        var (app, keys, settings, _) = await Opened(() => Server.Answer(new("https://nexon.test/v1/character/list")));
        app.Access.Apply(new CallLimits(1000, app.Access.UsedToday));
        settings.Key.Text = "other";
        await settings.Key.SaveCommand.ExecuteAsync(null);
        Assert.Equal("other", (await keys.LoadAsync())?.Value);
    }

    [Theory]
    [InlineData(200)]
    [InlineData(400)]
    public async Task 확인하는_동안_설정을_떠나면_넣은_키를_쓰지_않는다(int status)
    {
        using var gate = new ManualResetEventSlim();
        var (app, keys, settings, server) = await Opened(() =>
        {
            gate.Wait(Cancellation);
            return status == 200 ? Server.Answer(new("https://nexon.test/v1/character/list")) : (status, Stub.Error("OPENAPI00005"));
        });
        var (client, calls) = (app.Access.Client!, server.Requests.Count);
        settings.Key.Text = "other";
        var saving = settings.Key.SaveCommand.ExecuteAsync(null);
        await Until(() => server.Requests.Count > calls);
        Assert.Equal("확인하는 중", settings.Key.SaveText);
        // 두 번 눌러도 한 번만 묻는다.
        Assert.False(settings.Key.SaveCommand.CanExecute(null));
        app.Main.Selected = app.Row("시험둘");
        gate.Set();
        await saving;
        Assert.Equal("ocid-2", Assert.IsType<CharacterModel>(app.Main.Detail).Ocid);
        Assert.Equal((KeyForm.Dropped, true), (app.Library.Error, app.Main.ShowsListError));
        Assert.Single(server.Requests, request => request.Key == "other");
        if (status == 200) await AssertKept(app, keys, client);
        else Assert.Equal(("dummy", client), ((await keys.LoadAsync())?.Value, app.Access.Client));
    }

    [Fact]
    public async Task 확인하는_동안_쓰던_키를_지우면_새_키도_쓰지_않는다()
    {
        using var gate = new ManualResetEventSlim();
        var (app, keys, settings, _) = await Opened(() =>
        {
            gate.Wait(Cancellation);
            return Server.Answer(new("https://nexon.test/v1/character/list"));
        });
        settings.Key.Text = "other";
        var saving = settings.Key.SaveCommand.ExecuteAsync(null);
        await settings.Key.DeleteCommand.ExecuteAsync(null);
        gate.Set();
        await saving;
        Assert.Null(await keys.LoadAsync());
        Assert.Equal((false, null), (settings.Key.HasKey, app.Access.Client));
    }

    [Fact]
    public async Task 새_키를_저장하지_못하면_쓰던_키와_계정이_남는다()
    {
        var (app, keys, settings, _) = await Opened(() => Server.Answer(new("https://nexon.test/v1/character/list")));
        var client = app.Access.Client!;
        keys.IsBroken = true;
        settings.Key.Text = "other";
        await settings.Key.SaveCommand.ExecuteAsync(null);
        Assert.Equal(("키를 저장하지 못했습니다.", "other"), (settings.Key.Error, settings.Key.Text));
        keys.IsBroken = false;
        await AssertKept(app, keys, client);
    }

    /// <summary>키 없이 보던 사람도 설정에서 키를 넣을 수 있다. 틀린 키가 남으면 보던 것도 막힌다.</summary>
    [Theory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public async Task 키가_없을_때_설정에_넣은_틀린_키는_지우고_까닭을_칸_아래에_적는다(bool canLookUp, bool leaves)
    {
        using var gate = new ManualResetEventSlim();
        var keys = new MemoryKeyStore();
        var app = new TestApp(Open(), keys, new StubTransport(_ =>
        {
            gate.Wait(Cancellation);
            return (400, Stub.Error("OPENAPI00005"));
        }), lookup: canLookUp ? LookupServer.Fixtures() : null);
        await app.Main.OpenAsync();
        app.Main.Selected = app.PageRow(Destination.Settings);
        var settings = Assert.IsType<SettingsModel>(app.Main.Detail);
        settings.Key.Text = "wrong";
        await settings.Key.SaveCommand.ExecuteAsync(null);
        settings.Key.Text = "again";
        Assert.Equal(("확인하는 중", false), (settings.Key.SaveText, settings.Key.SaveCommand.CanExecute(null)));
        if (leaves) app.Main.Selected = app.PageRow(Destination.Listing);
        gate.Set();
        await Until(() => settings.Key.SaveText == "저장" && app.Access.KeyState == KeyState.Missing);
        Assert.Null(await keys.LoadAsync());
        Assert.Equal(canLookUp, app.Access.IsKeyless);
        if (leaves) return;
        Assert.Same(settings, app.Main.Detail);
        Assert.Equal((KeyForm.Rejected, false), (settings.Key.Error, settings.Key.HasKey));
        Assert.Null(app.Library.Error);
    }

    [Fact]
    public async Task 키가_없을_때_연결하지_못하면_넣은_키를_저장해_둔다()
    {
        var keys = new MemoryKeyStore();
        var app = new TestApp(Open(), keys, new StubTransport(_ => throw new HttpRequestException()));
        await app.Main.OpenAsync();
        app.Main.Selected = app.PageRow(Destination.Settings);
        var settings = Assert.IsType<SettingsModel>(app.Main.Detail);
        settings.Key.Text = "dummy";
        await settings.Key.SaveCommand.ExecuteAsync(null);
        await Until(() => app.Library.Error is not null && settings.Key.SaveText == "저장");
        Assert.Equal("dummy", (await keys.LoadAsync())?.Value);
        Assert.True(settings.Key.HasKey);
    }

    [Fact]
    public async Task 저장소가_고장_나면_알린다()
    {
        var access = new ApiAccess(new MemoryKeyStore { IsBroken = true }, new MemoryUsageStore(), new AppSettings());
        await access.LoadAsync();
        Assert.Equal(KeyState.Unavailable, access.KeyState);
        var model = new KeyForm(access) { Text = "dummy" };
        await model.SaveCommand.ExecuteAsync(null);
        Assert.Equal("키를 저장하지 못했습니다.", model.Error);
        Assert.Equal("dummy", model.Text);
    }

    /// <summary>키를 어디에 두고 어디로 보내는지는 접지 않는다. 나머지는 눌러야 보인다.</summary>
    [AvaloniaFact]
    public void 키의_안내는_보관과_전송만_보이고_나머지는_접는다()
    {
        var window = new Window { Width = 400, Height = 680, Content = new KeySetupView { DataContext = new KeyForm(new ApiAccess(new MemoryKeyStore(), new MemoryUsageStore(), new AppSettings())) } };
        window.Show();
        var toggle = window.GetVisualDescendants().OfType<ToggleButton>().Single();
        Assert.Equal("저장하는 것 자세히", AutomationProperties.GetName(toggle));
        var before = Shown();
        Assert.Contains(before, text => text.Contains("이 기기에만") && text.Contains("넥슨 Open API에만"));
        // 이 앱에 서버 주소가 없으면 우리 서버 이야기를 하지 않는다.
        Assert.DoesNotContain(before, text => text.Contains("다른 프로그램") || text.Contains("우리 서버"));
        toggle.IsChecked = true;
        Dispatcher.UIThread.RunJobs();
        Assert.Contains(Shown(), text => text.Contains("다른 프로그램"));
        window.Close();

        List<string> Shown() => [.. window.GetVisualDescendants().OfType<TextBlock>().Where(text => text.IsEffectivelyVisible).Select(text => text.Text ?? "")];
    }

    [Fact]
    public void 한도와_월드는_다시_켜도_남는다()
    {
        var settings = AppSettings.Load(File);
        var model = new SettingsModel(new ApiAccess(new MemoryKeyStore(), new MemoryUsageStore(), settings), new AuctionModel(new FakeBrowsers()), TestApp.NoUpdate());
        Assert.False(model.ApplyCommand.CanExecute(null));
        model.PerDay = 500;
        model.ApplyCommand.Execute(null);
        settings.World = "루나";
        settings.Save();
        var reopened = AppSettings.Load(File);
        Assert.Equal((5, 500, "루나"), (reopened.PerSecond, reopened.PerDay, reopened.World));

        System.IO.File.WriteAllText(File, "{");
        Assert.Equal(1000, AppSettings.Load(File).PerDay);
    }

    [Theory]
    // 앞의 둘은 대표 하나만 고르던 때(2026-12-30 전)의 설정이다.
    [InlineData("""{"World":"루나","MainCharacterOcid":"a"}""", "a", new[] { "a" }), InlineData("""{"MainCharacterOcid":""}""", "", new string[0])]
    [InlineData("""{"MainCharacterOcid":"b","FavoriteOcids":["a","b"]}""", "b", new[] { "a", "b" }), InlineData("""{"MainCharacterOcid":"","FavoriteOcids":["a"]}""", "", new[] { "a" })]
    public void 하나만_고르던_대표는_즐겨찾기로_옮긴다(string saved, string main, string[] favorites)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(File)!);
        System.IO.File.WriteAllText(File, saved);
        var settings = AppSettings.Load(File);
        AssertMoved(settings);
        settings.ShownOcids.Add("c");
        settings.Save();
        var reopened = AppSettings.Load(File);
        AssertMoved(reopened);
        Assert.Equal(["c"], reopened.ShownOcids);

        void AssertMoved(AppSettings settings)
        {
            Assert.Equal(main, settings.MainCharacterOcid);
            Assert.Equal(favorites, settings.FavoriteOcids.Order());
        }
    }

    [Theory]
    [InlineData("75.00", "%", "75%"), InlineData("12.34", "%", "12.34%"), InlineData("12345678", "", "1234만 5678")]
    [InlineData("50000", "", "50,000"), InlineData(null, "%", "-"), InlineData("없음", "", "없음")]
    public void 스탯_표기(string? value, string unit, string expected) => Assert.Equal(expected, StatGroup.Text(value, unit));

    [Fact]
    public void 전투_보조는_값이_있는_줄만_적는다()
    {
        Assert.Equal(
            ["재사용 대기시간 감소 2초", "재사용 대기시간 감소 5%", "속성 내성 무시 12.5%", "공격 속도 8"],
            Support("""
                {"stat_name":"재사용 대기시간 감소 (초)","stat_value":"2"},{"stat_name":"재사용 대기시간 감소 (%)","stat_value":"5"},
                {"stat_name":"재사용 대기시간 미적용","stat_value":"0"},{"stat_name":"속성 내성 무시","stat_value":"12.50"},
                {"stat_name":"상태이상 추가 데미지","stat_value":"0.00"},{"stat_name":"소환수 지속시간 증가","stat_value":null},{"stat_name":"공격 속도","stat_value":"8"}
                """));
        Assert.Null(Support("""{"stat_name":"재사용 대기시간 감소 (초)","stat_value":"0"},{"stat_name":"속성 내성 무시","stat_value":"0.00"}"""));

        static IEnumerable<string>? Support(string stats)
        {
            var groups = StatGroup.Columns(Endpoint.Character(CharacterResource.Stat, "x").Decode(Stub.Utf8($$"""{"final_stat":[{{stats}}]}"""))).SelectMany(column => column).ToList();
            // 다른 묶음은 값이 없어도 줄을 남긴다.
            Assert.Equal(["공격", "능력치", "사냥", "포스"], groups.Select(group => group.Title).Where(title => title != "전투 보조"));
            Assert.All(groups.Where(group => group.Title != "전투 보조").SelectMany(group => group.Lines), line => Assert.Equal("-", line.Value));
            return groups.SingleOrDefault(group => group.Title == "전투 보조")?.Lines.Select(line => $"{line.Label} {line.Value}");
        }
    }
}
