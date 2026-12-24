using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc.Testing;

namespace MapleDock.Web.Tests;

/// <summary>조각을 받아 보는 시험의 밑바탕. 탭마다 이것을 잇는 시험 파일을 둔다.</summary>
public abstract class FragmentTests(WebApplicationFactory<Program> factory) : IClassFixture<WebApplicationFactory<Program>>
{
    protected readonly HttpClient client = factory.CreateClient();

    protected static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    protected static string Fixture(string name) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", Path.HasExtension(name) ? name : $"{name}.json"));

    /// <summary>브라우저가 보내는 모양. 기본 정보는 모든 탭이 보내므로, 넘기지 않으면 시험 자료의 것을 넣는다.</summary>
    protected static string Responses(params (string Name, string Response)[] received)
    {
        var responses = new Dictionary<string, string> { ["basic"] = Fixture("basic") };
        foreach (var (name, response) in received) responses[name] = response;
        return $"{{{string.Join(',', responses.Select(response => $"\"{response.Key}\":{response.Value}"))}}}";
    }

    protected static List<string> Values(string html, string pattern) => [.. Regex.Matches(html, pattern).Select(match => match.Groups[1].Value)];

    protected async Task<(HttpResponseMessage Response, string Text)> Post(string fragment, HttpContent content)
    {
        var response = await client.PostAsync($"/fragments/{fragment}", content, Cancellation);
        return (response, WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync(Cancellation)));
    }

    protected Task<(HttpResponseMessage Response, string Text)> Post(string fragment, string json) =>
        Post(fragment, new StringContent(json, Encoding.UTF8, "application/json"));

    /// <summary>CSP 가 막는 것.</summary>
    protected const string InlineCode = "<(script(?![^>]*src=)|style)|\\sstyle=|\\son[a-z]+=";
}
