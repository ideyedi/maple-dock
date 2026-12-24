namespace MapleDock.Web;

internal static class SecurityHeaders
{
    /// <summary>키를 다루는 화면이라 스크립트는 우리 파일만 돌고, 우리 서버와 넥슨 말고는 어디에도 접속하지 못하게 한다.</summary>
    private const string ContentSecurityPolicy =
        $"default-src 'none'; script-src 'self'; style-src 'self'; connect-src 'self' {NexonImage.Origin}; img-src {NexonImage.Origin}; "
        + "form-action 'none'; base-uri 'none'; frame-ancestors 'none'";

    public static void UseSecurityHeaders(this WebApplication app) => app.Use((context, next) =>
    {
        var headers = context.Response.Headers;
        headers.ContentSecurityPolicy = ContentSecurityPolicy;
        headers.XContentTypeOptions = "nosniff";
        headers["Referrer-Policy"] = "no-referrer";
        return next(context);
    });
}
