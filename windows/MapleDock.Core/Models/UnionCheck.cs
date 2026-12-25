namespace MapleDock.Core.Models;

/// <param name="FetchedAt">받은 때.</param>
public sealed record UnionPart<T>(T Value, DateTimeOffset FetchedAt);

/// <summary>세팅 탭의 유니온 묶음에 보일 것. 받지 못한 자료는 null 이다.</summary>
public sealed record UnionCheck(UnionPart<Union>? Level, UnionPart<UnionRaider>? Raider, UnionPart<UnionArtifact>? Artifact, UnionPart<UnionChampion>? Champion)
{
    /// <summary>한 번에 받은 것으로 보는 사이. 받은 지 이만큼이 안 된 것은 다시 부르지 않으므로 그만큼은 벌어질 수 있다.</summary>
    private static readonly TimeSpan SameFetch = TimeSpan.FromMinutes(15);

    /// <summary>하나라도 받았는가. 비어 온 것도 받은 것이다.</summary>
    public bool HasContent => Newest is not null;

    /// <summary>마지막으로 받은 때. "12월 25일 14:03 조회". 받은 적이 없으면 null.</summary>
    public string? FetchedText => Newest is { } at ? $"{TimeText(at)} 조회" : null;

    /// <summary>받지 못한 자료의 이름을 적은 알림. 다 받았거나 하나도 받지 않았으면 null.</summary>
    public string? MissingText => HasContent && Parts.Any(part => part.At is null)
        ? $"받지 못한 자료: {string.Join(", ", Parts.Where(part => part.At is null).Select(part => part.Name))}"
        : null;

    /// <summary>이번에는 받지 못해 전에 받은 것을 보이는 자료. 없으면 null.</summary>
    public string? OlderText
    {
        get
        {
            var older = Parts.Where(part => Newest - part.At >= SameFetch).Select(part => $"{part.Name}({TimeText(part.At!.Value)})").ToList();
            return older.Count == 0 ? null : $"전에 받은 자료: {string.Join(", ", older)}";
        }
    }

    private DateTimeOffset? Newest => Parts.Max(part => part.At);

    private (string Name, DateTimeOffset? At)[] Parts =>
        [("유니온 레벨", Level?.FetchedAt), ("유니온 공격대", Raider?.FetchedAt), ("유니온 아티팩트", Artifact?.FetchedAt), ("유니온 챔피언", Champion?.FetchedAt)];

    /// <summary>한국 시각으로 적는다.</summary>
    private static string TimeText(DateTimeOffset at) => $"{at.ToOffset(GameDate.Korea):M월 d일 HH:mm}";
}

/// <summary>유니온 묶음의 글.</summary>
public static class UnionText
{
    public const string Title = "유니온";
    /// <summary>받는 버튼. 누를 때만 부른다.</summary>
    public const string Fetch = "유니온 받기 · 호출 4건";
    public const string Loading = "유니온을 불러오는 중";
    public const string NotLoaded = "버튼을 누르면 유니온 레벨, 스탯, 공격대원 효과, 아티팩트, 챔피언 휘장을 받습니다. 저절로 부르지 않습니다.";

    public const string Stats = "유니온 스탯";
    public const string Members = "공격대원 효과";
    public const string Artifact = "아티팩트 효과";
    public const string Badges = "챔피언 휘장 효과 합계";

    public const string NoStats = "응답에 유니온 스탯이 없습니다";
    public const string NoMembers = "응답에 공격대원 효과가 없습니다";
    public const string NoArtifact = "응답에 아티팩트 효과가 없습니다";
    public const string NoBadges = "응답에 챔피언 휘장 효과가 없습니다";
    internal const string NoLevel = "응답에 유니온 레벨과 등급이 없습니다";
    internal const string UnknownAp = "남은 아티팩트 AP는 응답에 없습니다";
}
