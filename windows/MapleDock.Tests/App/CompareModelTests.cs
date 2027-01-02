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

    /// <param name="age">받은 지 얼마나 됐는지. 오래전에 받은 것도 받은 것이다.</param>
    private static async Task Save(Screen screen, string ocid, bool hasHexa = true, TimeSpan? age = null)
    {
        foreach (var save in new Func<Task>[]
        {
            () => Put(CharacterResource.Basic, "basic"), () => Put(CharacterResource.Stat, "stat"), () => Put(CharacterResource.ItemEquipment, "item-equipment"),
            () => hasHexa ? Put(CharacterResource.HexaMatrix, "hexamatrix") : Task.CompletedTask,
        }) await save();

        Task Put<T>(CharacterResource<T> resource, string name) =>
            screen.Store.SaveLatestAsync(Stub.Utf8(Answer(new Uri($"https://nexon.test/v1/character/{name}?ocid={ocid}")).Item2), resource, ocid, DateTimeOffset.UtcNow - (age ?? TimeSpan.FromDays(3)));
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
    public async Task 받은_지_오래된_것은_누르면_새로_받는다()
    {
        var screen = await OpenScreen();
        await Save(screen, "a");
        await Save(screen, "b", age: TimeSpan.FromMinutes(1));
        await screen.Show("a", "b");
        await screen.Pick("b", missing: 0);
        Assert.Equal(("새로고침 · 호출 4건", true, ""), (screen.Model.FetchText, screen.Model.FetchCommand.CanExecute(null), screen.Calls));
        await screen.Model.FetchCommand.ExecuteAsync(null);
        Assert.Equal((OnlyA, false, false, true), (screen.Calls, screen.Model.FetchCommand.CanExecute(null), screen.Model.HasDue, screen.Model.HasResult));
    }

    private const string OnlyA = "basic:a stat:a item-equipment:a hexamatrix:a";

    private async Task<Screen> OpenSaved(TimeSpan left, TimeSpan right, Func<Uri, (int, string)>? answer = null)
    {
        var screen = await OpenScreen(answer);
        await Save(screen, "a", age: left);
        await Save(screen, "b", age: right);
        await screen.Show("a", "b", "c");
        await screen.Pick("b", missing: 0);
        return screen;
    }

    [AvaloniaFact]
    public async Task 켜_둔_채_15분이_지나면_버튼이_생기고_부르지는_않는다()
    {
        var screen = await OpenSaved(TimeSpan.Zero, TimeSpan.Zero);
        Assert.False(screen.Model.HasDue);
        screen.Model.Recount(DateTimeOffset.UtcNow.AddMinutes(14));
        Assert.False(screen.Model.HasDue);
        screen.Model.Recount(DateTimeOffset.UtcNow.AddMinutes(16));
        Assert.Equal(("새로고침 · 호출 8건", ""), (screen.Model.FetchText, screen.Calls));
        await screen.Model.FetchCommand.ExecuteAsync(null);
        Assert.Equal((All, false), (screen.Calls, screen.Model.HasDue));
    }

    [AvaloniaFact]
    public async Task 하나를_새로_받지_못하면_먼저_있던_값이_남고_그것만_다시_부른다()
    {
        var screen = await OpenSaved(TimeSpan.FromHours(1), TimeSpan.Zero, Failing(400, "OPENAPI00009", "stat:a"));
        await screen.Model.FetchCommand.ExecuteAsync(null);
        Assert.Equal((OnlyA, "새로고침 · 호출 1건", "1억"), (screen.Calls, screen.Model.FetchText, screen.Row("전투력").Left));
        Assert.StartsWith("다 받지 못했습니다. 데이터가", screen.Model.Failure);
        // 다른 화면에서 받고 돌아오면 지난 일이다.
        await screen.Store.SaveLatestAsync(Stub.Utf8(Answer(new Uri("https://nexon.test/v1/character/stat?ocid=b")).Item2), CharacterResource.Stat, "a", DateTimeOffset.UtcNow);
        await screen.Show("a", "b", "c");
        Assert.Equal((false, null, "5000만"), (screen.Model.HasDue, screen.Model.Failure, screen.Row("전투력").Left));
    }

    [AvaloniaFact]
    public async Task 센_뒤에_다른_곳에서_받은_것은_또_부르지_않는다()
    {
        var screen = await OpenSaved(TimeSpan.FromHours(1), TimeSpan.Zero);
        await Save(screen, "a", age: TimeSpan.Zero);
        Assert.Equal("새로고침 · 호출 4건", screen.Model.FetchText);
        await screen.Model.FetchCommand.ExecuteAsync(null);
        Assert.Equal(("", false), (screen.Calls, screen.Model.HasDue));
    }

    [AvaloniaFact]
    public async Task 새로_받는_사이_다른_캐릭터를_골라도_누를_때의_것을_받고_그_화면은_그대로다()
    {
        using var gate = new ManualResetEventSlim();
        var screen = await OpenSaved(TimeSpan.FromHours(1), TimeSpan.Zero, address =>
        {
            if (Call(address) == "basic:a") Assert.True(gate.Wait(Limit, Cancellation));
            return Answer(address);
        });
        var fetching = screen.Model.FetchCommand.ExecuteAsync(null);
        // 보던 것은 받는 동안에도 남는다.
        Assert.Equal(("받는 중", true), (screen.Model.FetchText, screen.Model.HasResult));
        screen.Model.RightChoice = screen.Model.Choices.Single(choice => choice.Ocid == "c");
        gate.Set();
        await fetching;
        Assert.Equal((OnlyA, "비교하기 · 호출 4건", false, null), (screen.Calls, screen.Model.FetchText, screen.Model.HasResult, screen.Model.Failure));
        await screen.Pick("b", missing: 0);
        Assert.False(screen.Model.HasDue);
    }

    /// <summary>한 자료를 끝내 받지 못하는 캐릭터도 나머지는 새로 받을 수 있어야 한다.</summary>
    [AvaloniaFact]
    public async Task 빠진_것이_남아도_견준_뒤에는_오래된_것을_함께_센다()
    {
        var screen = await OpenScreen(Failing(400, "OPENAPI00009", "hexamatrix:b"));
        await Save(screen, "a");
        await Save(screen, "b", hasHexa: false, age: TimeSpan.Zero);
        await screen.Show("a", "b");
        await screen.Pick("b", missing: 1);
        Assert.Equal("비교하기 · 호출 1건", screen.Model.FetchText);
        await screen.Model.FetchCommand.ExecuteAsync(null);
        Assert.Equal(("hexamatrix:b", "비교하기 · 호출 5건"), (screen.Calls, screen.Model.FetchText));
    }

    [AvaloniaFact]
    public async Task 기본_정보를_받지_못해_견줄_수_없으면_오래된_것은_세지_않는다()
    {
        var screen = await OpenScreen(Failing(400, "OPENAPI00009", "basic:b"));
        await Save(screen, "a");
        await screen.Show("a", "b");
        await screen.Pick("b", missing: 4);
        await screen.Model.FetchCommand.ExecuteAsync(null);
        Assert.Equal((false, "비교하기 · 호출 1건"), (screen.Model.HasResult, screen.Model.FetchText));
    }

    [AvaloniaFact]
    public async Task 조회한_날이_다르면_알린다()
    {
        var screen = await OpenSaved(TimeSpan.FromDays(3), TimeSpan.Zero);
        var window = new Window { Width = 800, Height = 600, Content = new CompareView { DataContext = screen.Model } };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        Assert.Contains(CharacterComparison.OtherDays, Texts(window).Select(text => text.Text));
        Assert.DoesNotContain("primary", window.GetVisualDescendants().OfType<Button>().Single(button => button.Name == "FetchButton").Classes);
        await screen.Model.FetchCommand.ExecuteAsync(null);
        Dispatcher.UIThread.RunJobs();
        Assert.DoesNotContain(CharacterComparison.OtherDays, Texts(window).Select(text => text.Text));
        window.Close();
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
        // 오래됐어도 부를 수 없으면 버튼을 보이지 않는다.
        Assert.Equal((null, false), (screen.Model.KeyHint, screen.Model.HasDue));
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

        // 우리 서버는 받은 것을 10분 둔다.
        model.Recount(DateTimeOffset.UtcNow.AddMinutes(9));
        Assert.False(app.Main.RefreshShown());
        model.Recount(DateTimeOffset.UtcNow.AddMinutes(11));
        Assert.Equal("새로고침 · 호출 8건", model.FetchText);
        var calls = lookup.Requests.Count;
        Assert.True(app.Main.RefreshShown());
        await Until(() => !model.HasDue);
        Assert.Equal((calls + 8, 0), (lookup.Requests.Count, nexon.Requests.Count));
    }

    [AvaloniaFact]
    public async Task 견줄_캐릭터가_모자라면_어떻게_더하는지_적는다()
    {
        var screen = await OpenScreen();
        await screen.Show("a");
        Assert.Equal((null, CharacterComparison.NeedsTwo), (screen.Model.EmptyGuide, screen.Model.PickText));
        await screen.Show("a", "b");
        Assert.Equal((null, CharacterComparison.Empty), (screen.Model.EmptyGuide, screen.Model.PickText));
    }

    [AvaloniaFact]
    public async Task 레벨이_올라_목록이_바뀌어도_고른_캐릭터가_칸에_남는다()
    {
        var screen = await OpenScreen();
        await screen.Show("a", "b");
        var window = new Window { Width = 800, Height = 600, Content = new CompareView { DataContext = screen.Model } };
        window.Show();
        await screen.Pick("b", missing: 8);
        await screen.Model.ShowAsync([Character("a") with { Level = 286 }, Character("b") with { Level = 287 }], "a");
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(screen.Model.Choices, window.GetVisualDescendants().OfType<ComboBox>().Select(box => box.SelectedItem));
        window.Close();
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
    }

    private static (int, string) GearAnswer(Uri address) => (address.Resource(), address.Query("ocid")) switch
    {
        ("item-equipment", "a") => (200, $$"""{"item_equipment":[{{Item("무기", "이름이 아주 길어 한 줄에 다 들어가지 않는 시험 지팡이", 22, "레전드리")}},{{Item("모자", "시험 모자", 17, "유니크")}},{{Item("장갑", "시험 장갑", 22, "유니크")}}]}"""),
        ("item-equipment", _) => (200, $$"""{"item_equipment":[{{Item("무기", "다른 지팡이", 21, "레전드리")}},{{Item("모자", "다른 모자", 22, "유니크")}}]}"""),
        _ => Answer(address),
    };

    private static string Item(string slot, string name, int star, string grade) =>
        $$"""{"item_equipment_slot":"{{slot}}","item_name":"{{name}}","starforce":"{{star}}","potential_option_grade":"{{grade}}"}""";

    private async Task<(Screen, Window)> OpenGear(Func<Uri, (int, string)> answer, double width = 960)
    {
        var screen = await OpenScreen(answer);
        await screen.Show("a", "b");
        var window = new Window { Width = width, Height = 2400, Content = new CompareView { DataContext = screen.Model } };
        window.Show();
        await screen.Pick("b", missing: 8);
        await screen.Model.FetchCommand.ExecuteAsync(null);
        Dispatcher.UIThread.RunJobs();
        return (screen, window);
    }

    private static List<TextBlock> Texts(Visual within) => [.. within.GetVisualDescendants().OfType<TextBlock>().Where(text => text.IsEffectivelyVisible)];

    [AvaloniaTheory]
    [InlineData(960), InlineData(400), InlineData(320)]
    public async Task 부위별_장비는_맨_아래에서_위의_표와_줄이_맞고_좁아도_이름이_다_보인다(double width)
    {
        var (_, window) = await OpenGear(GearAnswer, width);
        var texts = Texts(window);
        Assert.Equal(
            [GearComparison.Title, GearComparison.Basis, "시험a", "시험b", "무기", "이름이 아주 길어 한 줄에 다 들어가지 않는 시험 지팡이", "★22 (더 높음)", "잠재 레전드리", "다른 지팡이", "★21", "잠재 레전드리",
                "모자", "시험 모자", "★17", "잠재 유니크", "다른 모자", "★22 (더 높음)", "잠재 유니크", "장갑", "시험 장갑", "★22", "잠재 유니크", GearComparison.Empty],
            texts.Select(Name).SkipWhile(name => name != GearComparison.Title));
        Assert.All(texts, text => Assert.InRange(text.TranslatePoint(new(text.Bounds.Width, 0), window)!.Value.X, 0, width - 16));
        Assert.All(texts, text => Assert.InRange(text.TranslatePoint(default, window)!.Value.X, 16, width));
        Assert.All(Texts(window.GetVisualDescendants().OfType<Border>().Single(border => border.Name == "Gear")), text => Assert.Equal(TextTrimming.None, text.TextTrimming));

        var (power, weapon, star) = (Text("1억"), Text("이름이 아주 길어 한 줄에 다 들어가지 않는 시험 지팡이"), Text("★21"));
        Assert.Equal((Right(power), Left(Text("5000만"))), (Right(weapon), Left(Text("다른 지팡이"))));
        Assert.Equal(Left(Text("5000만")), Left(star));
        Assert.Equal(Right(power), Right(Text("★17").FindAncestorOfType<WrapPanel>()!));
        Assert.Equal(power.FontWeight, texts.First(text => text.Text == "★22").FontWeight);
        Assert.Equal(FontWeight.Normal, star.FontWeight);
        Assert.NotEqual(weapon.Foreground, Text(GearComparison.Empty).Foreground);
        window.Close();

        TextBlock Text(string text) => texts.First(item => item.Text == text);
        double Left(Visual item) => item.TranslatePoint(default, window)!.Value.X;
        double Right(Visual item) => item.TranslatePoint(new(item.Bounds.Width, 0), window)!.Value.X;
    }

    [AvaloniaTheory]
    [InlineData(true), InlineData(false)]
    public async Task 낮은_부위는_결론_바로_아래에_적고_결론이_없어도_보인다(bool hasPower)
    {
        string[] summaries = ["시험a 쪽이 낮은 부위 1곳: 모자", "시험b 쪽이 낮은 부위 2곳: 무기, 장갑"];
        var (screen, window) = await OpenGear(address => hasPower || address.Resource() != "stat" ? GearAnswer(address) : (200, "{}"));
        Assert.Equal(hasPower, screen.Model.Headline is not null);
        Assert.Equal(summaries, screen.Model.Gear!.Summaries);
        var texts = Texts(window).Select(text => text.Text).ToList();
        Assert.Equal(summaries, texts.Skip(texts.IndexOf(summaries[0])).Take(2));
        if (hasPower) Assert.Equal(screen.Model.Headline, texts[texts.IndexOf(summaries[0]) - 1]);
        window.Close();
    }

    [AvaloniaFact]
    public async Task 장비를_받지_못하면_부위별_장비를_보이지_않는다()
    {
        var (screen, window) = await OpenGear(Failing(400, "OPENAPI00009", "item-equipment:b"));
        Assert.Equal((true, null), (screen.Model.HasResult, screen.Model.Gear));
        Assert.DoesNotContain(GearComparison.Title, Texts(window).Select(text => text.Text));
        // 빈 채로 보이면 결론 아래의 간격이 두 번 든다.
        Assert.False(window.GetVisualDescendants().OfType<ItemsControl>().Single(list => list.Name == "Summaries").IsVisible);
        window.Close();
    }

    private static string? Name(Control control) => ControlAutomationPeer.CreatePeerForElement(control).GetName();
}
