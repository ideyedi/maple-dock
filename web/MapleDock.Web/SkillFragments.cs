using MapleDock.Core.Models;
using MapleDock.Core.OpenApi;
using MapleDock.Core.Sync;
using MapleDock.Web.Components;
using Microsoft.AspNetCore.Http.HttpResults;
using Endpoint = MapleDock.Core.OpenApi.Endpoint;

namespace MapleDock.Web;

/// <summary>스킬 탭의 조각. 응답 열둘이 하나씩 오므로 껍데기를 먼저 그리고 묶음은 온 것마다 따로 그린다.</summary>
internal static class SkillFragments
{
    /// <summary>자리의 이름이자 조각의 이름. 넥슨을 부르는 순서다.</summary>
    public static readonly IReadOnlyList<string> Resources = [.. SnapshotLoader.AllSkillGradeKeys.Select(grade => $"skill-{grade}"), "link-skill"];

    public static void MapSkillFragments(this IEndpointRouteBuilder app)
    {
        app.MapPost("/fragments/skills", (HttpRequest request) => Fragments.RenderAsync(request, body =>
            new RazorComponentResult<SkillsPage>(new { Basic = Fragments.Decode(CharacterResource.Basic, Fragments.CharacterResponses.Read(body).Basic) })));

        foreach (var grade in SnapshotLoader.AllSkillGradeKeys)
        {
            app.MapPost($"/fragments/skill-{grade}", (HttpRequest request) => Fragments.RenderAsync(request, body =>
                Group(Title(grade), [.. Endpoint.Character(CharacterResource.Skills(grade), "").Decode(body).Skills.Where(skill => skill.Level > 0)])));
        }

        app.MapPost("/fragments/link-skill", (HttpRequest request) => Fragments.RenderAsync(request, body =>
        {
            var links = Endpoint.Character(CharacterResource.LinkSkills, "").Decode(body);
            return Group("링크 스킬", [.. new[] { links.Own }.OfType<Skill>(), .. links.Received]);
        }));
    }

    private static IResult Group(string title, IReadOnlyList<Skill> skills) => skills.Count > Fragments.MaxItems
        ? Fragments.RefuseTooLarge()
        : new RazorComponentResult<SkillGroup>(new { Title = title, Skills = skills });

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
