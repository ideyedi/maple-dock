using System.Text.Json;

namespace MapleDock.Core.Models;

/// <summary>강화 이력의 종류.</summary>
internal enum EnhancementKind { Starforce, Cube, Potential, SoulPotential }

internal static class EnhancementKinds
{
    /// <summary>늘 받는 것. 소울 잠재능력은 고른 사람만 받는다.</summary>
    public static readonly EnhancementKind[] Always = [EnhancementKind.Starforce, EnhancementKind.Cube, EnhancementKind.Potential];

    /// <summary>주소와 저장소에 쓰는 이름.</summary>
    public static string Name(this EnhancementKind kind) => kind == EnhancementKind.SoulPotential ? "soul-potential" : kind.ToString().ToLowerInvariant();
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
        json.OptionalItems("cube_history", PotentialTry.Read)
            ?? json.OptionalItems("potential_history", PotentialTry.Read)
            ?? json.OptionalItems("soul_potential_history", PotentialTry.ReadSoul)
            ?? []);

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

/// <param name="Time">`date_create` 그대로. 모두 한국 시각이라 글자로 견주어도 차례가 맞다.</param>
/// <param name="Source">쓴 큐브의 이름이거나, 메소로 재설정한 잠재능력의 종류.</param>
/// <param name="Item">장비의 이름. 오지 않았으면 빈 글자.</param>
/// <param name="Grade">바뀐 옵션의 등급. 없으면 빈 글자.</param>
/// <param name="Stack">지금까지 쌓은 스택. 스택이 없는 큐브에도 0 이 온다.</param>
/// <param name="UnknownResult">소울 잠재능력에서 뜻을 모르는 결과 문구. 온 그대로다.</param>
internal sealed record PotentialTry(
    string Id, string Date, string Time, string Character, string Source, bool IsGradeUp,
    string Item, bool IsAdditional, string Grade, int Stack, string? UnknownResult = null)
{
    private static readonly string[] Grades = ["레어", "에픽", "유니크", "레전드리"];

    public static PotentialTry Read(JsonElement json)
    {
        // 큐브 이력에는 잠재능력의 종류가 없고, 바꾼 쪽의 옵션만 채워 온다(실제 응답).
        var isAdditional = json.OptionalText("potential_type") is { Length: > 0 } kind
            ? kind.Contains("에디셔널")
            : json.OptionalItems("after_additional_potential_option", option => option) is { Count: > 0 };
        var rank = Rank(json, isAdditional ? "after_additional_potential_option" : "after_potential_option");
        return new(
            json.Text("id"),
            EnhancementPage.Day(json),
            json.Text("date_create"),
            json.OptionalText("character_name") ?? "",
            json.OptionalText("cube_type") is { Length: > 0 } cube ? cube : json.OptionalText("potential_type") is { Length: > 0 } type ? $"{type} 재설정" : "알 수 없음",
            // 3회 재설정은 앞의 옵션이 같은 세 줄로 와서, 등급만 견주면 한 번 오른 것을 여러 번으로 셀 수 있다.
            // 오르지 않은 줄의 결과는 "실패"다(실제 응답). 다른 문구는 확인하지 못해 앞뒤 옵션의 등급을 견준다.
            json.OptionalText("item_upgrade_result") != "실패"
                && (Rose(json, "before_potential_option", "after_potential_option")
                    || Rose(json, "before_additional_potential_option", "after_additional_potential_option")),
            json.OptionalText("target_item") ?? "",
            isAdditional,
            GradeName(rank),
            json.FlexibleInteger("upgrade_guarantee_count") ?? 0);
    }

    /// <summary>실제 이력을 본 적이 없어, 결과가 "성공"이고 등급도 오른 것만 등급 상승으로 센다.</summary>
    public static PotentialTry ReadSoul(JsonElement json)
    {
        var result = json.OptionalText("item_upgrade_result") ?? "";
        var isGradeUp = result == "성공" && Rose(json, "before_soul_potential_option", "after_soul_potential_option");
        return new(
            json.Text("id"),
            EnhancementPage.Day(json),
            json.Text("date_create"),
            json.OptionalText("character_name") ?? "",
            "소울 잠재능력 재설정",
            isGradeUp,
            json.OptionalText("target_item") ?? "",
            false,
            GradeName(Rank(json, "after_soul_potential_option")),
            json.FlexibleInteger("upgrade_guarantee_count") ?? 0,
            isGradeUp || result == "실패" ? null : result.Length > 0 ? result : "빈 글");
    }

    private static string GradeName(int rank) => rank > 0 ? Grades[rank - 1] : "";

    private static bool Rose(JsonElement json, string before, string after) =>
        Rank(json, before) is > 0 and var old && Rank(json, after) > old;

    /// <summary>가장 높은 등급의 순서. 등급이 없으면 0.</summary>
    private static int Rank(JsonElement json, string name) =>
        (json.OptionalItems(name, option => Array.IndexOf(Grades, option.OptionalText("grade")) + 1) ?? []).DefaultIfEmpty(0).Max();
}
