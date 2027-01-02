using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using MapleDock.App.Growth;
using MapleDock.Core.Models;

namespace MapleDock.Tests.App;

/// <summary>성장 차트에서 그날의 값을 고른다.</summary>
public class GrowthChartTests : StoreTests
{
    private static readonly GameDate First = Stub.Day("2026-12-01");

    private static DailyRecord Record(int day, long? power = 1000, int? preset = 1, int? level = 285, double? rate = 50) => new(First.AddDays(day), level, rate, power, preset);

    private static string Plain(string? text) => text?.Replace('\u00a0', ' ') ?? "";

    [Fact]
    public void 값이_있는_날만_고를_수_있고_프리셋을_함께_적는다()
    {
        DailyRecord[] records = [Record(0, 123_456_789, 2), Record(1, null, 2, 285, null), Record(2, 1000, null, null)];
        Assert.Equal(["26.12.1 1억 2345만 6789 · 프리셋 2", "26.12.3 1000"], ChartDay.Power(records).Select(day => $"{day.Date.Date:yy.M.d} {Plain(day.Text)}"));
        Assert.Equal(["Lv.285 50.0%", "Lv.285 0.0%"], ChartDay.Level(records).Select(day => Plain(day.Text)));
        Assert.Equal(["+12.0%", "-3.0% · 7일 평균 +4.5%"], ChartDay.Daily([new(First, 0.12, null), new(First.AddDays(1), -0.03, 0.045)]).Select(day => Plain(day.Text)));
        // 좁으면 값 사이에서만 줄을 바꾼다.
        Assert.Equal(["1억\u00a02345만\u00a06789\u00a0·", "프리셋\u00a02"], ChartDay.Power(records)[0].Text.Split(' '));
    }

    /// <summary>웹의 growth.test.mjs 도 같은 자료로 본다. 기록은 1일, 2일, 6일, 11일이다.</summary>
    [Theory]
    [InlineData(0, 1), InlineData(0.04, 1), InlineData(0.05, 2), InlineData(0.1, 2), InlineData(0.29, 2), InlineData(0.3, 6), InlineData(0.74, 6), InlineData(0.75, 11), InlineData(1, 11)]
    public void 가리킨_자리에서_가장_가까운_날을_고른다(double at, int day)
    {
        ChartDay[] days = [.. new[] { 1, 2, 6, 11 }.Select(date => new ChartDay(First.AddDays(date - 1), ""))];
        Assert.Equal(First.AddDays(day - 1), ChartDay.Nearest(days, at).Date);
        Assert.Equal(First, ChartDay.Nearest([days[0]], at).Date);
    }

    [Fact]
    public void 안내선의_최고와_최저는_선이_닿는_값이다()
    {
        Assert.Equal(new ChartScale(1000, 500, "최고 1500", "최저 1000"), ChartScale.Power([Record(0), Record(1, 1500), Record(2, 1200)]));
        // 하루뿐이거나 모두 같으면 선이 맨 아래에 있다.
        Assert.Equal(new ChartScale(1000, 1, null, "1000"), ChartScale.Power([Record(0), Record(1)]));
        Assert.Equal(new ChartScale(285.5, 1, null, "Lv.285 50.0%"), ChartScale.Level([Record(0)]));
        var (lowest, span, top, bottom) = ChartScale.Level([Record(0, rate: 50), Record(1, rate: 50.2)]);
        Assert.Equal((285.5, 0.002, "최고 Lv.285 50.2%", "최저 Lv.285 50.0%"), (lowest, Math.Round(span, 9), top, bottom));
        Assert.Equal(new ChartScale(0, 0.12, "최고 +12.0%", "0%"), ChartScale.Daily([new(First, 0.12, null), new(First.AddDays(1), -0.5, 0.1)]));
        Assert.Equal(new ChartScale(0, 0.01, "+1.0%", "0%"), ChartScale.Daily([new(First, 0.002, null)]));
        // 기간 앞의 날이 든 평균이 더 높으면 위는 그 기간의 최고가 아니다.
        Assert.Equal(new ChartScale(0, 0.4, "+40.0%", "0%"), ChartScale.Daily([new(First, 0.01, 0.4), new(First.AddDays(1), 0.02, 0.3)]));
        Assert.Equal("최고 +1.0%", ChartScale.Daily([new(First, 0.01, 0.010000000000000002)]).Top);
    }

    [AvaloniaFact]
    public async Task 가리키면_그날의_값을_보이고_누른_날에만_이날_보기가_나온다()
    {
        var store = Open();
        var last = GameDate.LatestRecorded(DateTimeOffset.UtcNow);
        for (var day = 0; day < 20; day++)
        {
            // 열흘째는 비어 왔다.
            var (levelText, powerText) = day == 9 ? ("null", "null") : ("285", $"\"{98_000_000 + day * 1_234_567}\"");
            await store.SaveRecordAsync(Stub.Utf8($$"""{"character_level":{{levelText}},"character_exp_rate":"{{10 + day}}.000"}"""), CharacterResource.Basic, "a", last.AddDays(day - 19));
            await store.SaveRecordAsync(Stub.Utf8($$"""{"final_stat":[{"stat_name":"전투력","stat_value":{{powerText}}}]}"""), CharacterResource.Stat, "a", last.AddDays(day - 19));
            await store.SaveRecordAsync(Stub.Utf8($$"""{"preset_no":{{(day < 12 ? 1 : 2)}}}"""), CharacterResource.ItemEquipment, "a", last.AddDays(day - 19));
        }
        var server = Server.Fixtures();
        var app = new TestApp(store, new MemoryKeyStore("dummy"), server);
        List<GameDate> opened = [];
        using var model = new GrowthModel("a", null, store, new BackfillRunner(app.Access, store), app.Access) { OpenDay = opened.Add };
        var window = new Window { Content = new GrowthView { DataContext = model }, Width = 720, Height = 1100 };
        window.Show();
        await model.LoadAsync();
        window.UpdateLayout();
        var charts = window.GetVisualDescendants().OfType<GrowthChartCanvas>().ToList();
        var (power, level) = (charts[0], charts[1]);
        string[] Lines() => [Plain(model.PowerPick.Text), Plain(model.LevelPick.Text), Plain(model.GrowthPick.Text)];
        List<Button> Buttons()
        {
            window.UpdateLayout();
            return [.. window.GetVisualDescendants().OfType<Button>().Where(button => button.IsEffectivelyVisible && button.Content is "이날 보기")];
        }
        Point Place(Control chart, double at, double down = 0.5) => chart.TranslatePoint(new Point(12 + (chart.Bounds.Width - 24) * at, chart.Bounds.Height * down), window)!.Value;
        string Text(int day) => $"{last.AddDays(day - 19).Date:yy.M.d} · {(98_000_000L + day * 1_234_567).ToKoreanGrouped()} · 프리셋 {(day < 12 ? 1 : 2)}";

        var latest = Lines();
        Assert.Equal(Text(19), latest[0]);
        Assert.Equal(new[] { true, true, true }, latest.Select(line => line.StartsWith($"{last.Date:yy.M.d} · ", StringComparison.Ordinal)));
        var place = power.TranslatePoint(default, window);

        // 가리키기만 하면 벗어날 때 가장 최근 값으로 돌아간다.
        window.MouseMove(Place(power, 5 / 19.0));
        Assert.Equal(Text(5), Lines()[0]);
        Assert.Equal(latest[1..], Lines()[1..]);
        Assert.Empty(Buttons());
        window.MouseMove(new Point(2, 2));
        Assert.Equal(latest, Lines());

        // 비어 온 날을 누르면 옆의 날이다.
        Click(power, 9.4 / 19);
        Assert.Equal(Text(10), Lines()[0]);
        Assert.Equal(last.AddDays(-9), Assert.Single(Buttons()).Tag);
        Assert.Equal(place, power.TranslatePoint(default, window));
        window.MouseMove(Place(power, 0.1));
        Assert.Equal(Text(10), Lines()[0]);
        Assert.True(power.IsFocused);

        // 화살표는 값이 있는 날로만 옮긴다.
        Press(PhysicalKey.ArrowLeft);
        Assert.Equal(Text(8), Lines()[0]);
        Press(PhysicalKey.ArrowRight);
        Assert.Equal(Text(10), Lines()[0]);
        Press(PhysicalKey.End);
        Press(PhysicalKey.ArrowRight);
        Assert.Equal(Text(19), Lines()[0]);
        Press(PhysicalKey.Home);
        Assert.Equal(Text(0), Lines()[0]);
        Press(PhysicalKey.Enter);
        Assert.Equal([last.AddDays(-19)], opened);
        opened.Clear();
        var spoken = (IValueProvider)ControlAutomationPeer.CreatePeerForElement(power);
        Assert.Equal(("전투력 추이", Text(0)), (ControlAutomationPeer.CreatePeerForElement(power).GetName(), Plain(spoken.Value)));

        // 프리셋을 바꿔도 그날이 있으면 남고, 없으면 놓는다.
        model.Presets.SelectCommand.Execute(1);
        Assert.Equal(Text(0), Lines()[0]);
        model.Presets.SelectCommand.Execute(2);
        Assert.Equal(Text(19), Lines()[0]);
        Assert.Empty(Buttons());
        model.Presets.SelectCommand.Execute(null);

        // 다른 차트를 누르면 앞의 것은 놓는다.
        Click(level, 3 / 19.0);
        Assert.Equal(latest[0], Lines()[0]);
        Assert.Equal($"{last.AddDays(-16).Date:yy.M.d} · Lv.285 13.0%", Lines()[1]);
        var button = Assert.Single(Buttons());
        if (Environment.GetEnvironmentVariable("MAPLEDOCK_SHOTS") is { Length: > 0 } root) ScreenCaptures.Save(window, root, "growth-picked");
        button.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Assert.Equal([last.AddDays(-16)], opened);

        // 다시 누르면 놓는다.
        Click(level, 3 / 19.0);
        Assert.Empty(Buttons());
        window.MouseMove(new Point(2, 2));
        Assert.Equal(latest, Lines());

        // 손가락은 떼면 가리키는 것이 없다.
        Tap(level, 3 / 19.0);
        Assert.Equal(last.AddDays(-16), Assert.Single(Buttons()).Tag);
        Tap(level, 3 / 19.0);
        Assert.Empty(Buttons());
        Assert.Equal(latest, Lines());
        Assert.Empty(server.Requests);
        window.Close();

        void Click(Control chart, double at)
        {
            window.MouseDown(Place(chart, at), MouseButton.Left);
            window.MouseUp(Place(chart, at), MouseButton.Left);
        }

        void Tap(Control chart, double at) => window.TouchEnd(window.TouchBegin(Place(chart, at)), Place(chart, at));

        void Press(PhysicalKey key) => window.KeyPressQwerty(key, RawInputModifiers.None);
    }

    /// <summary>하루뿐이거나 전투력이 그대로인 때. 선이 맨 아래에 있고 적는 값은 하나다.</summary>
    [AvaloniaTheory]
    [InlineData(1), InlineData(5)]
    public async Task 값이_모두_같아도_가운데나_아래에_그린다(int days)
    {
        var store = Open();
        var last = GameDate.LatestRecorded(DateTimeOffset.UtcNow);
        for (var day = 0; day < days; day++)
        {
            await store.SaveRecordAsync(Stub.Utf8("""{"character_level":285,"character_exp_rate":"10.000"}"""), CharacterResource.Basic, "a", last.AddDays(-day));
            await store.SaveRecordAsync(Stub.Utf8("""{"final_stat":[{"stat_name":"전투력","stat_value":"98000000"}]}"""), CharacterResource.Stat, "a", last.AddDays(-day));
            await store.SaveRecordAsync(Stub.Utf8("""{"preset_no":1}"""), CharacterResource.ItemEquipment, "a", last.AddDays(-day));
        }
        var app = new TestApp(store, new MemoryKeyStore("dummy"), Server.Fixtures());
        using var model = new GrowthModel("a", null, store, new BackfillRunner(app.Access, store), app.Access);
        var window = new Window { Content = new GrowthView { DataContext = model }, Width = 480, Height = 900 };
        window.Show();
        await model.LoadAsync();
        window.UpdateLayout();
        var power = window.GetVisualDescendants().OfType<GrowthChartCanvas>().First();
        var labels = power.Children.OfType<TextBlock>().Select(label => label.Text).ToList();
        Assert.Contains("9800만", labels);
        Assert.DoesNotContain(labels, label => label!.StartsWith("최고", StringComparison.Ordinal));
        model.PowerPick.Press(0);
        Assert.Equal(last.AddDays(1 - days), model.PowerPick.Picked);
        if (Environment.GetEnvironmentVariable("MAPLEDOCK_SHOTS") is { Length: > 0 } root) ScreenCaptures.Save(window, root, $"growth-same-{days}");
        window.Close();
    }
}
