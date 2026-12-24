using Avalonia.Headless.XUnit;
using MapleDock.App.Shared;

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

    private sealed class ImageServer(byte[] body) : HttpMessageHandler
    {
        public int Calls { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;
            await Task.Yield();
            return new HttpResponseMessage { Content = new ByteArrayContent(body) };
        }
    }
}
