namespace MapleDock.Web;

internal static class SecurityHeaders
{
    /// <summary>월드와 직업 그림이 있는 메이플스토리 홈페이지(MapleImage.cs).</summary>
    private const string HomepageImages = "https://ssl.nexon.com https://lwi.nexon.com";

    /// <summary>키를 다루는 화면이라 스크립트는 우리 파일만 돌고, 우리 서버와 넥슨 말고는 어디에도 접속하지 못하게 한다.</summary>
    private const string ContentSecurityPolicy =
        $"default-src 'none'; script-src 'self'; style-src 'self'; font-src 'self'; connect-src 'self' {NexonImage.Origin}; "
        + $"img-src 'self' {NexonImage.Origin} {HomepageImages}; form-action 'none'; base-uri 'none'; frame-ancestors 'none'";

    public static void UseSecurityHeaders(this WebApplication app) => app.Use((context, next) =>
    {
        var headers = context.Response.Headers;
        headers.ContentSecurityPolicy = ContentSecurityPolicy;
        headers.XContentTypeOptions = "nosniff";
        headers["Referrer-Policy"] = "no-referrer";
        return next(context);
    });
}
