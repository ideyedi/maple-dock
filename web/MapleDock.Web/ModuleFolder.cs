using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Components;

namespace MapleDock.Web;

/// <summary>
/// 모듈은 서로 "./nexon.js" 처럼 부르므로 파일 이름에 지문을 붙일 수 없다. 대신 `/m/지문/` 이라는 없는 폴더에 있는 것처럼 준다.
/// 그 안에서 부르는 모듈도 같은 폴더의 것이 되어 모두 오래 두고 쓰고, 새로고침할 때마다 하나하나 바뀌었는지 묻지 않는다.
/// </summary>
internal static class ModuleFolder
{
    private const string Root = "/m/";

    /// <summary>모듈이 하나라도 바뀌면 달라진다. 첫 화면의 script 와 modulepreload 에 붙인다.</summary>
    public static string Of(ResourceAssetCollection assets)
    {
        // 파일마다 지문이 붙은 이름이 있다.
        var names = assets.Select(asset => asset.Url).Where(url => url.EndsWith(".js", StringComparison.Ordinal)).Order(StringComparer.Ordinal);
        return $"m/{Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n', names))))[..16]}/";
    }

    /// <summary>주소에서 폴더를 떼고 찾는다. 배포한 뒤에 옛 폴더를 부르면 지금 것을 주되 오래 두지 못하게 한다.</summary>
    public static void UseModuleFolder(this WebApplication app, string current)
    {
        app.Use((context, next) =>
        {
            var path = context.Request.Path.Value!;
            if (path.StartsWith(Root, StringComparison.Ordinal) && path.EndsWith(".js", StringComparison.Ordinal) && path.IndexOf('/', Root.Length) is > 3 and var end && path.LastIndexOf('/') == end)
            {
                context.Request.Path = path[end..];
                // 개발할 때는 파일을 고쳐도 지문이 그대로다.
                if (path[1..(end + 1)] == current && !app.Environment.IsDevelopment())
                {
                    context.Response.OnStarting(() =>
                    {
                        if (context.Response.StatusCode is StatusCodes.Status200OK or StatusCodes.Status304NotModified) context.Response.Headers.CacheControl = "max-age=31536000, immutable";
                        return Task.CompletedTask;
                    });
                }
            }
            return next(context);
        });
        // 부르지 않으면 맨 앞에 저절로 놓여, 폴더를 떼기 전의 주소로 찾는다.
        app.UseRouting();
    }
}
