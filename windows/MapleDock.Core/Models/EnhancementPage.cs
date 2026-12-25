using System.Text.Json;

namespace MapleDock.Core.Models;

/// <summary>강화 이력의 종류.</summary>
internal enum EnhancementKind { Starforce, Cube, Potential }

internal static class EnhancementKinds
{
    public static readonly EnhancementKind[] All = [EnhancementKind.Starforce, EnhancementKind.Cube, EnhancementKind.Potential];

    /// <summary>주소와 저장소에 쓰는 이름.</summary>
    public static string Name(this EnhancementKind kind) => kind.ToString().ToLowerInvariant();
}

/// <summary>강화 이력 한 장. 종류마다 목록의 이름만 다르고 나머지 구조는 같다.</summary>
internal sealed record EnhancementPage(
    int Count,
    string? NextCursor,
    IReadOnlyList<StarforceTry> Starforce,
    IReadOnlyList<PotentialTry> Potential)
{
    public IEnumerable<string> Dates => Starforce.Select(item => item.Date).Concat(Potential.Select(item => item.Date));

    // 이력이 없는 날도 건수는 0 으로 온다. 없으면 강화 이력이 아닌 응답이라 0건으로 보면 안 된다.
    // 마지막 장은 null 이나 빈 글자로 온다고 보고 둘 다 끝으로 다룬다.
    public static EnhancementPage Read(JsonElement json) => new(
        json.FlexibleInteger("count") ?? throw new JsonException("count: 값이 없음"),
        json.OptionalText("next_cursor") is { Length: > 0 } cursor ? cursor : null,
        json.OptionalItems("starforce_history", StarforceTry.Read) ?? [],
        json.OptionalItems("cube_history", PotentialTry.Read) ?? json.OptionalItems("potential_history", PotentialTry.Read) ?? []);

    /// <summary>`2026-12-21T17:28:31.000+09:00` 에서 한국 날짜만 남긴다.</summary>
    public static string Day(JsonElement json) => json.Text("date_create") is var text && text.Length > 10 ? text[..10] : text;
}

/// <param name="Scroll">주문서나 특수 재화로 올렸으면 그 이름. 확률이 달라 보통 강화와 섞지 않는다.</param>
internal sealed record StarforceTry(
    string Id, string Date, string Character, int Before, int After, bool IsDestroyed, string? Scroll)
{
    public static StarforceTry Read(JsonElement json) => new(
        json.Text("id"),
        EnhancementPage.Day(json),
        json.OptionalText("character_name") ?? "",
        json.FlexibleInteger("before_starforce_count") ?? 0,
        json.FlexibleInteger("after_starforce_count") ?? 0,
        json.OptionalText("item_upgrade_result") is { } result && result.Contains("파괴") && !result.Contains("방지"),
        json.OptionalText("upgrade_item") is { Length: > 0 } scroll ? scroll : null);
}

/// <param name="Source">쓴 큐브의 이름이거나, 메소로 재설정한 잠재능력의 종류.</param>
internal sealed record PotentialTry(string Id, string Date, string Character, string Source, bool IsGradeUp)
{
    private static readonly string[] Grades = ["레어", "에픽", "유니크", "레전드리"];

    public static PotentialTry Read(JsonElement json) => new(
        json.Text("id"),
        EnhancementPage.Day(json),
        json.OptionalText("character_name") ?? "",
        json.OptionalText("cube_type") is { Length: > 0 } cube ? cube : json.OptionalText("potential_type") is { Length: > 0 } type ? $"{type} 재설정" : "알 수 없음",
        // 3회 재설정은 앞의 옵션이 같은 세 줄로 와서, 등급만 견주면 한 번 오른 것을 여러 번으로 셀 수 있다.
        // 오르지 않은 줄의 결과는 "실패"다(실제 응답). 다른 문구는 확인하지 못해 앞뒤 옵션의 등급을 견준다.
        json.OptionalText("item_upgrade_result") != "실패"
            && (Rose(json, "before_potential_option", "after_potential_option")
                || Rose(json, "before_additional_potential_option", "after_additional_potential_option")));

    private static bool Rose(JsonElement json, string before, string after) =>
        Rank(json, before) is > 0 and var old && Rank(json, after) > old;

    /// <summary>가장 높은 등급의 순서. 등급이 없으면 0.</summary>
    private static int Rank(JsonElement json, string name) =>
        (json.OptionalItems(name, option => Array.IndexOf(Grades, option.OptionalText("grade")) + 1) ?? []).DefaultIfEmpty(0).Max();
}
