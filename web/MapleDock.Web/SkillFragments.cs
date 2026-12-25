using System.Text.Json;
using MapleDock.Core.Models;
using MapleDock.Core.OpenApi;
using MapleDock.Core.Sync;
using MapleDock.Web.Components;
using Microsoft.AspNetCore.Http.HttpResults;
using Endpoint = MapleDock.Core.OpenApi.Endpoint;

namespace MapleDock.Web;

/// <summary>스킬 탭의 조각. 응답 열둘이 따로 오므로 껍데기를 먼저 그리고, 묶음은 그때까지 온 것을 한 번에 그린다.</summary>
internal static class SkillFragments
{
    /// <summary>자리의 이름. 넥슨을 부르는 순서다.</summary>
    public static readonly IReadOnlyList<string> Resources = [.. SnapshotLoader.AllSkillGradeKeys.Select(grade => $"skill-{grade}"), "link-skill"];

    /// <summary>한 번에 그리는 스킬 수. 열두 묶음을 모두 합쳐 이백을 넘지 않는다.</summary>
    public const int MaxSkills = 2 * Fragments.MaxItems;

    public static void MapSkillFragments(this IEndpointRouteBuilder app)
    {
        app.MapPost("/fragments/skills", (HttpRequest request) => Fragments.RenderAsync(request, body =>
            new RazorComponentResult<SkillsPage>(new { Basic = Fragments.Decode(CharacterResource.Basic, Fragments.CharacterResponses.Read(body).Basic) })));

        // 본문은 자리의 이름마다 넥슨 응답이다. 풀리지 않는 것은 빼고 그려, 하나 때문에 나머지를 버리지 않는다.
        app.MapPost("/fragments/skill-groups", (HttpRequest request) => Fragments.RenderAsync(request, body =>
        {
            var responses = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(body) ?? throw new JsonException();
            var groups = new List<(string Resource, string Title, IReadOnlyList<Skill> Skills)>();
            foreach (var (resource, response) in responses)
            {
                if (Read(resource, response) is var (title, skills)) groups.Add((resource, title, skills));
            }
            return groups.Sum(group => group.Skills.Count) > MaxSkills ? Fragments.RefuseTooLarge() : new RazorComponentResult<SkillGroups>(new { Groups = groups });
        }));
    }

    private static (string Title, IReadOnlyList<Skill> Skills)? Read(string resource, JsonElement response)
    {
        if (resource == "link-skill")
        {
            return Fragments.DecodeReadable(CharacterResource.LinkSkills, response, resource, []) is { } links
                ? ("링크 스킬", [.. new[] { links.Own }.OfType<Skill>(), .. links.Received]) : null;
        }
        var grade = SnapshotLoader.AllSkillGradeKeys.FirstOrDefault(grade => resource == $"skill-{grade}") ?? throw new JsonException();
        return Fragments.DecodeReadable(CharacterResource.Skills(grade), response, resource, []) is { } own
            ? (Title(grade), [.. own.Skills.Where(skill => skill.Level > 0)]) : null;
    }

    /// <summary>데스크톱의 SkillsModel.TitleForGradeKey 와 같다.</summary>
    internal static string Title(string grade) => grade switch
    {
        "hyperactive" => "하이퍼 액티브",
        "hyperpassive" => "하이퍼 패시브",
        _ => $"{grade}차 스킬",
    };

    /// <summary>묶음을 고르는 버튼의 글자. 데스크톱의 SkillsModel.ShortTitleForTitle 과 같다.</summary>
    internal static string ShortTitle(string title) => title switch
    {
        "하이퍼 액티브" => "하이퍼A",
        "하이퍼 패시브" => "하이퍼P",
        _ => title.Replace(" 스킬", ""),
    };
}
