namespace MapleDock.Web;

internal static class SecurityHeaders
{
    /// <summary>직업 그림(MapleImage.cs)과 보스 얼굴을 자를 공지 그림(faces.js)이 있는 메이플스토리 홈페이지.</summary>
    private const string Homepage = "https://lwi.nexon.com";

    /// <summary>키를 다루는 화면이라 스크립트는 우리 파일만 돌고, 우리 서버와 넥슨 말고는 어디에도 접속하지 못하게 한다. 'wasm-unsafe-eval' 은 캡처의 글자를 읽는 인식기(wwwroot/ocr)가 쓰며, 스크립트의 eval 은 여전히 막힌다.</summary>
    private const string ContentSecurityPolicy =
        $"default-src 'none'; script-src 'self' 'wasm-unsafe-eval'; style-src 'self'; font-src 'self'; connect-src 'self' {NexonImage.Origin} {Homepage}; "
        + $"img-src 'self' {NexonImage.Origin} https://ssl.nexon.com {Homepage}; form-action 'none'; base-uri 'none'; frame-ancestors 'none'";

    public static void UseSecurityHeaders(this WebApplication app) => app.Use((context, next) =>
    {
        var headers = context.Response.Headers;
        headers.ContentSecurityPolicy = ContentSecurityPolicy;
        headers.XContentTypeOptions = "nosniff";
        headers["Referrer-Policy"] = "no-referrer";
        return next(context);
    });
}
