using System.Text.Json;
using MapleDock.Core.Models;
using MapleDock.Core.OpenApi;

namespace MapleDock.App.Shared;

internal static class ErrorMessage
{
    private const string Unreadable = "응답을 해석하지 못했습니다.";

    /// <summary>화면에 보일 문구. 원래 오류 내용은 주소나 경로가 섞일 수 있어 보이지 않는다.</summary>
    public static string For(Exception error) => error switch
    {
        OpenApiException api => api.Failure switch
        {
            OpenApiFailure.InvalidKey => "API 키가 올바르지 않습니다. 설정에서 키를 확인해 주세요.",
            OpenApiFailure.InvalidIdentifier or OpenApiFailure.InvalidParameter => "캐릭터를 찾지 못했습니다.",
            OpenApiFailure.CallLimitExceeded => "넥슨 API 호출량을 넘었습니다. 잠시 뒤 다시 시도해 주세요.",
            OpenApiFailure.DailyLimitReached => "설정한 하루 호출 한도를 다 썼습니다.",
            OpenApiFailure.DataNotReady => "데이터가 아직 준비되지 않았습니다. 잠시 뒤 다시 시도해 주세요.",
            OpenApiFailure.UnderMaintenance => "넥슨 점검 중입니다.",
            // 우리 서버에 닿기 전에 막히면 까닭 없이 온다.
            OpenApiFailure.LookupRefused when api is { Reason: null, Status: 429 } => "요청이 몰려 받지 못했습니다. 1분 뒤에 다시 시도해 주세요.",
            OpenApiFailure.LookupRefused or OpenApiFailure.LookupOutdated => api.Reason ?? "키 없이 보는 서버에서 받지 못했습니다. 잠시 뒤 다시 시도해 주세요.",
            OpenApiFailure.KeyRequired => "내 API 키가 있어야 볼 수 있습니다.",
            OpenApiFailure.Network => "네트워크에 연결하지 못했습니다.",
            OpenApiFailure.MalformedResponse => Unreadable,
            _ => $"넥슨 서버 오류입니다({api.Code ?? $"HTTP {api.Status}"}).",
        },
        NoCharacterDataException => "오래 접속하지 않아 넥슨에 정보가 없는 캐릭터입니다.",
        JsonException => Unreadable,
        _ => "처리하지 못했습니다.",
    };
}
