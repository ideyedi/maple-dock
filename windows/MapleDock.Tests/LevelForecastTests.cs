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

    /// <summary>웹의 GrowthTests 도 읽는 자료다. 하루가 "레벨 경험치%" 이고, null 은 기록이 없는 날이다.</summary>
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
                parts.Length > 1 ? double.Parse(parts[1], CultureInfo.InvariantCulture) : null, null, null);
        }).ToList();
        Assert.Equal(item.Text, GrowthText.Forecast(LevelForecast.From(records, Stub.Day(item.Last))));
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
