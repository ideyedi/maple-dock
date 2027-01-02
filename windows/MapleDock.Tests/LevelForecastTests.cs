using System.Globalization;
using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using MapleDock.App.Growth;
using MapleDock.Core.Models;
using MapleDock.Core.OpenApi;
using MapleDock.Tests.App;

namespace MapleDock.Tests;

public class LevelForecastTests : StoreTests
{
    private sealed record Case(string Name, string Last, string First, string?[] Days, string? Text);

    /// <summary>웹의 GrowthTests 도 읽는 자료다. 하루가 "레벨 경험치% 경험치" 이고, 남기지 않은 값은 적지 않는다. null 은 기록이 없는 날이다.</summary>
    private static readonly Dictionary<string, Case> Cases =
        JsonSerializer.Deserialize<Case[]>(Stub.Fixture("level-forecast"), JsonSerializerOptions.Web)!.ToDictionary(item => item.Name);

    public static TheoryData<string> Names => [.. Cases.Keys];

    [Theory]
    [MemberData(nameof(Names))]
    public void 최근_속도로_다음_레벨까지의_날을_셈한다(string name)
    {
        var item = Cases[name];
        var records = item.Days.Index().Where(day => day.Item is not null).Select(day =>
        {
            var parts = day.Item!.Split(' ');
            return new DailyRecord(
                Stub.Day(item.First).AddDays(day.Index), int.Parse(parts[0], CultureInfo.InvariantCulture),
                parts.Length > 1 ? double.Parse(parts[1], CultureInfo.InvariantCulture) : null, null, null,
                parts.Length > 2 ? long.Parse(parts[2], CultureInfo.InvariantCulture) : null);
        }).ToList();
        Assert.Equal(item.Text, GrowthText.Forecast(LevelForecast.From(records, Stub.Day(item.Last))));
    }

    /// <summary>응답의 비율은 소수 셋째 자리까지다. 반올림인지 버림인지는 모른다.</summary>
    [Theory]
    [InlineData(MidpointRounding.AwayFromZero), InlineData(MidpointRounding.ToZero)]
    public void 비율의_소수_자리는_예상을_하루_넘게_흔들지_않는다(MidpointRounding rounding)
    {
        var random = new Random(13);
        var (compared, latest, off) = (0, 0, 0);
        for (var round = 0; round < 20_000; round++)
        {
            // 레벨마다 필요한 경험치와 하루에 버는 경험치를 흩고, 지금 레벨의 1% 쯤에서 끝나게 한다.
            long[] needed = [.. Enumerable.Range(0, 3).Select(_ => random.NextInt64(1_000_000_000_000, 4_000_000_000_000))];
            var pace = needed[2] / (2 + random.NextDouble() * 360);
            var ends = needed[0] + needed[1] + (long)(needed[2] * (0.005 + random.NextDouble() * 0.02));
            var total = ends - (long)(pace * 27 * 1.1);
            List<(int Level, long Experience)> days = [];
            for (var day = 0; day < 28; day++)
            {
                if (total >= 0) days.Add(total < needed[0] ? (283, total) : total < needed[0] + needed[1] ? (284, total - needed[0]) : (285, total - needed[0] - needed[1]));
                total = Math.Min(total + (long)(pace * (0.6 + random.NextDouble())), needed.Sum() - 1);
            }
            var last = Stub.Day("2026-12-28");
            LevelForecast? Of(Func<decimal, decimal> written) => LevelForecast.From(
            [
                .. days.Select((day, index) => new DailyRecord(
                    last.AddDays(index + 1 - days.Count), day.Level, (double)written((decimal)day.Experience / needed[day.Level - 283] * 100), null, null, day.Experience)),
            ], last);
            if (Of(rate => rate) is not { } exact || Of(rate => Math.Round(rate, 3, rounding)) is not { } rounded) continue;
            compared++;
            latest = Math.Max(latest, exact.Latest);
            off = Math.Max(off, Math.Max(Math.Abs(exact.Soonest - rounded.Soonest), Math.Abs(exact.Latest - rounded.Latest)));
        }
        TestContext.Current.TestOutputHelper?.WriteLine($"{compared}번, 가장 먼 예상 {latest}일, 가장 크게 어긋난 것 {off}일");
        Assert.True(compared > 10_000 && latest > 300, $"{compared}, {latest}");
        Assert.Equal(1, off);
    }

    [AvaloniaFact]
    public async Task 성장_화면은_예상할_수_있을_때만_어느_기간에서나_같은_줄을_보인다()
    {
        var store = Open();
        var last = GameDate.LatestRecorded(DateTimeOffset.UtcNow);
        async Task Save(int daysAgo, int rate) => await store.SaveRecordAsync(
            Stub.Utf8($$"""{"character_level":285,"character_exp_rate":"{{rate}}.000"}"""), CharacterResource.Basic, "a", last.AddDays(-daysAgo));
        var app = new TestApp(store, new MemoryKeyStore("dummy"), Server.Fixtures());
        using var model = new GrowthModel("a", null, store, new BackfillRunner(app.Access, store), app.Access);
        var window = new Window { Content = new GrowthView { DataContext = model }, Width = 400, Height = 900 };
        window.Show();
        List<string?> Lines()
        {
            window.UpdateLayout();
            return [.. window.GetVisualDescendants().OfType<TextBlock>().Where(text => text.IsEffectivelyVisible && text.Text?.StartsWith("최근 속도면", StringComparison.Ordinal) == true).Select(text => text.Text)];
        }

        for (var day = 0; day < 7; day++) await Save(day, 70 - day * 2);
        await model.LoadAsync();
        Assert.Empty(Lines());

        for (var day = 7; day <= 10; day++) await Save(day, 70 - day * 2);
        await model.LoadAsync();
        foreach (var range in HistoryRangeExtensions.AllRanges)
        {
            await model.SelectRangeCommand.ExecuteAsync(range);
            Assert.Equal(["최근 속도면 15일쯤 뒤 Lv.286"], Lines());
        }
        window.Close();
    }
}
