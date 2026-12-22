using System.Net;
using System.Text;
using System.Threading.Channels;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using MapleDock.App.Auction;

namespace MapleDock.WindowsTests;

/// <summary>시험 페이지를 주는 서버와 그 페이지를 띄우는 창. 화면은 한 프로세스에서 한 번만 준비할 수 있어 시험끼리 함께 쓴다.</summary>
public sealed class BrowserFixture : IDisposable
{
    public const string Root = "http://localhost:48731/";

    private static readonly Dictionary<string, string> Pages = new()
    {
        // 웹 옥션의 OTP 처럼 팝업이 원래 창에 결과를 돌려준다.
        ["/opener"] = """
            <!doctype html><script>
            addEventListener('message', event => fetch('/result?message=' + event.data + '&injected=' + (typeof invokeCSharpAction)));
            const popup = window.open('/popup', 'otp', 'width=500,height=700');
            if (!popup) fetch('/result?message=blocked');
            </script>
            """,
        ["/popup"] = """
            <!doctype html><script>
            if (window.opener) { window.opener.postMessage('from-popup', location.origin); window.close(); }
            else fetch('/result?message=no-opener');
            </script>
            """,
        ["/login"] = """
            <!doctype html><script>
            document.cookie = 'login=yes; max-age=3600'; localStorage.login = 'yes';
            fetch('/result?saved');
            </script>
            """,
        ["/state"] = """
            <!doctype html><script>
            fetch('/result?cookie=' + document.cookie + '&storage=' + localStorage.login);
            </script>
            """,
    };

    private readonly string folder = Path.Combine(Path.GetTempPath(), $"MapleDock-{Guid.NewGuid()}");
    private readonly HttpListener server = new();
    private readonly Channel<string> results = Channel.CreateUnbounded<string>();
    private readonly CancellationTokenSource closing = new();
    private readonly TaskCompletionSource<WebViewHost> shown = new();

    public BrowserFixture()
    {
        server.Prefixes.Add(Root);
        server.Start();
        _ = ServeAsync();
        // 창이 닫히지 않아도 시험은 끝나게 한다.
        var screen = new Thread(Show) { IsBackground = true };
        screen.SetApartmentState(ApartmentState.STA);
        screen.Start();
    }

    public Uri? Address { get; private set; }

    /// <summary>페이지를 열고, 그 페이지가 알려 온 결과를 돌려준다.</summary>
    public async Task<string> Open(string page)
    {
        var host = await shown.Task;
        Dispatcher.UIThread.Post(() => host.Open(new Uri(Root + page)));
        return await results.Reader.ReadAsync(TestContext.Current.CancellationToken).AsTask().WaitAsync(TimeSpan.FromSeconds(40));
    }

    /// <summary>브라우저 프로세스를 죽이고, 되살아난 페이지가 알려 온 결과를 돌려준다.</summary>
    public async Task<string> Crash()
    {
        var host = await shown.Task;
        var id = await Dispatcher.UIThread.InvokeAsync(() => host.BrowserProcessId);
        using (var process = System.Diagnostics.Process.GetProcessById((int)id!.Value)) process.Kill();
        return await results.Reader.ReadAsync(TestContext.Current.CancellationToken).AsTask().WaitAsync(TimeSpan.FromSeconds(40));
    }

    public async Task Clear()
    {
        var host = await shown.Task;
        await Dispatcher.UIThread.InvokeAsync(host.ClearDataAsync);
    }

    public void Dispose()
    {
        closing.Cancel();
        server.Close();
    }

    private void Show()
    {
        AppBuilder.Configure<App.App>().UsePlatformDetect().SetupWithoutStarting();
        var host = new WebViewHost(folder);
        host.Moved += address => Address = address;
        host.Failed += error => results.Writer.TryWrite($"{error.GetType().Name} 0x{error.HResult:X8} {error.Message}");
        var window = new Window { Width = 800, Height = 600, Content = host };
        window.Show();
        shown.SetResult(host);
        Dispatcher.UIThread.MainLoop(closing.Token);
        window.Close();
    }

    private async Task ServeAsync()
    {
        while (server.IsListening)
        {
            HttpListenerContext context;
            try
            {
                context = await server.GetContextAsync();
            }
            catch (Exception)
            {
                // 시험이 끝나 닫혔다.
                return;
            }
            var address = context.Request.Url!;
            if (address.AbsolutePath == "/result") results.Writer.TryWrite(address.Query);
            context.Response.ContentType = "text/html; charset=utf-8";
            context.Response.Close(Encoding.UTF8.GetBytes(Pages.GetValueOrDefault(address.AbsolutePath, "")), willBlock: true);
        }
    }
}
