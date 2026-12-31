using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using MapleDock.Core.Models;
using MapleDock.Core.OpenApi;
using Microsoft.Extensions.Caching.Memory;

namespace MapleDock.Web;

/// <summary>브라우저에 줄 답. 성공이면 넥슨의 본문을 gzip 으로 줄인 것이(닉네임으로 찾은 것은 ocid 를 봉한 것), 실패면 이름과 까닭이 있다. 이름이 OPENAPI 로 시작하지 않는 것은 우리가 정한 것이고, 화면이 까닭을 그대로 보인다(nexon.js).</summary>
internal sealed record LookupAnswer(int Status, string Name = "", string Message = "")
{
    private const string Visitor = "VISITOR_LIMIT", Shared = "SHARED_LIMIT";

    /// <summary>그 방문자가 1분에 너무 많이 불렀다.</summary>
    public static readonly LookupAnswer MinuteLimit = OverLimit(Visitor, "짧은 시간에 너무 많이 조회했습니다. 1분 뒤에 다시 시도하거나 내 API 키를 넣어 주세요.");

    /// <summary>그 방문자가 오늘 넥슨을 부를 수 있는 만큼 불렀다.</summary>
    public static readonly LookupAnswer DayLimit = OverLimit(Visitor, "키 없이 볼 수 있는 하루 몫을 다 썼습니다. 내일 다시 오거나 내 API 키를 넣어 주세요.");

    /// <summary>그 방문자가 없는 닉네임을 너무 많이 찾았다.</summary>
    public static readonly LookupAnswer SearchLimit = OverLimit(Visitor, $"없는 닉네임을 {LookupLimits.UnknownPerHour}번 찾아 찾기를 멈췄습니다. 한 시간 안에 다시 풀리고, 이미 추가한 캐릭터는 그대로 볼 수 있습니다. 바로 찾으려면 내 API 키를 넣어 주세요.");

    /// <summary>모두 함께 쓰는 한 시간의 몫을 다 썼다.</summary>
    public static readonly LookupAnswer SharedHourLimit = OverLimit(Shared, "키 없이 보는 사람들이 함께 쓰는 한 시간 몫을 다 썼습니다. 한 시간 안에 다시 풀립니다. 바로 보려면 내 API 키를 넣어 주세요.");

    /// <summary>모두 함께 쓰는 오늘의 몫을 다 썼다.</summary>
    public static readonly LookupAnswer SharedDayLimit = OverLimit(Shared, "키 없이 보는 사람들이 함께 쓰는 하루 몫을 다 썼습니다. 내일 다시 오거나 내 API 키를 넣어 주세요.");

    /// <summary>줄이 길거나 넥슨이 호출량 초과로 거절했다. 곧 풀리므로 넥슨의 코드를 그대로 써서, 브라우저가 조금 뒤 다시 부르게 한다.</summary>
    public static readonly LookupAnswer Busy = OverLimit("OPENAPI00007", "호출량을 넘었습니다.");

    /// <summary>넥슨이 기본 키를 거절했다. 넥슨의 코드를 넘기면 방문자가 자기 키가 틀린 줄 안다.</summary>
    public static readonly LookupAnswer Unavailable = new(StatusCodes.Status503ServiceUnavailable, "LOOKUP_UNAVAILABLE", "지금은 키 없이 볼 수 없습니다. 잠시 뒤 다시 시도하거나 내 API 키를 넣어 주세요.");

    /// <summary>넥슨에 닿지 못했거나 알 수 없는 답이 왔다.</summary>
    public static readonly LookupAnswer Failed = new(StatusCodes.Status502BadGateway, "LOOKUP_FAILED", "넥슨에서 받지 못했습니다. 잠시 뒤 다시 시도해 주세요.");

    /// <summary>대신 불러 주지 않는 경로다.</summary>
    public static readonly LookupAnswer NotAllowed = new(StatusCodes.Status404NotFound, "LOOKUP_NOT_ALLOWED", "내 API 키가 있어야 볼 수 있습니다.");

    /// <summary>다른 사이트에서 불렀다. 우리 화면에서 불렀는데도 이것이면 16.4 전의 Safari 다.</summary>
    public static readonly LookupAnswer NotOurs = new(StatusCodes.Status403Forbidden, "LOOKUP_NOT_ALLOWED", "이 브라우저에서는 키 없이 볼 수 없습니다. 내 API 키를 넣어 주세요.");

    /// <summary>쿼리가 맞지 않는다. 넥슨에 물어도 이렇게 답한다.</summary>
    public static readonly LookupAnswer Invalid = new(StatusCodes.Status400BadRequest, "OPENAPI00004", "쿼리가 올바르지 않습니다.");

    /// <summary>이 서버가 준 ocid 가 아니거나, 그것을 준 뒤에 기본 키를 바꿨다. 넥슨에는 묻지 않는다. 화면을 새로 열면 닉네임으로 다시 찾는다.</summary>
    public static readonly LookupAnswer Outdated = new(StatusCodes.Status400BadRequest, "LOOKUP_OUTDATED", "캐릭터를 다시 찾아야 합니다. 페이지를 새로고침한 뒤 다시 열어 주세요.");

    private static LookupAnswer OverLimit(string name, string message) => new(StatusCodes.Status429TooManyRequests, name, message);

    public byte[] Compressed { get; init; } = [];

    /// <summary>넥슨에서 받은 때. 저장해 둔 것을 방금 받은 것처럼 보이지 않게 함께 알린다.</summary>
    public DateTimeOffset ReceivedAt { get; init; }

    /// <summary>없는 닉네임이다. 닉네임으로 찾은 답에서만 뜻이 있다.</summary>
    public bool IsUnknown => Name is "OPENAPI00003" or "OPENAPI00004";
}

/// <summary>
/// 키 없는 방문자의 넥슨 호출을 서버의 기본 키로 대신한다. 받은 것은 메모리에만 10분 두고, 주소와 방문자는 로그에 남기지 않는다.
/// Core 의 OpenApiClient 는 넥슨의 오류를 종류로만 알리고 다시 부르며, CallLimiter 는 줄이 길어도 거절하지 않고, HttpTransport 는 16MB 와 15초까지 기다려 쓰지 않는다.
/// </summary>
internal sealed partial class Lookup(ApiKey key, Uri nexon, LookupLimits limits, TimeProvider time) : IDisposable
{
    /// <summary>줄 서는 시간(<see cref="LookupLimits.MaxWait"/>)을 더해도 브라우저가 끊는 15초보다 짧게 둔다.</summary>
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(8);

    /// <summary>이보다 크면 받아도 조각으로 그리지 못한다.</summary>
    public const int MaxResponse = Fragments.MaxBody;

    /// <summary>장비 시험 자료가 250KB 에서 10KB 로 준다. 한 시간 몫(100건)을 넉넉히 넘는다.</summary>
    public const int MaxSaved = 32 * 1024 * 1024;

    /// <summary>본문 말고 하나를 두는 데 드는 메모리의 어림.</summary>
    private const int SavedOverhead = 512;

    /// <summary>그 안에 여럿이 같은 캐릭터를 봐도 한 번만 부른다. 화면의 새로고침도 이때부터 다시 부른다(nexon.js 의 updateMinutes).</summary>
    private static readonly TimeSpan SavedFor = TimeSpan.FromMinutes(10);

    /// <summary>없는 닉네임을 되풀이해 부르지 못하게 한다. 방금 만든 캐릭터는 곧 찾아진다.</summary>
    private static readonly TimeSpan UnknownFor = TimeSpan.FromMinutes(1);

    /// <summary>IHttpClientFactory 로 만들면 부른 주소(닉네임, ocid)를 로그에 적으므로 직접 만든다. 키가 다른 주소로 넘어가지 않게 리다이렉트를 따라가지 않는다.</summary>
    private readonly HttpClient client = new(new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false })
    {
        BaseAddress = nexon,
        Timeout = Timeout,
        MaxResponseContentBufferSize = MaxResponse,
    };

    public OcidSeal Seal { get; } = new(key);

    private readonly MemoryCache saved = new(new MemoryCacheOptions { SizeLimit = MaxSaved, Clock = new Clock(time) });

    /// <summary>부르고 있는 것. 같은 것을 또 부르면 함께 기다린다.</summary>
    private readonly Dictionary<string, Task<LookupAnswer>> calling = [];
    private readonly Lock gate = new();

    public async Task<LookupAnswer> GetAsync(string address, IPAddress visitor)
    {
        if (!limits.TryAsk(visitor)) return LookupAnswer.MinuteLimit;
        var isSearch = IsSearch(address);
        var isCaller = false;
        Task<LookupAnswer>? call;
        lock (gate)
        {
            if (!calling.TryGetValue(address, out call))
            {
                if (saved.TryGetValue(address, out LookupAnswer? answer)) call = Task.FromResult(answer!);
                else if (limits.TryCall(visitor, isSearch, out var wait) is { } refused) return refused;
                else
                {
                    isCaller = true;
                    // 먼저 부른 사람이 떠나도 함께 기다리는 사람이 받게, 누구의 요청에도 묶지 않는다.
                    calling[address] = call = Task.Run(() => CallAsync(address, wait));
                }
            }
        }
        var result = await call;
        if (isSearch && isCaller && !result.IsUnknown) limits.CountFound(visitor);
        else if (isSearch && !isCaller && result.IsUnknown) limits.CountUnknown(visitor);
        return result;
    }

    /// <summary>받은 뒤 지난 시간.</summary>
    public TimeSpan AgeOf(LookupAnswer answer) => time.GetUtcNow() - answer.ReceivedAt;

    private static bool IsSearch(string address) => address.StartsWith($"{LookupAddress.CharacterId}?", StringComparison.Ordinal);

    private async Task<LookupAnswer> CallAsync(string address, TimeSpan wait)
    {
        try
        {
            await Task.Delay(wait);
            var answer = await SendAsync(address);
            var isUnknown = IsSearch(address) && answer.IsUnknown;
            if (answer.Status == StatusCodes.Status200OK || isUnknown)
            {
                saved.Set(address, answer, new MemoryCacheEntryOptions { Size = answer.Compressed.Length + SavedOverhead, AbsoluteExpirationRelativeToNow = isUnknown ? UnknownFor : SavedFor });
            }
            return answer;
        }
        finally
        {
            lock (gate) calling.Remove(address);
        }
    }

    private async Task<LookupAnswer> SendAsync(string address)
    {
        int status;
        byte[] body;
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, address);
            request.Headers.Add("x-nxopen-api-key", key.Value);
            request.Headers.Add("accept", "application/json");
            using var response = await client.SendAsync(request);
            (status, body) = ((int)response.StatusCode, await response.Content.ReadAsByteArrayAsync());
        }
        // 닿지 못했거나, 너무 크거나, 시간을 넘겼다.
        catch (Exception error) when (error is HttpRequestException or OperationCanceledException)
        {
            return LookupAnswer.Failed;
        }
        if (status == StatusCodes.Status200OK)
        {
            if (IsSearch(address)) body = Sealed(body);
            return JsonReading.IsObject(body) ? new(status) { Compressed = Compress(body), ReceivedAt = time.GetUtcNow() } : LookupAnswer.Failed;
        }

        var name = JsonReading.ParseOrDefault(body, json => json.OptionalObject("error")?.OptionalText("name"));
        if (name == "OPENAPI00005" || status is StatusCodes.Status401Unauthorized or StatusCodes.Status403Forbidden) return LookupAnswer.Unavailable;
        if (name == LookupAnswer.Busy.Name || status == StatusCodes.Status429TooManyRequests)
        {
            limits.Hold();
            return LookupAnswer.Busy;
        }
        // 넥슨이 적은 글은 넘기지 않는다. 화면은 코드만 보고, 무엇이 들어 있을지 모른다.
        return status >= 400 && name is not null && NexonCode().IsMatch(name) ? new(status, name, "넥슨이 거절했습니다.") : LookupAnswer.Failed;
    }

    /// <summary>닉네임으로 찾은 답. ocid 를 봉하고 나머지는 버린다. ocid 가 없으면 비운다.</summary>
    private byte[] Sealed(byte[] body) => JsonReading.ParseOrDefault(body, json => json.OptionalText("ocid")) is { Length: > 0 } ocid
        ? JsonSerializer.SerializeToUtf8Bytes(new { ocid = Seal.Seal(ocid) })
        : [];

    private static byte[] Compress(byte[] body)
    {
        using var compressed = new MemoryStream();
        using (var gzip = new GZipStream(compressed, CompressionLevel.Optimal)) gzip.Write(body);
        return compressed.ToArray();
    }

    public void Dispose()
    {
        client.Dispose();
        saved.Dispose();
    }

    [GeneratedRegex(@"\AOPENAPI[0-9]{5}\z")]
    private static partial Regex NexonCode();

    private sealed class Clock(TimeProvider time) : Microsoft.Extensions.Internal.ISystemClock
    {
        public DateTimeOffset UtcNow => time.GetUtcNow();
    }
}

internal static class LookupEndpoint
{
    /// <summary>기본 키가 없으면 더하지 않는다. 그러면 /nexon 은 없는 주소이고 화면도 키를 넣는 것뿐이다.</summary>
    public static void AddLookup(this WebApplicationBuilder builder)
    {
        var settings = builder.Configuration.GetSection("DefaultKey");
        if (ApiKey.Parse(settings["ApiKey"] ?? "") is not { } key) return;
        var limits = new CallLimits(settings.GetValue("PerSecond", CallLimits.Development.PerSecond), settings.GetValue("PerDay", CallLimits.Development.PerDay));
        // 시험에서 가짜 서버로 바꾼다. 끝의 / 까지 적어야 그 아래의 주소가 된다.
        var nexon = new Uri(settings["Address"] ?? $"{NexonImage.Origin}/maplestory/v1/");
        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddSingleton(services =>
        {
            var time = services.GetRequiredService<TimeProvider>();
            return new Lookup(key, nexon, new LookupLimits(limits, time), time);
        });
    }

    public static void MapLookup(this IEndpointRouteBuilder app, Lookup lookup) => app.MapGet("/nexon/{**path}", async (HttpContext context, string? path) =>
        await SendAsync(context, await AnswerAsync(context, path ?? "", lookup), lookup));

    private static async Task<LookupAnswer> AnswerAsync(HttpContext context, string path, Lookup lookup)
    {
        if (!IsOurs(context.Request.Headers)) return LookupAnswer.NotOurs;
        if (!LookupAddress.IsAllowed(path)) return LookupAnswer.NotAllowed;
        if (LookupAddress.Read(path, context.Request.Query, lookup.Seal, out var address) is { } refused) return refused;
        return await lookup.GetAsync(address, LookupLimits.VisitorOf(context));
    }

    /// <summary>
    /// 우리 화면이나 데스크톱 앱이 불렀는가. Sec-Fetch-Site 는 브라우저가 붙여 다른 사이트의 화면이 바꾸지 못한다. 16.4 전의 Safari 는 붙이지 않아 거절된다.
    /// 앱은 브라우저가 아니어서 제 머리글을 붙인다. 다른 사이트의 화면이 이것을 붙이려면 브라우저가 서버에 먼저 묻는데, 허락하지 않으므로 오지 못한다.
    /// 브라우저가 아닌 프로그램은 둘 다 흉내 낼 수 있다. 그것은 방문자마다의 한도와 모두의 한도가 막는다.
    /// </summary>
    private static bool IsOurs(IHeaderDictionary headers) =>
        headers.TryGetValue("Sec-Fetch-Site", out var site) ? site == "same-origin" : headers.ContainsKey(KeylessLookup.AppHeader);

    private static async Task SendAsync(HttpContext context, LookupAnswer answer, Lookup lookup)
    {
        var response = context.Response;
        // 다시 부르지 않게 하는 것은 서버의 저장이 맡는다. 함께 쓰는 컴퓨터에 누구를 찾았는지 남기지 않는다.
        response.Headers.CacheControl = "no-store";
        response.StatusCode = answer.Status;
        if (answer.Status != StatusCodes.Status200OK)
        {
            await response.WriteAsJsonAsync(new { error = new { name = answer.Name, message = answer.Message } }, context.RequestAborted);
            return;
        }
        response.ContentType = "application/json";
        response.Headers.Age = ((int)lookup.AgeOf(answer).TotalSeconds).ToString(CultureInfo.InvariantCulture);
        if (context.Request.Headers.AcceptEncoding.ToString().Contains("gzip", StringComparison.OrdinalIgnoreCase))
        {
            // 줄여 둔 것을 그대로 보낸다.
            response.Headers.ContentEncoding = "gzip";
            await response.Body.WriteAsync(answer.Compressed, context.RequestAborted);
            return;
        }
        await using var body = new GZipStream(new MemoryStream(answer.Compressed), CompressionMode.Decompress);
        await body.CopyToAsync(response.Body, context.RequestAborted);
    }
}
