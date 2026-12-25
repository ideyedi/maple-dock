using System.Net;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using MapleDock.App.Characters;
using MapleDock.App.Shared;
using MapleDock.Core.Storage;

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

        /// <summary>경로가 이것으로 시작하면 다른 주소로 돌린다. 비어 있으면 돌리지 않는다.</summary>
        public string Redirected { get; init; } = "";

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;
            await Task.Yield();
            if (Redirected.Length > 0 && request.RequestUri!.AbsolutePath.StartsWith(Redirected, StringComparison.Ordinal))
            {
                return new HttpResponseMessage(HttpStatusCode.PermanentRedirect) { Headers = { Location = new Uri("https://open.api.nexon.com/static/empty_img.png") } };
            }
            return new HttpResponseMessage { Content = new ByteArrayContent(body) };
        }
    }
}
