namespace MapleDock.Core.Models;

/// <summary>세팅 탭에 보일 것. 받지 못한 자료는 null 이다.</summary>
public sealed record Loadout(HyperStat? HyperStat, Ability? Ability, SetEffect? SetEffect)
{
    public const string LoadingText = "세팅을 불러오는 중";
    public const string NotLoadedText = "아직 불러온 세팅이 없습니다";
    public const string EmptyText = "하이퍼스탯, 어빌리티, 세트 효과가 비어 있습니다";

    public const string NoHyperStat = "올린 하이퍼스탯이 없습니다";
    public const string NoAbility = "어빌리티가 없습니다";
    public const string NoSetEffect = "세트 효과가 없습니다";

    /// <summary>하나라도 보일 것이 있는가. 없으면 안내만 보인다.</summary>
    public bool HasContent => HyperStat is { IsEmpty: false } || Ability is { IsEmpty: false } || SetEffect is { IsEmpty: false };

    public bool IsComplete => Missing.Count == 0;

    /// <summary>받지 못한 자료의 이름을 적은 알림. 다 받았으면 null.</summary>
    public string? MissingText => IsComplete ? null : $"받지 못한 자료: {string.Join(", ", Missing)}";

    /// <summary>"하이퍼스탯 2번 · 어빌리티 1번 적용 중". 모르는 번호는 빼고, 둘 다 모르면 null.</summary>
    public string? ActiveText
    {
        get
        {
            List<string> parts =
            [
                .. HyperStat?.ActivePreset is { } hyper ? [$"하이퍼스탯 {hyper}번"] : (string[])[],
                .. Ability?.ActivePreset is { } ability ? [$"어빌리티 {ability}번"] : (string[])[],
            ];
            return parts.Count == 0 ? null : $"{string.Join(" · ", parts)} 적용 중";
        }
    }

    private List<string> Missing =>
    [
        .. new (object? Value, string Name)[] { (HyperStat, "하이퍼스탯"), (Ability, "어빌리티"), (SetEffect, "세트 효과") }
            .Where(entry => entry.Value is null).Select(entry => entry.Name),
    ];
}
