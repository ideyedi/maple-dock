using System.Buffers;
using System.Runtime.InteropServices;
using System.Text.Json;
using MapleDock.Core.Models;
using MapleDock.Web.Components;
using Microsoft.AspNetCore.Http.HttpResults;
using Endpoint = MapleDock.Core.OpenApi.Endpoint;

namespace MapleDock.Web;

/// <summary>브라우저가 넥슨에서 받은 응답을 HTML 조각으로 그려 준다. 받은 것은 저장하지도 로그에 남기지도 않는다.</summary>
internal static class Fragments
{
    /// <summary>장비 응답이 가장 크다. 100벌(착용 25 + 프리셋 25씩 셋)이 든 시험 자료가 250KB 라, 설명이 긴 장비까지 보아 네 배로 둔다.</summary>
    public const int MaxBody = 1024 * 1024;

    /// <summary>빈 항목 `{}` 도 하나하나 장비로 풀려, 크기만 막으면 1MiB 가 수백 MB 로 불어난다. 같은 시험 자료에는 700개쯤 있다.</summary>
    public const int MaxObjects = 5000;

    public static void MapFragments(this WebApplication app)
    {
        app.MapPost("/fragments/characters", (HttpRequest request) => RenderAsync(request, body =>
            new RazorComponentResult<CharacterPicker>(new { List = Endpoint.CharacterList.Decode(body) })));

        app.MapPost("/fragments/character", (HttpRequest request) => RenderAsync(request, body =>
        {
            var responses = JsonSerializer.Deserialize<CharacterResponses>(body, JsonSerializerOptions.Web) ?? throw new JsonException();
            return new RazorComponentResult<CharacterView>(new
            {
                Basic = Decode(CharacterResource.Basic, responses.Basic),
                Stat = Decode(CharacterResource.Stat, responses.Stat),
                Gear = Decode(CharacterResource.ItemEquipment, responses.ItemEquipment),
            });
        }));
    }

    private static async Task<IResult> RenderAsync(HttpRequest request, Func<byte[], IResult> render)
    {
        request.HttpContext.Response.Headers.CacheControl = "no-store";
        // 다른 사이트가 폼으로 보낼 수 없는 형식만 받는다.
        if (!request.HasJsonContentType()) return Refuse(StatusCodes.Status415UnsupportedMediaType, "JSON 만 받습니다.");

        if (await ReadBodyAsync(request) is not { } body || body.AsSpan().Count((byte)'{') > MaxObjects) return Refuse(StatusCodes.Status413PayloadTooLarge, "응답이 너무 큽니다.");
        try
        {
            return render(body);
        }
        catch (JsonException)
        {
            return Refuse(StatusCodes.Status400BadRequest, "응답을 해석하지 못했습니다.");
        }
    }

    /// <summary>길이를 알리지 않고 보내기도 하므로 읽으면서도 센다. 너무 크면 null.</summary>
    private static async Task<byte[]?> ReadBodyAsync(HttpRequest request)
    {
        if (request.ContentLength > MaxBody) return null;
        var read = await request.BodyReader.ReadAtLeastAsync(MaxBody + 1, request.HttpContext.RequestAborted);
        var body = read.Buffer.Length > MaxBody ? null : read.Buffer.ToArray();
        request.BodyReader.AdvanceTo(read.Buffer.End);
        return body;
    }

    private static IResult Refuse(int status, string reason) => Results.Text(reason, statusCode: status);

    /// <summary>식별자는 요청 주소를 만들 때만 쓰여 비워 둔다.</summary>
    private static T Decode<T>(CharacterResource<T> resource, JsonElement response) =>
        Endpoint.Character(resource, "").Decode(JsonMarshal.GetRawUtf8Value(response).ToArray());

    /// <summary>캐릭터 하나를 그리는 데 드는 넥슨 응답.</summary>
    private sealed class CharacterResponses
    {
        public required JsonElement Basic { get; init; }
        public required JsonElement Stat { get; init; }
        public required JsonElement ItemEquipment { get; init; }
    }
}
