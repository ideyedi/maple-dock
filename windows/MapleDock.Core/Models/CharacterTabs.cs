namespace MapleDock.Core.Models;

/// <summary>묶음 안의 화면 하나.</summary>
/// <param name="Page">화면의 이름. 웹의 data-page 이고, 데스크톱의 CharacterPage 를 소문자로 쓴 것이다.</param>
public sealed record TabPage(string Page, string Title);

/// <summary>캐릭터 화면의 탭 하나. 화면이 둘 이상이면 탭 아래에 고르는 줄을 둔다. 탭을 누르면 그 묶음에서 마지막에 본 화면이 열린다.</summary>
public sealed record TabGroup(string Title, IReadOnlyList<TabPage> Pages)
{
    /// <summary>묶음을 대표하는 화면. 탭의 그림과 처음 열 화면에 쓴다.</summary>
    public string Main => Pages[0].Page;
    public bool HasChoices => Pages.Count > 1;
}

/// <summary>캐릭터 화면의 탭. 데스크톱과 웹이 함께 쓴다.</summary>
public static class CharacterTabs
{
    public static IReadOnlyList<TabGroup> All { get; } =
    [
        new("개요", [new("overview", "개요")]),
        new("장비", [new("equipment", "장비"), new("symbols", "심볼"), new("expiration", "만료")]),
        new("스킬", [new("skills", "스킬"), new("hexa", "HEXA")]),
        new("세팅", [new("loadout", "세팅")]),
        new("성장", [new("growth", "추이"), new("history", "기록")]),
        new("일정", [new("scheduler", "일정")]),
    ];

    /// <summary>그 화면이 든 탭.</summary>
    public static TabGroup Of(string page) => All.First(group => group.Pages.Any(item => item.Page == page));
}
