using System.Net;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using MapleDock.App.Characters;
using MapleDock.App.Hexa;
using MapleDock.App.Settings;
using MapleDock.App.Shared;
using MapleDock.Core.Models;
using MapleDock.Core.Storage;
using SkiaSharp;

namespace MapleDock.Tests.App;

public class RemoteImageTests
{
    // 1x1 PNG
    private static readonly byte[] Dot = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==");

    [AvaloniaFact]
    public async Task 넥슨의_https_주소만_받고_너무_크면_버린다()
    {
        var before = RemoteImage.Client;
        var server = new ImageServer(Dot);
        try
        {
            RemoteImage.Client = RemoteImage.CreateClient(server);
            Assert.NotNull(await RemoteImage.FetchBitmap(new Uri("https://open.api.nexon.com/a.png")));
            Assert.Null(await RemoteImage.FetchBitmap(new Uri("http://open.api.nexon.com/a.png")));
            Assert.Null(await RemoteImage.FetchBitmap(new Uri("file:///a.png")));
            Assert.Null(await RemoteImage.FetchBitmap(new Uri("https://example.com/a.png")));
            Assert.Null(await RemoteImage.FetchBitmap(new Uri("https://fakenexon.com/a.png")));
            Assert.Null(await RemoteImage.FetchBitmap(new Uri("https://nexon.com.example.com/a.png")));
            Assert.Equal(1, server.Calls);
            RemoteImage.Client = RemoteImage.CreateClient(new ImageServer([.. Dot, .. new byte[5 * 1024 * 1024]]));
            Assert.Null(await RemoteImage.FetchBitmap(new Uri("https://open.api.nexon.com/a.png")));
        }
        finally
        {
            RemoteImage.Client = before;
        }
    }

    [AvaloniaFact]
    public async Task 한_명의_탭을_보고_카드로_돌아와도_카드의_그림을_다시_받지_않는다()
    {
        var before = RemoteImage.Client;
        var server = new ImageServer(Dot);
        RemoteImage.Client = RemoteImage.CreateClient(server);
        try
        {
            await Show("card", 98);
            // 한 명마다 다른 그림을 써서, 모두 더하면 두는 수를 훌쩍 넘는다.
            for (var person = 0; person < 4; person++)
            {
                await Show($"person{person}", 136);
                await Show("card", 98);
                Assert.Equal(98 + 136 * (person + 1), server.Calls);
            }
            // 오래 안 쓴 것은 빠져 다시 받는다.
            await Show("person0", 1);
            Assert.Equal(98 + 136 * 4 + 1, server.Calls);
        }
        finally
        {
            RemoteImage.Client = before;
        }

        static async Task Show(string kind, int count)
        {
            RemoteImage[] images = [.. Enumerable.Range(0, count).Select(number => new RemoteImage { Address = new Uri($"https://open.api.nexon.com/{kind}/{number}.png") })];
            await Settle(() => images.All(image => image.Source is not null));
            Assert.All(images, image => Assert.NotNull(image.Source));
        }
    }

    [AvaloniaFact]
    public async Task 받는_중인_그림은_함께_기다리고_받지_못한_그림은_다음에_다시_받는다()
    {
        var before = RemoteImage.Client;
        var server = new ImageServer(Dot) { IsDown = true };
        RemoteImage.Client = RemoteImage.CreateClient(server);
        try
        {
            await Show(isMissing: true);
            Assert.Equal(1, server.Calls);
            server.IsDown = false;
            await Show(isMissing: false);
            await Show(isMissing: false);
            Assert.Equal(2, server.Calls);
        }
        finally
        {
            RemoteImage.Client = before;
        }

        static async Task Show(bool isMissing)
        {
            RemoteImage[] images = [.. Enumerable.Range(0, 3).Select(_ => new RemoteImage { Address = new Uri("https://open.api.nexon.com/together.png") })];
            Assert.All(images, image => Assert.False(image.IsMissing));
            await Settle(() => images.All(image => image.IsMissing || image.Source is not null));
            Assert.All(images, image => Assert.Equal(isMissing, image.IsMissing));
        }
    }

    private static async Task Settle(Func<bool> isDone)
    {
        for (var i = 0; i < 500 && !isDone(); i++)
        {
            await Task.Delay(10, TestContext.Current.CancellationToken);
            Dispatcher.UIThread.RunJobs();
        }
    }

    [AvaloniaFact]
    public async Task 보스_그림은_받지_못했을_때만_다시_받는다()
    {
        const string boss = "시즌 보스 힐데";
        var before = RemoteImage.Client;
        var tooBig = new ImageServer(new byte[5 * 1024 * 1024 + 1]);
        var tooSmall = new ImageServer(Dot);
        try
        {
            RemoteImage.Client = RemoteImage.CreateClient(tooBig);
            Assert.All(await Task.WhenAll(BossArt.Load(boss), BossArt.Load(boss)), Assert.Null);
            Assert.Equal(1, tooBig.Calls);
            RemoteImage.Client = RemoteImage.CreateClient(tooSmall);
            Assert.Null(await BossArt.Load(boss));
            Assert.Null(await BossArt.Load(boss));
            Assert.Equal(1, tooSmall.Calls);
        }
        finally
        {
            RemoteImage.Client = before;
        }
    }

    [AvaloniaTheory]
    // 받은 그림은 시험끼리도 함께 쓰므로 보스를 달리한다.
    [InlineData("벨로나", true), InlineData("유피테르", false)]
    public async Task 받지_못한_보스_그림은_일정을_다시_거를_때_다시_받는다(string boss, bool byFilter)
    {
        var before = RemoteImage.Client;
        using var picture = new SKBitmap(400, 400);
        using var data = picture.Encode(SKEncodedImageFormat.Png, 90);
        var server = new ImageServer(data.ToArray()) { IsDown = true };
        RemoteImage.Client = RemoteImage.CreateClient(server);
        var scheduler = new CharacterScheduler([], [], [new(boss, null, "hard", "bossWeekly", null, true, null, null, null, false)], 0, 12);
        var window = new Window { Width = 1000, Height = 700, Content = new SchedulerView { DataContext = new SchedulerModel(scheduler, null, new AppSettings()) } };
        try
        {
            window.Show();
            await Settle();
            var portrait = window.GetVisualDescendants().OfType<BossPortrait>().Single();
            Assert.Equal((1, true), (server.Calls, portrait.Source is null));

            server.IsDown = false;
            Press();
            await Settle();
            Assert.Equal((2, false), (server.Calls, portrait.Source is null));
            // 받은 것은 다시 받지 않는다.
            Press();
            await Settle();
            Assert.Equal((2, false), (server.Calls, portrait.Source is null));
        }
        finally
        {
            window.Close();
            RemoteImage.Client = before;
        }

        void Press()
        {
            var button = window.GetVisualDescendants().OfType<Button>().Single(button => byFilter ? button.Tag is BossFilter.Remaining : button is CheckBox);
            button.Focus();
            window.KeyPressQwerty(PhysicalKey.Space, RawInputModifiers.None);
            window.KeyReleaseQwerty(PhysicalKey.Space, RawInputModifiers.None);
        }

        async Task Settle()
        {
            for (var i = 0; i < 20; i++)
            {
                await Task.Delay(10, TestContext.Current.CancellationToken);
                Dispatcher.UIThread.RunJobs();
            }
        }
    }

    /// <summary>넥슨은 캐릭터 그림을 주지 못하면 빈 그림의 주소로 돌린다(308). 주소가 있어도 그림은 없다.</summary>
    [AvaloniaTheory]
    [InlineData("비숍", "", "캐릭터"), InlineData("비숍", "/look", "직업"), InlineData("은월", "/", "그림 없음")]
    // 표에 없는 직업은 직업 그림의 주소도 없다.
    [InlineData("시험 직업", "/look", "그림 없음")]
    public async Task 카드의_그림을_받지_못하면_직업_그림이나_글자로_물러난다(string job, string redirected, string expected)
    {
        var before = RemoteImage.Client;
        RemoteImage.Client = RemoteImage.CreateClient(new ImageServer(Dot) { Redirected = redirected });
        var picker = new CharacterPickerModel(null!, null!, null!);
        picker.Update(new WorldItem("", 1), [new CharacterItem(new SavedCharacter("a", "시험하나", "", job, 1, CharacterOrigin.Account))], [], 0, false, null);
        picker.Cards.Single().Image = new Uri($"https://open.api.nexon.com/look?{job}{redirected}");
        var window = new Window { Width = 400, Height = 400, Content = new CharacterPickerView { DataContext = picker } };
        try
        {
            window.Show();
            for (var i = 0; i < 100 && Shown() != expected; i++)
            {
                await Task.Delay(10, TestContext.Current.CancellationToken);
                Dispatcher.UIThread.RunJobs();
            }
            Assert.Equal(expected, Shown());
        }
        finally
        {
            window.Close();
            RemoteImage.Client = before;
        }

        // 겹쳐 보이는 것이 있으면 모두 적는다.
        string Shown() => string.Join(", ", window.GetVisualDescendants().OfType<Control>().Where(control => control.IsEffectivelyVisible).Select(control => control switch
        {
            RemoteImage { Name: "Look", Source: not null } => "캐릭터",
            RemoteImage { Name: "Job", Source: not null } => "직업",
            TextBlock { Text: "그림 없음" and var text } => text,
            _ => null,
        }).OfType<string>());
    }

    private sealed class ImageServer(byte[] body) : HttpMessageHandler
    {
        public int Calls { get; private set; }
        public bool IsDown { get; set; }

        /// <summary>경로가 이것으로 시작하면 다른 주소로 돌린다. 비어 있으면 돌리지 않는다.</summary>
        public string Redirected { get; init; } = "";

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;
            await Task.Yield();
            if (IsDown) throw new HttpRequestException();
            if (Redirected.Length > 0 && request.RequestUri!.AbsolutePath.StartsWith(Redirected, StringComparison.Ordinal))
            {
                return new HttpResponseMessage(HttpStatusCode.PermanentRedirect) { Headers = { Location = new Uri("https://open.api.nexon.com/static/empty_img.png") } };
            }
            return new HttpResponseMessage { Content = new ByteArrayContent(body) };
        }
    }
}
