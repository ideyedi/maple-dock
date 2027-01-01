using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using MapleDock.App.Compare;
using MapleDock.App.Settings;
using MapleDock.App.Shared;
using MapleDock.Core.Models;
using MapleDock.Core.OpenApi;
using MapleDock.Core.Storage;

namespace MapleDock.Tests.App;

public class CompareModelTests : StoreTests
{
    private const string All = "basic:a stat:a item-equipment:a hexamatrix:a basic:b stat:b item-equipment:b hexamatrix:b";

    private static SavedCharacter Character(string ocid) => new(ocid, $"시험{ocid}", "스카니아", "비숍", 285, CharacterOrigin.Account);

    /// <summary>b 의 전투력은 a 의 절반이다.</summary>
    private static (int, string) Answer(Uri address) => (200, (address.Resource(), address.Query("ocid")) switch
    {
        ("basic", var ocid) => Stub.FixtureText("basic").Replace("시험캐릭터", $"시험{ocid}"),
        ("stat", var ocid) => $$"""{"final_stat":[{"stat_name":"전투력","stat_value":"{{(ocid == "b" ? 50_000_000 : 100_000_000)}}"},{"stat_name":"데미지","stat_value":"50.00"}]}""",
        ("hexamatrix", "b") => """{"character_hexa_core_equipment":[{"hexa_core_name":"가","hexa_core_level":9,"hexa_core_type":"스킬 코어"}]}""",
        ("hexamatrix", _) => "{}",
        var (name, _) => Stub.FixtureText(name),
    });

    private static Func<Uri, (int, string)> Failing(int status, string code, params string[] calls) =>
        address => calls.Contains(Call(address)) ? (status, Stub.Error(code)) : Answer(address);

    private static string Call(Uri address) => $"{address.Resource()}:{address.Query("ocid")}";

    private sealed record Screen(CompareModel Model, StubTransport Server, ApiAccess Access, SnapshotStore Store)
    {
        public string Calls => string.Join(" ", Server.Requests.Select(request => Call(request.Address)).Distinct());

        public Task Show(params string[] ocids) => Model.ShowAsync([.. ocids.Select(Character)], ocids.FirstOrDefault());

        public async Task Pick(string ocid, int missing)
        {
            Model.RightChoice = Model.Choices.Single(choice => choice.Ocid == ocid);
            await Until(() => Model.MissingCount == missing && (missing > 0 || Model.HasResult));
        }

        public ComparedRow Row(string label) => Model.Sections.SelectMany(section => section.Rows).Single(row => row.Label == label).Row;
    }

    private async Task<Screen> OpenScreen(Func<Uri, (int, string)>? answer = null, string? key = "dummy")
    {
        var (store, server) = (Open(), new StubTransport(answer ?? Answer));
        var access = new ApiAccess(new MemoryKeyStore(key), new MemoryUsageStore(), new AppSettings(), (key, limiter) => new OpenApiClient(key, limiter, server) { RetryWaits = [TimeSpan.Zero, TimeSpan.Zero] });
        access.Apply(new CallLimits(1000, 1000));
        await access.LoadAsync();
        return new(new CompareModel(access, store), server, access, store);
    }

    private static async Task Save(Screen screen, string ocid, bool hasHexa = true)
    {
        foreach (var save in new Func<Task>[]
        {
            () => Put(CharacterResource.Basic, "basic"), () => Put(CharacterResource.Stat, "stat"), () => Put(CharacterResource.ItemEquipment, "item-equipment"),
            () => hasHexa ? Put(CharacterResource.HexaMatrix, "hexamatrix") : Task.CompletedTask,
        }) await save();

        Task Put<T>(CharacterResource<T> resource, string name) =>
            // 오래전에 받은 것도 받은 것이다.
            screen.Store.SaveLatestAsync(Stub.Utf8(Answer(new Uri($"https://nexon.test/v1/character/{name}?ocid={ocid}")).Item2), resource, ocid, DateTimeOffset.UtcNow.AddDays(-3));
    }

    [AvaloniaFact]
    public async Task 둘을_골라도_누르기_전에는_부르지_않고_누르면_없는_것만_받아_견준다()
    {
        var screen = await OpenScreen();
        await screen.Show("a", "b", "c");
        Assert.Equal((CharacterComparison.Empty, false), (screen.Model.PickText, screen.Model.HasMissing));
        await screen.Pick("b", missing: 8);
        Assert.Equal((null, "비교하기 · 호출 8건", false, ""), (screen.Model.PickText, screen.Model.FetchText, screen.Model.HasResult, screen.Calls));

        await screen.Model.FetchCommand.ExecuteAsync(null);
        Assert.Equal((All, false), (screen.Calls, screen.Model.HasMissing));
        Assert.Equal("시험a의 전투력이 2배 높습니다", screen.Model.Headline);
        Assert.Equal(("시험a", "시험b"), (screen.Model.LeftName!.Name, screen.Model.RightName!.Name));
        Assert.Equal(["스탯", "장비", "HEXA"], screen.Model.Sections.Select(section => section.Title));
        Assert.Equal(new("스킬 코어", "없음", "9", ComparedLead.Right), screen.Row("스킬 코어") with { Lead = ComparedLead.Right });

        // 이제는 받은 것으로 바로 견주고, 새로 고른 쪽만 센다.
        await screen.Pick("c", missing: 4);
        Assert.Equal((false, All), (screen.Model.HasResult, screen.Calls));
        await screen.Pick("b", missing: 0);
        Assert.Equal(All, screen.Calls);
    }

    [AvaloniaFact]
    public async Task 받아_둔_것이_다_있으면_바로_견주고_일부만_없으면_그것만_부른다()
    {
        var screen = await OpenScreen();
        await Save(screen, "a");
        await Save(screen, "b", hasHexa: false);
        await Save(screen, "c");
        await screen.Show("a", "b", "c");
        await screen.Pick("c", missing: 0);
        Assert.Equal("전투력이 비슷합니다", screen.Model.Headline);
        await screen.Pick("b", missing: 1);
        Assert.Equal("비교하기 · 호출 1건", screen.Model.FetchText);
        await screen.Model.FetchCommand.ExecuteAsync(null);
        Assert.Equal(("hexamatrix:b", true), (screen.Calls, screen.Model.HasResult));
    }

    [AvaloniaFact]
    public async Task 같은_캐릭터를_고르면_다른_캐릭터를_고르라고_한다()
    {
        var screen = await OpenScreen();
        await Save(screen, "a");
        await screen.Show("a", "b");
        screen.Model.RightChoice = screen.Model.Choices[0];
        Assert.Equal((CharacterComparison.Same, false, false), (screen.Model.PickText, screen.Model.HasResult, screen.Model.HasMissing));
    }

    [AvaloniaFact]
    public async Task 한_자료만_받지_못하면_나머지를_마저_받아_견주고_까닭을_적는다()
    {
        var screen = await OpenScreen(Failing(400, "OPENAPI00009", "hexamatrix:a"));
        await screen.Show("a", "b");
        await screen.Pick("b", missing: 8);
        await screen.Model.FetchCommand.ExecuteAsync(null);
        Assert.Equal(All, screen.Calls);
        Assert.Equal("다 받지 못했습니다. 데이터가 아직 준비되지 않았습니다. 잠시 뒤 다시 시도해 주세요.", screen.Model.Failure);
        Assert.Equal(("-", "9"), (screen.Row("스킬 코어").Left, screen.Row("스킬 코어").Right));
        Assert.Equal("비교하기 · 호출 1건", screen.Model.FetchText);
        // 다른 상대를 고르면 지난 일이다.
        await Save(screen, "c");
        await screen.Show("a", "b", "c");
        await screen.Pick("c", missing: 1);
        await Until(() => screen.Model.Failure is null);
        Assert.False(screen.Model.HasResult);
    }

    [AvaloniaFact]
    public async Task 점검_중이면_거기서_멈춘다()
    {
        var screen = await OpenScreen(Failing(400, "OPENAPI00010", "stat:a"));
        await screen.Show("a", "b");
        await screen.Pick("b", missing: 8);
        await screen.Model.FetchCommand.ExecuteAsync(null);
        Assert.Equal(("basic:a stat:a", "다 받지 못했습니다. 넥슨 점검 중입니다.", false), (screen.Calls, screen.Model.Failure, screen.Model.HasResult));
        Assert.Equal("비교하기 · 호출 7건", screen.Model.FetchText);
        Assert.True(screen.Model.FetchCommand.CanExecute(null));
    }

    [AvaloniaFact]
    public async Task 받는_사이_다른_캐릭터를_고르면_그_화면을_건드리지_않는다()
    {
        using var gate = new ManualResetEventSlim();
        var screen = await OpenScreen(address =>
        {
            if (Call(address) == "basic:a") Assert.True(gate.Wait(Limit, Cancellation));
            return Answer(address);
        });
        await screen.Show("a", "b", "c");
        await screen.Pick("b", missing: 8);
        var fetching = screen.Model.FetchCommand.ExecuteAsync(null);
        Assert.Equal(("받는 중", false), (screen.Model.FetchText, screen.Model.FetchCommand.CanExecute(null)));
        screen.Model.RightChoice = screen.Model.Choices.Single(choice => choice.Ocid == "c");
        gate.Set();
        await fetching;
        Assert.Equal(All, screen.Calls);
        Assert.Equal((4, false, null), (screen.Model.MissingCount, screen.Model.HasResult, screen.Model.Failure));
    }

    [AvaloniaFact]
    public async Task 키가_없으면_까닭을_적고_받아_둔_것은_견준다()
    {
        var screen = await OpenScreen(key: null);
        await Save(screen, "a");
        await Save(screen, "c");
        await screen.Show("a", "b", "c");
        await screen.Pick("b", missing: 4);
        Assert.Equal(("설정에서 API 키를 넣으면 받을 수 있습니다.", false), (screen.Model.KeyHint, screen.Model.FetchCommand.CanExecute(null)));
        await screen.Pick("c", missing: 0);
        Assert.Null(screen.Model.KeyHint);
    }

    /// <summary>닉네임으로 찾은 캐릭터를 우리 서버로 받는다.</summary>
    [AvaloniaFact]
    public async Task 키_없이_보는_중에도_견준다()
    {
        var (nexon, lookup) = (Server.Fixtures(), LookupServer.Fixtures());
        var app = new TestApp(Open(), new MemoryKeyStore(), nexon, lookup: lookup);
        await app.Main.OpenAsync();
        foreach (var name in new[] { "가람", "나래" })
        {
            app.Main.NewName = name;
            await app.Main.AddCommand.ExecuteAsync(null);
            await Until(() => app.Main.Detail is MapleDock.App.Characters.CharacterModel { IsRefreshing: false, Equipment: not null });
        }
        app.Main.Selected = app.PageRow(MapleDock.App.Characters.Destination.Compare);
        var model = Assert.IsType<CompareModel>(app.Main.Detail);
        Assert.StartsWith("나래", model.LeftChoice!.Label);
        model.RightChoice = model.Choices.Single(choice => choice.Label.StartsWith("가람", StringComparison.Ordinal));
        await Until(() => model.HasMissing);
        Assert.Equal(("비교하기 · 호출 2건", null), (model.FetchText, model.KeyHint));
        await model.FetchCommand.ExecuteAsync(null);
        Assert.Equal((true, null), (model.HasResult, model.Failure));
        Assert.Equal(2, lookup.Requests.Count(request => request.Address.Resource() == "hexamatrix"));
        Assert.Empty(nexon.Requests);
    }

    [AvaloniaFact]
    public async Task 견줄_캐릭터가_모자라면_어떻게_더하는지_적는다()
    {
        var screen = await OpenScreen();
        await screen.Show("a");
        Assert.Equal(new Guide("캐릭터가 하나뿐입니다", CharacterComparison.NeedsTwo), screen.Model.EmptyGuide);
        await screen.Show("a", "b");
        Assert.Null(screen.Model.EmptyGuide);
    }

    [AvaloniaTheory]
    [InlineData(960), InlineData(400)]
    public async Task 높은_쪽은_굵게_보이고_그렇다고_읽으며_좁아도_잘리지_않는다(double width)
    {
        var screen = await OpenScreen();
        await Save(screen, "a");
        await Save(screen, "b");
        await screen.Show("a", "b");
        var window = new Window { Width = width, Height = 1600, Content = new CompareView { DataContext = screen.Model } };
        window.Show();
        await screen.Pick("b", missing: 0);
        Dispatcher.UIThread.RunJobs();
        var texts = window.GetVisualDescendants().OfType<TextBlock>().Where(text => text.IsEffectivelyVisible).ToList();
        var (higher, lower) = (texts.Single(text => text.Text == "1억"), texts.Single(text => text.Text == "5000만"));
        Assert.Equal((FontWeight.Bold, "1억 (더 높음)"), (higher.FontWeight, Name(higher)));
        Assert.Equal((FontWeight.Normal, "5000만"), (lower.FontWeight, Name(lower)));
        Assert.All(texts, text => Assert.InRange(text.TranslatePoint(new(text.Bounds.Width, 0), window)!.Value.X, 0, width - 16));
        Assert.Equal(["왼쪽 캐릭터", "오른쪽 캐릭터"], window.GetVisualDescendants().OfType<ComboBox>().Select(AutomationProperties.GetName));
        window.Close();

        static string? Name(Control control) => ControlAutomationPeer.CreatePeerForElement(control).GetName();
    }
}
