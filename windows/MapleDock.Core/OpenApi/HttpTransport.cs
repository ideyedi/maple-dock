namespace MapleDock.Core.OpenApi;

internal interface IHttpTransport
{
    Task<(int Status, byte[] Body)> SendAsync(HttpRequestMessage request, CancellationToken cancellation);
}

/// <summary>키가 든 헤더가 다른 주소로 넘어가지 않게 리다이렉트를 따라가지 않는다.</summary>
internal sealed class HttpTransport : IHttpTransport
{
    private static readonly HttpClient Client = new(new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false })
    {
        Timeout = TimeSpan.FromSeconds(15),
    };

    public async Task<(int Status, byte[] Body)> SendAsync(HttpRequestMessage request, CancellationToken cancellation)
    {
        using var response = await Client.SendAsync(request, cancellation).ConfigureAwait(false);
        return ((int)response.StatusCode, await response.Content.ReadAsByteArrayAsync(cancellation).ConfigureAwait(false));
    }
}
