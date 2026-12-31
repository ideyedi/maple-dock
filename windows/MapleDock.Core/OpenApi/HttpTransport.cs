using System.Net;

namespace MapleDock.Core.OpenApi;

/// <param name="Age">중간에서 받아 둔 답이면 받은 뒤 지난 시간. 바로 받은 답이면 0.</param>
internal readonly record struct HttpReply(int Status, byte[] Body, TimeSpan Age = default);

internal interface IHttpTransport
{
    Task<HttpReply> SendAsync(HttpRequestMessage request, CancellationToken cancellation);
}

/// <summary>키가 든 헤더가 다른 주소로 넘어가지 않게 리다이렉트를 따라가지 않는다.</summary>
internal sealed class HttpTransport : IHttpTransport
{
    /// <summary>응답이 끝없이 와도 메모리를 다 쓰지 않게 한다. 넘으면 네트워크 오류가 된다.</summary>
    internal const int MaxBody = 16 * 1024 * 1024;

    /// <summary>우리 서버는 장비처럼 큰 답도 줄여 둔 채로 준다.</summary>
    private static readonly HttpClient Client = new(new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false, AutomaticDecompression = DecompressionMethods.GZip })
    {
        Timeout = TimeSpan.FromSeconds(15),
        MaxResponseContentBufferSize = MaxBody,
    };

    public async Task<HttpReply> SendAsync(HttpRequestMessage request, CancellationToken cancellation)
    {
        using var response = await Client.SendAsync(request, cancellation).ConfigureAwait(false);
        return new((int)response.StatusCode, await response.Content.ReadAsByteArrayAsync(cancellation).ConfigureAwait(false), response.Headers.Age ?? TimeSpan.Zero);
    }
}
