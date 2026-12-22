using System.Text.Json;
using System.Text.Json.Serialization;

namespace MapleDock.Core.Update;

/// <summary>GitHub 에서 새 버전을 찾는다. 앱 이름 말고는 아무것도 보내지 않는다.</summary>
/// <param name="assetPrefix">이름이 이렇게 시작하는 파일이 붙은 릴리스만 본다.</param>
public sealed partial class ReleaseChecker(string assetPrefix, HttpMessageHandler? handler = null)
{
    private readonly HttpClient client = new(handler ?? new SocketsHttpHandler { UseCookies = false })
    {
        Timeout = TimeSpan.FromSeconds(15),
        MaxResponseContentBufferSize = 8 * 1024 * 1024,
    };

    /// <summary>맞는 릴리스가 없으면 null.</summary>
    public async Task<AppRelease?> LatestAsync()
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "https://api.github.com/repos/ideyedi/maple-dock/releases?per_page=20");
        request.Headers.Add("User-Agent", "MapleDock");
        using var response = await client.SendAsync(request);
        response.EnsureSuccessStatusCode();
        var entries = JsonSerializer.Deserialize(await response.Content.ReadAsByteArrayAsync(), Json.Default.EntryArray) ?? [];
        // 목록은 만든 순서로 오므로 버전으로 고른다.
        return entries
            .Where(entry => !entry.IsDraft && !entry.IsPrerelease && entry.Assets.Any(asset => asset.Name.StartsWith(assetPrefix, StringComparison.Ordinal)))
            .Select(entry => AppRelease.Parse(entry.Tag, entry.Page))
            .OfType<AppRelease>()
            .MaxBy(release => release.Version);
    }

    /// <summary>자동 확인은 기기 날짜로 하루 한 번까지 한다.</summary>
    public static bool IsAutomaticCheckDue(DateOnly? last, DateOnly today) => last != today;

    internal sealed record Entry(
        [property: JsonPropertyName("tag_name"), JsonRequired] string Tag,
        [property: JsonPropertyName("html_url"), JsonRequired] string Page,
        [property: JsonPropertyName("draft"), JsonRequired] bool IsDraft,
        [property: JsonPropertyName("prerelease"), JsonRequired] bool IsPrerelease,
        [property: JsonPropertyName("assets"), JsonRequired] Asset[] Assets);

    internal sealed record Asset([property: JsonPropertyName("name"), JsonRequired] string Name);

    [JsonSourceGenerationOptions(RespectNullableAnnotations = true)]
    [JsonSerializable(typeof(Entry[]))]
    private sealed partial class Json : JsonSerializerContext;
}
