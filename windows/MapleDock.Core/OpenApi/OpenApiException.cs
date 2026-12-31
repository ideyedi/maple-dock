using System.Text.Json;
using MapleDock.Core.Models;

namespace MapleDock.Core.OpenApi;

/// <summary>받는 쪽이 다르게 처리해야 하는 단위로만 나눈다.</summary>
public enum OpenApiFailure
{
    InvalidKey,
    InvalidIdentifier,
    InvalidParameter,
    /// <summary>서버가 호출량 초과로 거절했다. 초당 한도인지 일일 한도인지는 구분되지 않는다.</summary>
    CallLimitExceeded,
    /// <summary>앱에 입력한 일일 한도를 다 써서 요청을 보내지 않았다.</summary>
    DailyLimitReached,
    DataNotReady,
    UnderMaintenance,
    /// <summary>200 으로 왔지만 약속한 형식이 아니다.</summary>
    MalformedResponse,
    Network,
    /// <summary>키 없이 볼 때 우리 서버가 거절했다. 까닭은 <see cref="OpenApiException.Reason"/> 에 있다.</summary>
    LookupRefused,
    /// <summary>키 없이 볼 때 다시 찾아야 하는 캐릭터다. 부르는 쪽까지 오지 않고 <see cref="OpenApiClient"/> 가 닉네임으로 다시 찾는다.</summary>
    LookupOutdated,
    /// <summary>내 키로만 받는 것을 키 없이 부르려 했다. 보내지 않았다.</summary>
    KeyRequired,
    Unexpected,
}

/// <summary>주소에 ocid 가 들어 있어 원래 오류는 싣지 않는다.</summary>
public sealed class OpenApiException(OpenApiFailure failure, int? status = null, string? code = null)
    : Exception($"{failure} {status} {code}".TrimEnd())
{
    public OpenApiFailure Failure { get; } = failure;
    public int? Status { get; } = status;
    public string? Code { get; } = code;

    /// <summary>우리 서버가 적은 까닭. 화면에 그대로 보인다. 서버가 적지 않았으면 null.</summary>
    public string? Reason { get; private init; }

    /// <summary>내 키를 넣으면 바로 볼 수 있는 거절이다. 까닭에도 그렇게 적혀 있다.</summary>
    public bool SuggestsKey => Failure == OpenApiFailure.LookupRefused && Code is "VISITOR_LIMIT" or "SHARED_LIMIT" or "LOOKUP_UNAVAILABLE" or "LOOKUP_NOT_ALLOWED";

    /// <summary>까닭이 이보다 길면 우리 서버가 적은 것이 아니다.</summary>
    private const int MaxReason = 200;

    internal static OpenApiException From(int status, byte[] body)
    {
        var code = ReadCode(body);
        return code switch
        {
            "OPENAPI00003" => new(OpenApiFailure.InvalidIdentifier),
            "OPENAPI00004" => new(OpenApiFailure.InvalidParameter),
            "OPENAPI00005" => new(OpenApiFailure.InvalidKey),
            "OPENAPI00007" => new(OpenApiFailure.CallLimitExceeded),
            "OPENAPI00009" => new(OpenApiFailure.DataNotReady),
            "OPENAPI00010" or "OPENAPI00011" => new(OpenApiFailure.UnderMaintenance),
            _ when status == 429 => new(OpenApiFailure.CallLimitExceeded),
            _ => new(OpenApiFailure.Unexpected, status, code),
        };
    }

    /// <summary>우리 서버의 답. 넥슨의 코드는 그대로 오고, 나머지는 서버가 까닭을 적는다.</summary>
    internal static OpenApiException FromLookup(int status, byte[] body)
    {
        var code = ReadError(body, "name");
        if (code == "LOOKUP_OUTDATED") return new(OpenApiFailure.LookupOutdated);
        if (code?.StartsWith("OPENAPI", StringComparison.Ordinal) == true) return From(status, body);
        return new(OpenApiFailure.LookupRefused, status, code) { Reason = code is not null && ReadError(body, "message") is { Length: > 0 and <= MaxReason } reason ? reason : null };
    }

    private static string? ReadCode(byte[] body) => ReadError(body, "name");

    private static string? ReadError(byte[] body, string name)
    {
        try
        {
            return JsonReading.Parse(body, json => json.OptionalObject("error")?.OptionalText(name));
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
