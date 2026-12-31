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
        await Until(() => app.Main.Detail is CharacterModel { IsRefreshing: false });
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
