namespace MapleDock.Web;

/// <summary>캐릭터와 장비의 그림. 방문자의 브라우저가 넥슨에서 바로 받는다.</summary>
internal static class NexonImage
{
    /// <summary>Open API 와 그 응답에 든 그림의 주소. 다른 곳의 그림은 CSP 가 막으므로 그리지 않는다.</summary>
    public const string Origin = "https://open.api.nexon.com";

    public static string? Address(Uri? image) =>
        image?.GetLeftPart(UriPartial.Authority) == Origin ? image.AbsoluteUri : null;
}
