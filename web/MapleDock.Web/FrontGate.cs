using System.Security.Cryptography;
using System.Text;

namespace MapleDock.Web;

/// <summary>앞단(web/edge)을 거친 요청만 받는다. Front:Secret 이 없으면 아무나 받는다.</summary>
internal static class FrontGate
{
    /// <summary>worker.js 가 붙이는 머리글.</summary>
    public const string Secret = "X-Front-Secret", Visitor = "X-Front-Visitor";

    public const int MinSecret = 32;

    public static void UseFrontGate(this WebApplication app)
    {
        // 빈 값도 짧은 것으로 본다. 잠근 줄 알고 열어 두지 않게 한다.
        if (app.Configuration["Front:Secret"] is not { } text) return;
        if (text.Length < MinSecret) throw new InvalidOperationException($"Front:Secret 이 {MinSecret}자보다 짧습니다.");
        var secret = Encoding.UTF8.GetBytes(text);
        app.Use((context, next) =>
        {
            var headers = context.Request.Headers;
            if (!CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(headers[Secret].ToString()), secret))
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                return Task.CompletedTask;
            }
            // 앞단을 거치면 Cloud Run 이 본 주소는 방문자가 아니라 Cloudflare 의 것이다. 앞단이 적지 않았으면 비워, 알 수 없는 방문자로 센다.
            headers["X-Forwarded-For"] = headers[Visitor].ToString();
            return next(context);
        });
    }
}
