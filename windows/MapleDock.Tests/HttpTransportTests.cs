using System.Net;
using System.Net.Sockets;
using MapleDock.Core.OpenApi;

namespace MapleDock.Tests;

/// <summary>실제 HTTP 로 확인한다.</summary>
public sealed class HttpTransportTests : IDisposable
{
    private readonly HttpListener server = new();
    private readonly List<string> paths = [];
    private readonly string root;

    public HttpTransportTests()
    {
        using var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        root = $"http://localhost:{((IPEndPoint)probe.LocalEndpoint).Port}/";
        probe.Stop();
        server.Prefixes.Add(root);
        server.Start();
        _ = ServeAsync();
    }

    [Fact]
    public async Task 다른_주소로_돌려도_따라가지_않는다()
    {
        var (status, _) = await Send("moved");
        Assert.Equal(302, status);
        Assert.Equal(["/moved"], paths);
    }

    [Fact]
    public async Task 응답이_너무_크면_네트워크_오류다()
    {
        Assert.Equal(HttpTransport.MaxBody, (await Send("limit")).Body.Length);
        await Assert.ThrowsAsync<HttpRequestException>(() => Send("huge"));
    }

    public void Dispose() => server.Close();

    private async Task<(int Status, byte[] Body)> Send(string path)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, root + path);
        var (status, body, _) = await new HttpTransport().SendAsync(request, TestContext.Current.CancellationToken);
        return (status, body);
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
            var path = context.Request.Url!.AbsolutePath;
            paths.Add(path);
            if (path == "/moved") context.Response.Redirect(root + "other");
            var size = path switch { "/limit" => HttpTransport.MaxBody, "/huge" => HttpTransport.MaxBody + 1, _ => 0 };
            context.Response.ContentLength64 = size;
            try
            {
                await context.Response.OutputStream.WriteAsync(new byte[size]);
                context.Response.Close();
            }
            catch (Exception)
            {
                // 받는 쪽이 크기를 보고 먼저 끊을 수 있다.
                context.Response.Abort();
            }
        }
    }
}
