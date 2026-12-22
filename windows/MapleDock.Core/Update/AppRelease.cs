using System.Text.RegularExpressions;

namespace MapleDock.Core.Update;

/// <summary>내려받을 수 있는 릴리스.</summary>
public sealed partial record AppRelease
{
    private const string Pages = "https://github.com/ideyedi/maple-dock/releases/";

    private AppRelease(string tag, Version version, Uri page) => (Tag, Version, Page) = (tag, version, page);

    public string Tag { get; }
    public Version Version { get; }
    public Uri Page { get; }

    /// <summary>태그가 "v1.2.3" 형식이 아니거나 이 리포의 릴리스 페이지가 아니면 null.</summary>
    public static AppRelease? Parse(string tag, string page)
    {
        // Uri 는 주소 안의 ".." 를 풀어 주므로 푼 뒤의 주소로도 확인한다.
        if (!TagFormat().IsMatch(tag) || !Version.TryParse(tag[1..], out var version)
            || !page.StartsWith(Pages, StringComparison.Ordinal)
            || !Uri.TryCreate(page, UriKind.Absolute, out var address)
            || !address.AbsoluteUri.StartsWith(Pages, StringComparison.Ordinal)
            || Uri.UnescapeDataString(address.AbsolutePath).Split('/').Contains(".."))
        {
            return null;
        }
        return new AppRelease(tag, version, address);
    }

    [GeneratedRegex(@"\Av[0-9]+\.[0-9]+\.[0-9]+\z")]
    private static partial Regex TagFormat();
}
