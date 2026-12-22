using System.Net;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using MapleDock.App.Auction;

namespace MapleDock.WindowsTests;

/// <summary>웹 옥션의 OTP 처럼 팝업이 원래 창에 결과를 돌려주는 페이지를 띄워 본다.</summary>
public class WebViewHostTests
{
    private const string MainPage = """
        <!doctype html><script>
        addEventListener('message', event => fetch('/result?message=' + event.data + '&injected=' + (typeof invokeCSharpAction)));
        const popup = window.open('/popup', 'otp', 'width=500,height=700');
        if (!popup) fetch('/result?message=blocked');
        </script>
        """;

    private const string PopupPage = """
        <!doctype html><script>
        if (window.opener) { window.opener.postMessage('from-popup', location.origin); window.close(); }
        else fetch('/result?message=no-opener');
        </script>
        """;

    [Fact]
    public async Task 팝업이_원래_창에_결과를_돌려주고_스크립트를_넣지_않는다()
    {
        const string root = "http://localhost:48731/";
        var folder = Path.Combine(Path.GetTempPath(), $"MapleDock-{Guid.NewGuid()}");
        using var server = new HttpListener();
        server.Prefixes.Add(root);
        server.Start();
        var result = Serve(server);

        var failed = new TaskCompletionSource<string>();
        using var closing = new CancellationTokenSource();
        var screen = new Thread(() =>
        {
            AppBuilder.Configure<App.App>().UsePlatformDetect().SetupWithoutStarting();
            var host = new WebViewHost(folder, new Uri(root));
            host.Failed += error => failed.TrySetResult($"{error.GetType().Name} 0x{error.HResult:X8} {error.Message}");
            var window = new Window { Width = 800, Height = 600, Content = host };
            window.Show();
            Dispatcher.UIThread.MainLoop(closing.Token);
            window.Close();
        })
        {
            // 창이 닫히지 않아도 시험은 끝나게 한다.
            IsBackground = true,
        };
        screen.SetApartmentState(ApartmentState.STA);
        screen.Start();

        var first = await Task.WhenAny(result, failed.Task, Task.Delay(TimeSpan.FromSeconds(60), TestContext.Current.CancellationToken));
        closing.Cancel();
        screen.Join(TimeSpan.FromSeconds(10));
        Assert.Equal("?message=from-popup&injected=undefined", first is Task<string> answer ? await answer : "시간 초과");
    }

    private static async Task<string> Serve(HttpListener server)
    {
        while (true)
        {
            var context = await server.GetContextAsync();
            var address = context.Request.Url!;
            var page = address.AbsolutePath switch { "/" => MainPage, "/popup" => PopupPage, _ => "" };
            context.Response.ContentType = "text/html; charset=utf-8";
            context.Response.Close(Encoding.UTF8.GetBytes(page), willBlock: true);
            if (address.AbsolutePath == "/result") return address.Query;
        }
    }
}
