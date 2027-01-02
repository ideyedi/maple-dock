using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using MapleDock.App.Dummy;
using MapleDock.App.Potions;
using MapleDock.App.Settings;
using MapleDock.App.Shared;
using MapleDock.Core.Bosses;
using MapleDock.Core.Models;
using MapleDock.Core.OpenApi;
using MapleDock.Core.Storage;

namespace MapleDock.Tests.App;

public class DummyModelTests : StoreTests
{
    private const string Missing = "설정에서 API 키를 넣으면 스탯을 받을 수 있습니다.";
    private const string Unreadable = "저장된 키를 읽지 못했습니다. 설정에서 키를 다시 저장해 보세요.";
    private const string Down = "넥슨 점검 중입니다.";

    private static readonly GameDate Today = GameDate.Containing(DateTimeOffset.UtcNow);
    private static readonly DummyState Then = new(10_000_000, 90, new DamageStats(5_000, 400, 100, new GearAttackPercent(95, false)));
    private static readonly SavedDummy Saved = new(new DummyEntry("12조", "2분"), Stub.Day("2026-12-01"), Then);
    private static readonly string SavedText = $"{DummyDamageModel.DayText(Saved.Date, Today)}에 측정한 기록이 저장되어 있습니다.";
    private static readonly SavedCharacter[] Characters = [Character("a"), Character("b", CharacterOrigin.Manual), Character("c", isHidden: true)];

    private static SavedCharacter Character(string ocid, CharacterOrigin origin = CharacterOrigin.Account, bool isHidden = false) =>
        new(ocid, $"시험{ocid}", "스카니아", "비숍", 285, origin, isHidden);

    /// <summary>가짜 서버와 진짜 저장소에 이은 화면.</summary>
    private sealed class Screen
    {
        private readonly StubTransport server;

        public Screen(SnapshotStore store, Func<Uri, (int, string)>? answer = null, string? key = "dummy")
        {
            Store = store;
            server = new StubTransport(answer ?? Server.Answer);
            Keys = new MemoryKeyStore(key);
            Access = new ApiAccess(Keys, new MemoryUsageStore(), Settings, (key, limiter) => new OpenApiClient(key, limiter, server) { RetryWaits = [TimeSpan.Zero, TimeSpan.Zero] });
            Access.Apply(new CallLimits(1000, 1000));
            Model = new DummyModel(Access, store, Settings) { Changed = Changed.Add, OpenOverview = Opened.Add };
        }

        public AppSettings Settings { get; } = new();
        public MemoryKeyStore Keys { get; }
        public ApiAccess Access { get; }
        public SnapshotStore Store { get; }
        public DummyModel Model { get; }
        public List<string> Changed { get; } = [];
        public List<string> Opened { get; } = [];

        /// <summary>넥슨을 부른 차례. 다시 부른 것은 하나로 본다.</summary>
        public string Calls => string.Join(" ", server.Requests.Select(request => $"{request.Address.Resource()}:{request.Address.Query("ocid")}").Distinct());

        public Task Show(string? active = "a") => Model.ShowAsync(Characters, active);

        public async Task Pick(string ocid)
        {
            Model.SelectedChoice = Model.Choices.Single(choice => choice.Ocid == ocid);
            await Until(() => Model.SelectedChoice?.Ocid == ocid && Model.SaveCommand.CanExecute(null));
        }

        public void Type(string damage, string time = "2분") => (Model.Damage, Model.Time) = (damage, time);

        public Task Save(string damage = "12조", string time = "2분")
        {
            Type(damage, time);
            return Model.SaveCommand.ExecuteAsync(null);
        }
    }

    private async Task<Screen> OpenScreen(Func<Uri, (int, string)>? answer = null, string? key = "dummy")
    {
        var screen = new Screen(Open(), answer, key);
        await screen.Access.LoadAsync();
        return screen;
    }

    /// <param name="ago">받은 지 몇 분 지났는지.</param>
    private static async Task Receive(Screen screen, string ocid = "a", int? stat = 0, int? gear = 0)
    {
        if (stat is { } ago) await screen.Store.SaveLatestAsync(Stub.Fixture("stat"), CharacterResource.Stat, ocid, DateTimeOffset.UtcNow.AddMinutes(-ago));
        if (gear is { } gearAgo) await screen.Store.SaveLatestAsync(Stub.Fixture("item-equipment"), CharacterResource.ItemEquipment, ocid, DateTimeOffset.UtcNow.AddMinutes(-gearAgo));
    }

    private static Func<Uri, (int, string)> Failing(params string[] resources) =>
        address => resources.Contains(address.Resource()) ? (400, Stub.Error("OPENAPI00010")) : Server.Answer(address);

    [AvaloniaFact]
    public async Task 열고_고르고_적고_물약을_켜는_동안에는_부르지_않는다()
    {
        var screen = await OpenScreen();
        await Receive(screen, stat: 6000, gear: 6000);
        await screen.Show();
        screen.Type("12조");
        screen.Model.Picker.PickNoneCommand.Execute(null);
        screen.Model.Picker.PickCheapCommand.Execute(null);
        // 오래전에 받은 것도 보는 데에는 그대로 쓴다.
        Assert.NotNull(screen.Model.TotalText);
        Assert.Null(screen.Model.Picker.ReceiveText);
        await screen.Pick("b");
        await screen.Show();
        Assert.Equal("", screen.Calls);
    }

    [AvaloniaTheory]
    [InlineData(null, null, "stat:a item-equipment:a")]
    [InlineData(5, null, "item-equipment:a")]
    [InlineData(null, 5, "stat:a")]
    [InlineData(5, 5, "")]
    // 받은 지 15분이 지난 것은 다시 받는다. 앞선 시계로 받아 앞날로 남은 것도 같다.
    [InlineData(20, 20, "stat:a item-equipment:a")]
    [InlineData(20, 5, "stat:a")]
    [InlineData(5, 20, "item-equipment:a")]
    [InlineData(-20, 5, "stat:a")]
    public async Task 새로_잰_값을_저장할_때_없거나_오래된_것만_부른다(int? stat, int? gear, string calls)
    {
        var screen = await OpenScreen();
        await Receive(screen, stat: stat, gear: gear);
        await screen.Show();
        await screen.Save();
        Assert.Equal(calls, screen.Calls);
        Assert.Equal("저장했습니다.", screen.Model.Status);
        var saved = await screen.Store.DummyAsync("a");
        Assert.Equal((new DummyEntry("12조", "2분"), Today), (saved!.Entry, saved.Date));
        Assert.Equal(12_345_678, saved.State!.Power);
        Assert.NotNull(saved.State.Damage!.AttackPercent);
        Assert.Equal(["a"], screen.Changed);
    }

    [AvaloniaFact]
    public async Task 같은_글자로_다시_저장하면_측정한_날과_스탯을_두고_오래됐어도_부르지_않는다()
    {
        var screen = await OpenScreen();
        await Receive(screen, stat: 6000, gear: 6000);
        await screen.Store.SaveDummyAsync("a", Saved);
        await screen.Show();
        await screen.Save(" 12조 ", "2분");
        Assert.Equal(Saved, await screen.Store.DummyAsync("a"));
        Assert.Equal("", screen.Calls);

        // 글자가 달라지면 새로 잰 것이다.
        await screen.Save("13조");
        Assert.Equal("stat:a item-equipment:a", screen.Calls);
        Assert.Equal((Today, 12_345_678L), ((await screen.Store.DummyAsync("a"))!.Date, (await screen.Store.DummyAsync("a"))!.State!.Power!.Value));
    }

    [AvaloniaFact]
    public async Task 저장한_스탯에_공격력_퍼센트만_없으면_그것만_채운다()
    {
        var screen = await OpenScreen();
        await screen.Store.SaveDummyAsync("a", Saved with { State = Then with { Damage = Then.Damage! with { AttackPercent = null } } });
        await Receive(screen, gear: 6000);
        await screen.Show();
        await screen.Save();
        Assert.Equal("", screen.Calls);
        var saved = (await screen.Store.DummyAsync("a"))!;
        Assert.Equal((Saved.Date, Then.Power), (saved.Date, saved.State!.Power));
        Assert.NotNull(saved.State.Damage!.AttackPercent);
    }

    [AvaloniaFact]
    public async Task 저장한_스탯이_없으면_같은_글자라도_지금_잰_것으로_본다()
    {
        var screen = await OpenScreen();
        await screen.Store.SaveDummyAsync("a", Saved with { State = null });
        await screen.Show();
        await screen.Save();
        Assert.Equal("stat:a item-equipment:a", screen.Calls);
        Assert.Equal(Today, (await screen.Store.DummyAsync("a"))!.Date);
    }

    [AvaloniaTheory]
    [InlineData(null, "stat", "stat:a", "저장했습니다. 전투력은 함께 저장하지 못했습니다. " + Down)]
    // 오래된 스탯을 잰 때의 것으로 남기지 않는다.
    [InlineData(20, "stat", "stat:a", "저장했습니다. 전투력은 함께 저장하지 못했습니다. " + Down)]
    [InlineData(null, "item-equipment", "stat:a item-equipment:a", "저장했습니다. 장비의 공격력%는 받지 못해 가정한 값으로 계산했습니다. " + Down)]
    // 화면의 숫자는 전에 받은 장비로 셈한 것이라 가정했다고 적지 않는다.
    [InlineData(20, "item-equipment", "stat:a item-equipment:a", "저장했습니다. 장비를 새로 받지 못해 전에 받은 공격력%로 계산했습니다. " + Down)]
    public async Task 받지_못해도_저장하고_까닭을_붙인다(int? ago, string failing, string calls, string status)
    {
        var screen = await OpenScreen(Failing(failing));
        await Receive(screen, stat: ago, gear: ago);
        await screen.Show();
        await screen.Save();
        Assert.Equal((calls, status), (screen.Calls, screen.Model.Status));
        var saved = (await screen.Store.DummyAsync("a"))!;
        Assert.Equal(failing == "stat" ? null : 12_345_678L, saved.State?.Power);
        Assert.Null(saved.State?.Damage?.AttackPercent);
        Assert.Equal(failing == "item-equipment" && ago is null, screen.Model.BasisText == "공격력% 80%로 가정");
        Assert.Null(screen.Model.Failure);
    }

    /// <summary>오른쪽이 받은 것으로 다시 셈하므로, 받지 못했다는 말이 남으면 서로 어긋난다. 기록에 없는 전투력은 받아도 없다.</summary>
    [AvaloniaTheory]
    [InlineData("stat", true, "저장했습니다. 전투력은 함께 저장하지 못했습니다."), InlineData("stat", false, "저장했습니다. 전투력은 함께 저장하지 못했습니다.")]
    [InlineData("item-equipment", true, "저장했습니다."), InlineData("item-equipment", false, "저장했습니다.")]
    public async Task 저장한_뒤에_여기나_다른_화면에서_받으면_받지_못한_까닭을_지운다(string failing, bool isHere, string status)
    {
        var isDown = true;
        var screen = await OpenScreen(address => isDown && address.Resource() == failing ? (400, Stub.Error("OPENAPI00010")) : Server.Answer(address));
        await screen.Show();
        await screen.Save();
        await screen.Show();
        Assert.EndsWith(Down, screen.Model.Status);
        isDown = false;
        if (isHere) await screen.Model.ReceiveCommand.ExecuteAsync(null);
        else
        {
            await Receive(screen);
            await screen.Show();
        }
        Assert.Equal((status, null), (screen.Model.Status, screen.Model.Picker.ReceiveText));
    }

    /// <summary>장비가 아직 없어도 오른쪽은 받은 스탯으로 숫자를 보인다. 스탯을 받지 못했다는 까닭이 남으면 어긋난다.</summary>
    [AvaloniaTheory]
    [InlineData(true), InlineData(false)]
    public async Task 받지_못한_스탯만_받아도_까닭을_지운다(bool isHere)
    {
        string[] failing = ["stat"];
        var screen = await OpenScreen(address => Failing(failing)(address));
        await screen.Show();
        await screen.Save();
        Assert.EndsWith(Down, screen.Model.Status);
        failing = ["item-equipment"];
        if (isHere) await screen.Model.ReceiveCommand.ExecuteAsync(null);
        else
        {
            await Receive(screen, gear: null);
            await screen.Show();
        }
        Assert.Equal(("저장했습니다. 전투력은 함께 저장하지 못했습니다.", "장비 받기 · 호출 1건"), (screen.Model.Status, screen.Model.Picker.ReceiveText));
        Assert.Equal(isHere ? "장비를 받지 못했습니다. " + Down : null, screen.Model.Failure);
    }

    [AvaloniaFact]
    public async Task 전에_받은_장비로_셈했으면_다시_열어도_까닭이_남는다()
    {
        var screen = await OpenScreen(Failing("item-equipment"));
        await Receive(screen, stat: 20, gear: 20);
        await screen.Show();
        await screen.Save();
        await screen.Show();
        Assert.Equal("저장했습니다. 장비를 새로 받지 못해 전에 받은 공격력%로 계산했습니다. " + Down, screen.Model.Status);
    }

    [AvaloniaFact]
    public async Task 지난해에_측정한_기록에는_해를_적는다()
    {
        var screen = await OpenScreen();
        await screen.Store.SaveDummyAsync("a", Saved with { Date = Stub.Day("2025-12-28") });
        await screen.Show();
        Assert.Equal("2025년 12월 28일에 측정한 기록이 저장되어 있습니다.", screen.Model.Status);
    }

    [AvaloniaTheory]
    [InlineData("", "", "총 피해량과 측정 시간을 적어 주세요.", null)]
    [InlineData("12조", " ", "총 피해량과 측정 시간을 적어 주세요.", null)]
    [InlineData("많이", "2분", "적은 것을 확인해 주세요.", DummyDamageModel.TotalHelp)]
    [InlineData("많이", "잠깐", "적은 것을 확인해 주세요.", DummyDamageModel.TotalHelp + "\n" + DummyDamageModel.TimeHelp)]
    [InlineData("12345", "2분", "적은 것을 확인해 주세요.", DummyDamageModel.TooSmall)]
    public async Task 읽지_못하면_부르지도_저장하지도_않는다(string damage, string time, string status, string? problem)
    {
        var screen = await OpenScreen();
        await screen.Show();
        await screen.Save(damage, time);
        Assert.Equal((status, problem), (screen.Model.Status, screen.Model.ProblemText));
        Assert.Equal("", screen.Calls);
        Assert.Null(await screen.Store.DummyAsync("a"));
        Assert.Empty(screen.Changed);
        Assert.True(screen.Model.SaveCommand.CanExecute(null));
    }

    /// <summary>압축이 깨진 것, 빈 값으로 풀리는 것, JSON 이 틀린 것.</summary>
    [AvaloniaTheory]
    [InlineData("FFFF"), InlineData("00FF"), InlineData("AB0200")]
    public async Task 저장한_장비만_깨졌으면_장비만_다시_받는다(string body)
    {
        var screen = await OpenScreen();
        await Receive(screen);
        using (var database = new SqliteDatabase(File)) database.Execute($"UPDATE latest SET body = x'{body}' WHERE resource = $resource", ("$resource", CharacterResource.ItemEquipment.Name));
        await screen.Show();
        Assert.Equal("장비 받기 · 호출 1건", screen.Model.Picker.ReceiveText);
        await screen.Save();
        Assert.Equal("item-equipment:a", screen.Calls);
        Assert.NotNull((await screen.Store.DummyAsync("a"))!.State!.Damage!.AttackPercent);
    }

    [AvaloniaFact]
    public async Task 받기는_없는_것만_부르고_저장하지_않는다()
    {
        var screen = await OpenScreen();
        await screen.Show();
        Assert.Equal(("스탯 받기 · 호출 2건", null), (screen.Model.Picker.ReceiveText, screen.Model.TotalText));
        await screen.Model.ReceiveCommand.ExecuteAsync(null);
        Assert.Equal("stat:a item-equipment:a", screen.Calls);
        Assert.Null(screen.Model.Picker.ReceiveText);
        Assert.StartsWith("장비에서 읽은 ", screen.Model.Picker.Basis);
        Assert.NotNull(screen.Model.TotalText);
        Assert.Null(await screen.Store.DummyAsync("a"));
        Assert.Empty(screen.Changed);
    }

    [AvaloniaFact]
    public async Task 받지_못한_까닭은_그것을_받거나_캐릭터나_키가_바뀔_때까지_남는다()
    {
        var isDown = true;
        var screen = await OpenScreen(address => isDown && address.Resource() is "stat" or "item-equipment" ? (400, Stub.Error("OPENAPI00010")) : Server.Answer(address));
        const string failure = "스탯을 받지 못했습니다. " + Down;
        await screen.Show();
        await screen.Model.ReceiveCommand.ExecuteAsync(null);
        Assert.Equal((failure, "stat:a"), (screen.Model.Failure, screen.Calls));
        await screen.Show();
        Assert.Equal(failure, screen.Model.Failure);
        await screen.Pick("b");
        Assert.Null(screen.Model.Failure);

        await screen.Model.ReceiveCommand.ExecuteAsync(null);
        Assert.Equal(failure, screen.Model.Failure);
        await Receive(screen, "b", gear: null);
        await screen.Show();
        Assert.Null(screen.Model.Failure);

        await screen.Model.ReceiveCommand.ExecuteAsync(null);
        Assert.Equal("장비를 받지 못했습니다. " + Down, screen.Model.Failure);
        await screen.Access.SaveAsync(ApiKey.Parse("dummy-other")!);
        Assert.Null(screen.Model.Failure);
        isDown = false;
        await screen.Model.ReceiveCommand.ExecuteAsync(null);
        Assert.Equal((null, null), (screen.Model.Failure, screen.Model.Picker.ReceiveText));
    }

    [AvaloniaTheory]
    [InlineData(KeyState.Missing, Missing), InlineData(KeyState.Unavailable, Unreadable), InlineData(KeyState.Loading, null)]
    public async Task 키를_쓸_수_없으면_미리_까닭을_적고_적은_것은_저장한다(KeyState state, string? reason)
    {
        var screen = new Screen(Open(), key: state == KeyState.Missing ? null : "dummy");
        screen.Keys.IsBroken = state == KeyState.Unavailable;
        if (state != KeyState.Loading) await screen.Access.LoadAsync();
        Assert.Equal(state, screen.Access.KeyState);
        await screen.Show();
        screen.Type("12조");
        Assert.Equal((reason, "스탯 받기 · 호출 2건"), (screen.Model.Picker.Hint, screen.Model.Picker.ReceiveText));
        Assert.False(screen.Model.ReceiveCommand.CanExecute(null));
        Assert.Equal(DummyDoping.NoState, screen.Model.DopingText);
        await screen.Save();
        Assert.Equal(string.Join(' ', new[] { "저장했습니다. 전투력은 함께 저장하지 못했습니다.", reason }.OfType<string>()), screen.Model.Status);
        Assert.Equal("12조", (await screen.Store.DummyAsync("a"))!.Entry.Damage);

        // 켠 물약이 없으면 도핑 줄도 없다.
        screen.Model.Picker.PickNoneCommand.Execute(null);
        Assert.Null(screen.Model.DopingText);
        screen.Model.Picker.PickCheapCommand.Execute(null);

        await Receive(screen, gear: null);
        await screen.Show();
        Assert.Equal((reason?.Replace("스탯을", "장비를"), "장비 받기 · 호출 1건"), (screen.Model.Picker.Hint, screen.Model.Picker.ReceiveText));

        screen.Keys.IsBroken = false;
        await screen.Access.SaveAsync(ApiKey.Parse("dummy-new")!);
        Assert.Null(screen.Model.Picker.Hint);
        Assert.True(screen.Model.ReceiveCommand.CanExecute(null));
    }

    /// <summary>오래된 전투력을 잰 때의 것으로 남기지 않는다. 화면의 도핑은 받아 둔 스탯으로 셈해 보인다.</summary>
    [AvaloniaFact]
    public async Task 키가_없으면_오래된_스탯은_새로_잰_값과_함께_저장하지_않는다()
    {
        var screen = await OpenScreen(key: null);
        await Receive(screen, stat: 20, gear: 20);
        await screen.Show();
        await screen.Save();
        Assert.Equal("저장했습니다. 전투력은 함께 저장하지 못했습니다. " + Missing, screen.Model.Status);
        Assert.Equal(new SavedDummy(new DummyEntry("12조", "2분"), Today, null), await screen.Store.DummyAsync("a"));
        Assert.StartsWith("도핑 적용 ", screen.Model.DopingText);
    }

    [AvaloniaFact]
    public async Task 받는_사이에_키를_지우면_오류_대신_키가_없다고_적는다()
    {
        using var answer = new ManualResetEventSlim();
        var screen = await OpenScreen(address =>
        {
            answer.Wait(Cancellation);
            return (400, Stub.Error("OPENAPI00010"));
        });
        await screen.Show();
        var saving = screen.Save();
        await Until(() => screen.Calls.Length > 0);
        await screen.Access.DeleteKeyAsync();
        answer.Set();
        await saving;
        Assert.Equal("저장했습니다. 전투력은 함께 저장하지 못했습니다. " + Missing, screen.Model.Status);
    }

    [AvaloniaFact]
    public async Task 키를_지워도_기록과_적던_글자가_남는다()
    {
        var screen = await OpenScreen();
        await screen.Store.SaveDummyAsync("a", Saved);
        await screen.Show();
        screen.Type("13조");
        await screen.Access.DeleteKeyAsync();
        Assert.Equal(("13조", true), (screen.Model.Damage, screen.Model.HasRecord));
        Assert.Equal(Saved, await screen.Store.DummyAsync("a"));
    }

    [AvaloniaFact]
    public async Task 기록을_채우고_고치면_지금_스탯으로_되돌리면_그때_스탯으로_셈한다()
    {
        var screen = await OpenScreen();
        await screen.Store.SaveDummyAsync("a", Saved);
        await Receive(screen);
        await screen.Show();
        Assert.Equal(("12조", "2분", SavedText), (screen.Model.Damage, screen.Model.Time, screen.Model.Status));
        Assert.Equal(("12조 · 2분", "1,000억", "장비에서 읽은 공격력% 95%"), (screen.Model.ReadText, screen.Model.PerSecondText, screen.Model.BasisText));
        var then = screen.Model.DopingText;
        screen.Type("12.0조");
        Assert.Null(screen.Model.Status);
        Assert.True(screen.Model.HasRecord);
        Assert.NotEqual(then, screen.Model.DopingText);
        screen.Type("12조 ");
        Assert.Equal(then, screen.Model.DopingText);
        screen.Type("", "");
        Assert.True(screen.Model.IsBlank);
        Assert.Equal((null, null, null, null), (screen.Model.ReadText, screen.Model.PerSecondText, screen.Model.DopingText, screen.Model.ProblemText));
        // 적은 것이 없어도 물약마다의 숫자와 합계는 나온다.
        Assert.NotNull(screen.Model.TotalText);
    }

    [AvaloniaFact]
    public async Task 지우면_글자를_남기고_같은_글자로_되살리면_그때의_기록이다()
    {
        var screen = await OpenScreen();
        await screen.Store.SaveDummyAsync("a", Saved);
        await screen.Show();
        await screen.Model.RemoveCommand.ExecuteAsync(null);
        Assert.Null(await screen.Store.DummyAsync("a"));
        Assert.Equal(("12조", "기록을 지웠습니다.", false), (screen.Model.Damage, screen.Model.Status, screen.Model.HasRecord));
        // 다시 열어도 적힌 글자가 남는다.
        await screen.Show();
        Assert.Equal("12조", screen.Model.Damage);
        await screen.Save();
        Assert.Equal(Saved, await screen.Store.DummyAsync("a"));
        Assert.Equal("", screen.Calls);
        Assert.Equal(["a", "a"], screen.Changed);
    }

    [AvaloniaFact]
    public async Task 새로_재면_지난번과_견주고_같은_날_고쳐_적어도_지난번은_그대로다()
    {
        var screen = await OpenScreen();
        await Receive(screen);
        await screen.Store.SaveDummyAsync("a", Saved);
        await screen.Show();
        Assert.Null(screen.Model.ChangeText);
        screen.Type("15조");
        // 저장해야 그때의 전투력을 안다.
        Assert.Null(screen.Model.ChangeText);
        await screen.Save("15조");
        var last = $"지난번({DummyDamageModel.DayText(Saved.Date, Today)})";
        Assert.Equal($"{last}보다 +25.0%, 전투력은 +23.5%", screen.Model.ChangeText);
        await screen.Save("18조");
        Assert.Equal($"{last}보다 +50.0%, 전투력은 +23.5%", screen.Model.ChangeText);
        Assert.Equal(Saved, (await screen.Store.DummyAsync("a"))!.Previous);

        // 지우면 함께 지우고, 그대로 되살리면 함께 돌아온다.
        await screen.Model.RemoveCommand.ExecuteAsync(null);
        Assert.Null(screen.Model.ChangeText);
        await screen.Save("18조");
        Assert.Equal($"{last}보다 +50.0%, 전투력은 +23.5%", screen.Model.ChangeText);
        await screen.Model.RemoveCommand.ExecuteAsync(null);
        await screen.Save("19조");
        Assert.Null((await screen.Store.DummyAsync("a"))!.Previous);
        await screen.Store.SaveDummyAsync("b", Saved);
        await screen.Pick("b");
        await screen.Save("12조", "3분");
        Assert.Equal($"{last}과는 측정 시간이 달라 견줄 수 없습니다.", screen.Model.ChangeText);
    }

    [AvaloniaFact]
    public async Task 저장소에_쓰지_못하면_알리고_기록은_그대로다()
    {
        var screen = await OpenScreen();
        await Receive(screen);
        await screen.Store.SaveDummyAsync("a", Saved);
        using (var database = new SqliteDatabase(File))
        {
            database.Execute("CREATE TRIGGER no_insert BEFORE INSERT ON dummy_damage BEGIN SELECT RAISE(ABORT, 'x'); END");
            database.Execute("CREATE TRIGGER no_delete BEFORE DELETE ON dummy_damage BEGIN SELECT RAISE(ABORT, 'x'); END");
        }
        await screen.Show();
        await screen.Save("13조");
        Assert.Equal(("이 기기에 저장하지 못했습니다. 잠시 뒤 다시 눌러 주세요.", "13조"), (screen.Model.Status, screen.Model.Damage));
        await screen.Model.RemoveCommand.ExecuteAsync(null);
        Assert.Equal(("기록을 지우지 못했습니다. 잠시 뒤 다시 눌러 주세요.", true), (screen.Model.Status, screen.Model.HasRecord));
        Assert.Equal(Saved, await screen.Store.DummyAsync("a"));
        Assert.Empty(screen.Changed);
    }

    [AvaloniaFact]
    public async Task 받는_사이에_다른_캐릭터를_고르면_저장은_앞_캐릭터에_하고_화면은_둔다()
    {
        using var answer = new ManualResetEventSlim();
        var screen = await OpenScreen(address =>
        {
            answer.Wait(Cancellation);
            return Server.Answer(address);
        });
        await screen.Store.SaveDummyAsync("b", Saved);
        await screen.Show();
        var saving = screen.Save("13조");
        Assert.Equal("저장하는 중", screen.Model.Status);
        Assert.False(screen.Model.SaveCommand.CanExecute(null) || screen.Model.ReceiveCommand.CanExecute(null) || screen.Model.RemoveCommand.CanExecute(null));
        screen.Model.SelectedChoice = screen.Model.Choices.Single(choice => choice.Ocid == "b");
        await Until(() => screen.Model.Damage == "12조");
        answer.Set();
        await saving;
        Assert.Equal("13조", (await screen.Store.DummyAsync("a"))!.Entry.Damage);
        Assert.Equal(Saved, await screen.Store.DummyAsync("b"));
        Assert.Equal(("12조", SavedText), (screen.Model.Damage, screen.Model.Status));
        Assert.Equal(["a"], screen.Changed);
    }

    [AvaloniaFact]
    public async Task 저장하는_동안_고친_글자는_남기고_저장하지_않았다고_알린다()
    {
        using var answer = new ManualResetEventSlim();
        var screen = await OpenScreen(address =>
        {
            answer.Wait(Cancellation);
            return Server.Answer(address);
        });
        await screen.Show();
        var saving = screen.Save("13조");
        screen.Model.Damage = "14조";
        answer.Set();
        await saving;
        Assert.Equal(("14조", "저장하는 동안 고친 값은 저장하지 않았습니다. 다시 저장해 주세요."), (screen.Model.Damage, screen.Model.Status));
        Assert.Equal("13조", (await screen.Store.DummyAsync("a"))!.Entry.Damage);
    }

    [AvaloniaFact]
    public async Task 보던_캐릭터를_따라가고_목록이_새로_와도_고른_것과_글자가_남는다()
    {
        var screen = await OpenScreen();
        Assert.False(screen.Model.SaveCommand.CanExecute(null));
        await screen.Model.ShowAsync([], null);
        Assert.Equal("캐릭터가 없습니다", screen.Model.EmptyGuide?.Title);
        Assert.False(screen.Model.SaveCommand.CanExecute(null));

        // 숨긴 캐릭터와 닉네임으로 더한 캐릭터도 고른다.
        await screen.Show("c");
        Assert.Null(screen.Model.EmptyGuide);
        Assert.Equal(["시험a · 스카니아 Lv.285", "시험b · 스카니아 Lv.285", "시험c · 스카니아 Lv.285"], screen.Model.Choices.Select(choice => choice.Label));
        Assert.Equal("c", screen.Model.SelectedChoice?.Ocid);
        await screen.Pick("b");
        screen.Type("12조");
        await screen.Model.ShowAsync([.. Characters.Select(character => character with { Level = 286 })], "c");
        Assert.Equal(("b", "12조"), (screen.Model.SelectedChoice?.Ocid, screen.Model.Damage));
        await screen.Show("a");
        Assert.Equal(("a", null), (screen.Model.SelectedChoice?.Ocid, screen.Model.Damage));
        // 고른 캐릭터가 목록에서 빠졌다.
        await screen.Model.ShowAsync(Characters[1..], "a");
        Assert.Equal("b", screen.Model.SelectedChoice?.Ocid);
        screen.Model.ShowOverviewCommand.Execute(null);
        Assert.Equal(["b"], screen.Opened);
    }

    [AvaloniaFact]
    public async Task 잇달아_열면_마지막_캐릭터만_남는다()
    {
        var screen = await OpenScreen();
        await screen.Store.SaveDummyAsync("a", Saved);
        var first = screen.Show("a");
        // 읽는 동안 저장하면 앞 캐릭터의 글자가 저장된다.
        Assert.False(screen.Model.SaveCommand.CanExecute(null));
        await Task.WhenAll(first, screen.Show("b"));
        Assert.Equal(("b", null, false), (screen.Model.SelectedChoice?.Ocid, screen.Model.Damage, screen.Model.HasRecord));
        Assert.True(screen.Model.SaveCommand.CanExecute(null));
    }

    [AvaloniaFact]
    public async Task 다른_화면에서_켠_물약을_다시_열_때_따라가고_꺼짐_알림을_지운다()
    {
        var screen = await OpenScreen();
        await Receive(screen);
        await screen.Show();
        screen.Type("12조");
        Assert.Equal(Potion.Cheap, On());
        screen.Model.Picker.Potions.Single(potion => potion.Name == "고급 보스 킬러").IsOn = true;
        Assert.Equal("함께 먹을 수 없어 꺼졌습니다: 반짝이는 빨간별", screen.Model.Picker.Notice);
        Assert.Contains(screen.Model.TotalText!, screen.Model.DopingText);
        // 글자를 적는 동안에는 알림이 남는다.
        screen.Type("13조");
        Assert.NotNull(screen.Model.Picker.Notice);

        screen.Settings.Potions = [];
        await screen.Show();
        Assert.Empty(On());
        Assert.Equal((null, null, null), (screen.Model.Picker.Notice, screen.Model.TotalText, screen.Model.DopingText));

        IEnumerable<string> On() => Potion.All.Where(potion => screen.Model.Picker.Potions.Single(check => check.Name == potion.Name).IsOn).Select(potion => potion.Id);
    }

    [AvaloniaTheory]
    [InlineData(400, false), InlineData(699, false), InlineData(700, true), InlineData(1000, true)]
    public async Task 폭에_맞춰_나란히나_위아래로_두고_화면을_벗어나지_않는다(double width, bool isSideBySide)
    {
        var (screen, window) = await OpenWindow(width);
        screen.Model.Picker.IsOpen = true;
        Toggle(window, "물약 고르기").IsChecked = true;
        Dispatcher.UIThread.RunJobs();
        var (form, result) = (Find<Border>(window, "FormCard"), Find<Border>(window, "ResultCard"));
        Assert.Equal(isSideBySide, form.Bounds.Y == result.Bounds.Y);
        Assert.Equal(isSideBySide, form.Bounds.X != result.Bounds.X);
        foreach (var (card, control) in new[] { form, result }.SelectMany(card => card.GetVisualDescendants().OfType<Control>()
            .Where(control => control is Button or TextBox or ComboBox && control.IsEffectivelyVisible).Select(control => (card, control))))
        {
            var right = control.TranslatePoint(new Point(control.Bounds.Width, 0), card)!.Value.X;
            Assert.True(right <= card.Bounds.Width - 16 + 0.5, $"{control} {right} > {card.Bounds.Width - 16}");
        }
        window.Close();
    }

    [AvaloniaFact]
    public async Task 접어_둔_물약은_그림을_만들지_않고_펼친_것은_다시_열어도_남는다()
    {
        var (screen, window) = await OpenWindow(1000);
        Assert.Empty(window.GetVisualDescendants().OfType<RemoteImage>());
        Toggle(window, "물약 고르기").IsChecked = true;
        Dispatcher.UIThread.RunJobs();
        Assert.NotEmpty(window.GetVisualDescendants().OfType<RemoteImage>());
        window.Content = new DummyView { DataContext = screen.Model };
        Dispatcher.UIThread.RunJobs();
        Assert.True(Toggle(window, "물약 고르기").IsChecked);
        window.Close();
    }

    [AvaloniaFact]
    public void 받지_않는_화면의_물약_칸에는_받기_버튼이_없다()
    {
        var picker = new PotionPickerModel(new AppSettings(), "규칙", "근거", () => { });
        picker.Show(_ => null, "글", null);
        var window = new Window { Width = 500, Height = 900, Content = new PotionPicker { DataContext = picker } };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(["흙도핑", "모두 끄기"], window.GetVisualDescendants().OfType<Button>().Where(button => button is not (ToggleButton or TipButton) && button.IsEffectivelyVisible).Select(button => button.Content));
        window.Close();
    }

    [AvaloniaFact]
    public async Task 칸과_단추를_이름으로_읽고_바뀐_결과를_알린다()
    {
        var (screen, window) = await OpenWindow(1000);
        Assert.Equal(["총 피해량 (노도핑)", "측정 시간"], window.GetVisualDescendants().OfType<TextBox>().Where(box => box.IsEffectivelyVisible).Select(Name));
        Assert.Equal("캐릭터", Name(window.GetVisualDescendants().OfType<ComboBox>().Single()));
        Assert.Equal(["설정이나 시간이 다르면", "물약 고르기"], window.GetVisualDescendants().OfType<ToggleButton>().Where(toggle => toggle.Classes.Contains("disclosure")).Select(Name));
        foreach (var (name, change) in new (string, Action)[]
        {
            ("PerSecond", () => screen.Type("12조")), ("Doping", () => screen.Type("13조")), ("Problem", () => screen.Type("많이")), ("Total", () => screen.Model.Picker.PickNoneCommand.Execute(null)),
        })
        {
            var text = Find<TextBlock>(window, name);
            Assert.Equal(AutomationLiveSetting.Polite, AutomationProperties.GetLiveSetting(text));
            var told = false;
            ControlAutomationPeer.CreatePeerForElement(text).PropertyChanged += (_, change) => told |= change.Property == AutomationElementIdentifiers.NameProperty;
            change();
            Dispatcher.UIThread.RunJobs();
            Assert.True(told, name);
        }
        window.Close();
    }

    [AvaloniaFact]
    public async Task 키보드로_저장하고_받고_지워도_초점을_잃지_않는다()
    {
        var (screen, window) = await OpenWindow(1000);
        FocusKeeper.Attach(window);
        var box = Find<TextBox>(window, "DamageBox");
        box.Focus(NavigationMethod.Tab);
        window.KeyTextInput("12조");
        Find<TextBox>(window, "TimeBox").Text = "2분";
        Assert.Equal("1,000억", screen.Model.PerSecondText);
        Press(PhysicalKey.Enter);
        await Until(() => screen.Model.Status == "저장했습니다.");
        Assert.Same(box, Focused());

        Assert.True(Button("지우기").Focus(NavigationMethod.Tab));
        Press(PhysicalKey.Enter);
        await Until(() => screen.Model.Status == "기록을 지웠습니다." && Focused() is Button { Content: "저장" });

        await screen.Pick("b");
        Toggle(window, "물약 고르기").IsChecked = true;
        Dispatcher.UIThread.RunJobs();
        Assert.True(Button("스탯 받기 · 호출 2건").Focus(NavigationMethod.Tab));
        Press(PhysicalKey.Enter);
        await Until(() => screen.Model.Picker.ReceiveText is null && Focused() == Toggle(window, "물약 고르기"));
        window.Close();

        object? Focused() => window.FocusManager?.GetFocusedElement();
        Button Button(string text) => window.GetVisualDescendants().OfType<Button>().Single(button => button.IsEffectivelyVisible && button.Content is string content && content == text);
        void Press(PhysicalKey key)
        {
            window.KeyPressQwerty(key, RawInputModifiers.None);
            window.KeyReleaseQwerty(key, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
        }
    }

    /// <summary>상태마다의 화면을 그림으로 뜬다. MAPLEDOCK_SHOTS 에 폴더를 주었을 때만 돈다(<see cref="ScreenCaptures"/>).</summary>
    [AvaloniaTheory]
    [InlineData(800, 680), InlineData(960, 1000), InlineData(1360, 900), InlineData(400, 1500)]
    public async Task 화면_캡처(int width, int height)
    {
        if (Environment.GetEnvironmentVariable("MAPLEDOCK_SHOTS") is not { Length: > 0 } root) return;
        Directory.CreateDirectory(root);
        var (screen, window) = await OpenWindow(width, height, Failing("item-equipment"));
        Shot("1-empty");
        await screen.Save("1조 2345억", "5:40");
        Toggle(window, "설정이나 시간이 다르면").IsChecked = true;
        Shot("2-saved");
        Toggle(window, "물약 고르기").IsChecked = true;
        Shot("3-potions");
        Find<ScrollViewer>(window, "Scroller").Offset = new Vector(0, 400);
        Dispatcher.UIThread.RunJobs();
        Shot("3-potions-scrolled");
        Find<ScrollViewer>(window, "Scroller").Offset = default;
        await screen.Pick("b");
        screen.Type("많이", "잠깐");
        Shot("4-problems");
        await screen.Model.ReceiveCommand.ExecuteAsync(null);
        screen.Model.Picker.Potions.Single(potion => potion.Name == "고급 보스 킬러").IsOn = true;
        screen.Type("12조", "2분");
        Shot("5-failed");
        await screen.Access.DeleteKeyAsync();
        await screen.Pick("c");
        await screen.Save("12조", "2분");
        Shot("6-no-key");
        await screen.Model.ShowAsync([], null);
        Shot("7-no-character");
        window.Close();

        void Shot(string name) => ScreenCaptures.Save(window, root, $"dummy-{width}-{name}");
    }

    [AvaloniaFact]
    public async Task 레벨이_올라_목록이_바뀌어도_고른_캐릭터가_칸에_남는다()
    {
        var (screen, window) = await OpenWindow(1000);
        await screen.Pick("b");
        await screen.Model.ShowAsync([.. Characters.Select(character => character with { Level = 286 })], "a");
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("시험b · 스카니아 Lv.286", Assert.Single(window.GetVisualDescendants().OfType<ComboBox>(), box => box.ItemsSource == screen.Model.Choices).SelectedItem?.ToString());
        window.Close();
    }

    private async Task<(Screen Screen, Window Window)> OpenWindow(double width, double height = 900, Func<Uri, (int, string)>? answer = null)
    {
        var screen = await OpenScreen(answer);
        await Receive(screen, gear: null);
        await screen.Show();
        var window = new Window { Width = width, Height = height, Content = new DummyView { DataContext = screen.Model } };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return (screen, window);
    }

    private static T Find<T>(Window window, string name) where T : Control => window.GetVisualDescendants().OfType<T>().Single(control => control.Name == name);

    private static ToggleButton Toggle(Window window, string name) => window.GetVisualDescendants().OfType<ToggleButton>().Single(toggle => Name(toggle) == name);

    private static string? Name(Control control) => AccessibleNameTests.Name(control);


    [AvaloniaFact]
    public async Task 물약을_고르며_내려가도_늘어나는_정도가_위에_붙어_있다()
    {
        var (_, window) = await OpenWindow(1000, 400);
        Toggle(window, "물약 고르기").IsChecked = true;
        Dispatcher.UIThread.RunJobs();
        var (scroller, head, part) = (Find<ScrollViewer>(window, "Scroller"), Find<Border>(window, "PotionHead"), Find<StackPanel>(window, "PotionPart"));
        var top = Top(head);
        Assert.True(top > 0);
        scroller.Offset = new Vector(0, top + 100);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(0, Top(head), 1);
        // 칸이 끝나면 함께 올라간다.
        Assert.True(part.Bounds.Height > 300);
        scroller.Offset = default;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(top, Top(head), 1);
        window.Close();

        double Top(Control control) => control.TranslatePoint(default, scroller)!.Value.Y;
    }
}
