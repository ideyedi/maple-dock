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
    Unexpected,
}

/// <summary>주소에 ocid 가 들어 있어 원래 오류는 싣지 않는다.</summary>
public sealed class OpenApiException(OpenApiFailure failure, int? status = null, string? code = null)
    : Exception($"{failure} {status} {code}".TrimEnd())
{
    public OpenApiFailure Failure { get; } = failure;
    public int? Status { get; } = status;
    public string? Code { get; } = code;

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

    private static string? ReadCode(byte[] body)
    {
        try
        {
            return JsonReading.Parse(body, json => json.OptionalObject("error")?.OptionalText("name"));
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
