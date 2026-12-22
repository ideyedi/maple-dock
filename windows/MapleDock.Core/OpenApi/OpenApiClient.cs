using MapleDock.Core.Models;

namespace MapleDock.Core.OpenApi;

/// <summary>NEXON Open API 호출. 응답 원본을 그대로 돌려주고, 해석은 <see cref="Endpoint{T}.Decode"/> 가 한다.</summary>
/// <remarks>재시도하지 않는다. 다시 부를지는 오류 종류를 보고 호출한 쪽이 정한다.</remarks>
public sealed class OpenApiClient
{
    private const string BaseAddress = "https://open.api.nexon.com/maplestory/v1/";

    private readonly ApiKey key;
    private readonly CallLimiter limiter;
    private readonly IHttpTransport transport;
    private volatile bool isRevoked;

    public OpenApiClient(ApiKey key, CallLimiter limiter) : this(key, limiter, new HttpTransport()) { }

    internal OpenApiClient(ApiKey key, CallLimiter limiter, IHttpTransport transport)
    {
        this.key = key;
        this.limiter = limiter;
        this.transport = transport;
    }

    /// <summary>키를 지우거나 바꾸면 부른다. 기다리던 호출은 보내지 않고, 이미 보낸 호출의 결과는 버린다.</summary>
    public void Revoke() => isRevoked = true;

    /// <exception cref="OperationCanceledException">취소했거나 그 사이에 키가 바뀌었다.</exception>
    public async Task<byte[]> GetAsync<T>(
        Endpoint<T> endpoint,
        CallPriority priority = CallPriority.UserInitiated,
        CancellationToken cancellation = default)
    {
        ThrowIfRevoked();
        await limiter.AcquireAsync(priority, cancellation).ConfigureAwait(false);
        ThrowIfRevoked();
        using var request = new HttpRequestMessage(HttpMethod.Get, BaseAddress + endpoint.PathAndQuery);
        request.Headers.Add("x-nxopen-api-key", key.Value);
        request.Headers.Add("accept", "application/json");
        var (status, body) = await SendAsync(request, cancellation).ConfigureAwait(false);
        ThrowIfRevoked();
        if (status != 200) throw OpenApiException.From(status, body);
        // 모든 응답은 JSON 객체다. 점검 안내 같은 것이 기록으로 저장되면 그날을 다시 받지 않게 된다.
        return JsonReading.IsObject(body) ? body : throw new OpenApiException(OpenApiFailure.MalformedResponse);
    }

    private void ThrowIfRevoked()
    {
        if (isRevoked) throw new OperationCanceledException();
    }

    private async Task<(int, byte[])> SendAsync(HttpRequestMessage request, CancellationToken cancellation)
    {
        try
        {
            return await transport.SendAsync(request, cancellation).ConfigureAwait(false);
        }
        catch (HttpRequestException)
        {
            throw new OpenApiException(OpenApiFailure.Network);
        }
        catch (OperationCanceledException) when (!cancellation.IsCancellationRequested)
        {
            // 부른 쪽이 취소한 것이 아니면 시간 초과다.
            throw new OpenApiException(OpenApiFailure.Network);
        }
    }
}
