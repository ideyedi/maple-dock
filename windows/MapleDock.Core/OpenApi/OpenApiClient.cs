using MapleDock.Core.Models;

namespace MapleDock.Core.OpenApi;

/// <summary>NEXON Open API 호출. 응답 원본을 그대로 돌려주고, 해석은 <see cref="Endpoint{T}.Decode"/> 가 한다.</summary>
/// <remarks>
/// 사용자가 기다리는 호출은 호출량 초과로 거절됐을 때만 한 번 다시 부른다. 초당 한도면 1초 뒤에 풀리고, 하루 한도면 또 거절돼 그대로 알린다.
/// 다른 오류는 다시 부르지 않는다. 다시 부를지는 오류 종류를 보고 호출한 쪽이 정한다.
/// 뒤에서 많이 부르는 호출만, 잠깐의 오류 한 번에 채우던 일이 통째로 멈추지 않게 조금 기다렸다 다시 부른다.
/// </remarks>
public sealed class OpenApiClient
{
    private const string BaseAddress = "https://open.api.nexon.com/maplestory/v1/";

    private readonly ApiKey key;
    private readonly CallLimiter limiter;
    private readonly IHttpTransport transport;
    private volatile bool isRevoked;

    /// <summary>뒤에서 하는 호출이 잠깐의 오류를 만났을 때 다시 부르기 전에 기다리는 시간. 다 쓰면 오류를 그대로 던진다.</summary>
    internal IReadOnlyList<TimeSpan> RetryWaits { get; init; } = [TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(10)];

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
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                return await GetOnceAsync(endpoint, priority, cancellation).ConfigureAwait(false);
            }
            catch (OpenApiException error) when (priority == CallPriority.UserInitiated && attempt == 0 && error.Failure == OpenApiFailure.CallLimitExceeded)
            {
                // 제한기가 다음 호출을 미뤄 두었으므로 여기서 더 기다리지 않는다.
            }
            catch (OpenApiException error) when (priority == CallPriority.Background && attempt < RetryWaits.Count && IsTransient(error))
            {
                await Task.Delay(RetryWaits[attempt], cancellation).ConfigureAwait(false);
            }
        }
    }

    /// <summary>조금 뒤에 다시 부르면 될 수 있는 오류. 서버의 호출량 초과가 초당 한도 때문이면 곧 풀린다.</summary>
    private static bool IsTransient(OpenApiException error) => error.Failure is OpenApiFailure.Network or OpenApiFailure.CallLimitExceeded
        || error is { Failure: OpenApiFailure.Unexpected, Status: >= 500 };

    private async Task<byte[]> GetOnceAsync<T>(Endpoint<T> endpoint, CallPriority priority, CancellationToken cancellation)
    {
        ThrowIfRevoked();
        await limiter.AcquireAsync(priority, cancellation).ConfigureAwait(false);
        ThrowIfRevoked();
        using var request = new HttpRequestMessage(HttpMethod.Get, BaseAddress + endpoint.PathAndQuery);
        request.Headers.Add("x-nxopen-api-key", key.Value);
        request.Headers.Add("accept", "application/json");
        var (status, body) = await SendAsync(request, cancellation).ConfigureAwait(false);
        ThrowIfRevoked();
        if (status != 200)
        {
            var failure = OpenApiException.From(status, body);
            // 초당 한도를 넘겼다면 줄 서 있던 호출을 바로 이어 보내 봐야 또 거절된다.
            if (failure.Failure == OpenApiFailure.CallLimitExceeded) limiter.Hold();
            throw failure;
        }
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
