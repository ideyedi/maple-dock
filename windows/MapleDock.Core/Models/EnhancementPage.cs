using System.Globalization;
using System.Text.Json;

namespace MapleDock.Core.Models;

/// <summary>강화 이력의 종류.</summary>
internal enum EnhancementKind { Starforce, Cube, Potential, SoulPotential }

internal static class LooseReading
{
    /// <summary>뜻을 다 알지 못하는 값. 없는 것은 빈 글이나 글자 "null" 로도 온다. 꼴이 달라도 오류로 보지 않아, 횟수는 그대로 센다.</summary>
    public static string LooseText(this JsonElement json, string name) => json.TryGetProperty(name, out var value)
        ? value.ValueKind == JsonValueKind.String ? value.GetString() is var text && text != "null" ? text! : "" : value.ValueKind == JsonValueKind.Null ? "" : value.GetRawText()
        : "";
}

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

/// <summary>공식 확률과 견줄 수 있는 시도인지. 저장소에 숫자로 적으므로 차례를 바꾸면 요약의 번호를 올린다.</summary>
internal enum TryOdds
{
    Known,
    /// <summary>반드시 오르는 시도.</summary>
    Sure,
    /// <summary>확률을 바꾸는 것이 있는데 얼마인지 모른다.</summary>
    Unknown,
    /// <summary>미라클 타임. 그날의 확률은 공지에 그림으로만 있어 견주지 않는다.</summary>
    Miracle,
}

/// <param name="Scroll">주문서나 특수 재화로 올렸으면 그 이름. 확률이 달라 보통 강화와 섞지 않는다.</param>
/// <param name="Item">장비의 이름. 오지 않았으면 빈 글자.</param>
/// <param name="DestroyCut">파괴될 확률을 줄인 몫(0~100). 파괴 방지는 100 이다.</param>
internal sealed record StarforceTry(
    string Id, string Date, string Character, int Before, int After, bool IsDestroyed, string? Scroll, string Item, int DestroyCut, TryOdds Odds)
{
    /// <summary>확률을 바꾸는 것마다, 적용되지 않았을 때 오는 글.</summary>
    private static readonly (string Name, string Off)[] Modifiers =
    [
        ("superior_item_flag", "슈페리얼 장비 미해당"), ("chance_time", "찬스타임 미적용"), ("event_field_flag", "파괴 방지 이벤트맵 미적용"),
        ("protect_shield", "프로텍트 실드 미적용/소멸되지 않음"),
    ];

    public static StarforceTry Read(JsonElement json)
    {
        var before = json.FlexibleInteger("before_starforce_count") ?? 0;
        var (cut, odds) = ReadOdds(json, before);
        return new(
            json.Text("id"),
            EnhancementPage.Day(json),
            json.OptionalText("character_name") ?? "",
            before,
            json.FlexibleInteger("after_starforce_count") ?? 0,
            json.OptionalText("item_upgrade_result") is { } result && result.Contains("파괴") && !result.Contains("방지"),
            json.OptionalText("upgrade_item") is { Length: > 0 } scroll ? scroll : null,
            json.LooseText("target_item"),
            cut,
            odds);
    }

    private static (int DestroyCut, TryOdds Odds) ReadOdds(JsonElement json, int star)
    {
        var defence = json.LooseText("destroy_defence");
        var (cut, isSure) = (defence == "파괴 방지 적용" ? 100 : 0, false);
        if (defence is not ("" or "파괴 방지 미적용" or "파괴 방지 적용")
            || Modifiers.Any(item => json.LooseText(item.Name) is { Length: > 0 } text && text != item.Off)) return (cut, TryOdds.Unknown);
        if (!json.TryGetProperty("starforce_event_list", out var events) || events.ValueKind == JsonValueKind.Null) return (cut, TryOdds.Known);
        if (events.ValueKind != JsonValueKind.Array) return (cut, TryOdds.Unknown);
        foreach (var item in events.EnumerateArray().Where(item => item.ValueKind != JsonValueKind.Null))
        {
            if (item.ValueKind != JsonValueKind.Object) return (cut, TryOdds.Unknown);
            // 비용과 복구 비용의 할인은 확률과 상관없고, 복구 할인은 범위 없이 온다(실제 응답).
            var (success, decrease) = (item.LooseText("success_rate"), item.LooseText("destroy_decrease_rate"));
            if (success.Length == 0 && decrease.Length == 0) continue;
            if (Position(item.LooseText("starforce_event_range"), star) is not { } position) return (cut, TryOdds.Unknown);
            if (position < 0) continue;
            if (success.Length > 0)
            {
                // 성공 확률은 범위와 같은 차례로 하나씩 온다.
                if (success.Split(',').ElementAtOrDefault(position)?.Trim() != "100") return (cut, TryOdds.Unknown);
                isSure = true;
            }
            if (decrease.Length > 0)
            {
                if (Number(decrease) is not (>= 0 and <= 100 and var rate)) return (cut, TryOdds.Unknown);
                cut = Math.Max(cut, rate);
            }
        }
        return (cut, isSure ? TryOdds.Sure : TryOdds.Known);
    }

    /// <summary>"0~29" 나 "15,16,17" 에서 이 단계의 자리. 범위 밖이면 -1, 읽지 못하면 null.</summary>
    private static int? Position(string range, int star)
    {
        if (range.Split('~') is [var first, var last])
        {
            return Number(first) is { } low && Number(last) is { } high ? star >= low && star <= high ? star - low : -1 : null;
        }
        var stars = range.Split(',').Select(Number).ToList();
        return stars.Contains(null) ? null : stars.IndexOf(star);
    }

    private static int? Number(string text) =>
        int.TryParse(text, NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite, CultureInfo.InvariantCulture, out var number) ? number : null;
}

/// <param name="Time">`date_create` 그대로. 모두 한국 시각이라 글자로 견주어도 차례가 맞다.</param>
/// <param name="Source">쓴 큐브의 이름이거나, 메소로 재설정한 잠재능력의 종류.</param>
/// <param name="Item">장비의 이름. 오지 않았으면 빈 글자.</param>
/// <param name="GradeBefore">쓰기 전 옵션의 등급. 없으면 빈 글자.</param>
/// <param name="Grade">바뀐 옵션의 등급. 없으면 빈 글자.</param>
/// <param name="Stack">지금까지 쌓은 스택. 스택이 없는 큐브에도 0 이 온다.</param>
/// <param name="UnknownResult">소울 잠재능력에서 뜻을 모르는 결과 문구. 온 그대로다.</param>
internal sealed record PotentialTry(
    string Id, string Date, string Time, string Character, string Source, bool IsGradeUp,
    string Item, bool IsAdditional, string GradeBefore, string Grade, int Stack, TryOdds Odds, string? UnknownResult = null)
{
    public const string HighestGrade = "레전드리";

    /// <summary>낮은 등급부터.</summary>
    public static readonly string[] Grades = ["레어", "에픽", "유니크", HighestGrade];

    public static PotentialTry Read(JsonElement json)
    {
        // 큐브 이력에는 잠재능력의 종류가 없고, 바꾼 쪽의 옵션만 채워 온다(실제 응답).
        var isAdditional = json.OptionalText("potential_type") is { Length: > 0 } kind
            ? kind.Contains("에디셔널")
            : json.OptionalItems("after_additional_potential_option", option => option) is { Count: > 0 };
        var side = isAdditional ? "additional_potential_option" : "potential_option";
        return new(
            json.Text("id"),
            EnhancementPage.Day(json),
            json.Text("date_create"),
            json.OptionalText("character_name") ?? "",
            json.OptionalText("cube_type") is { Length: > 0 } cube ? cube : json.OptionalText("potential_type") is { Length: > 0 } type ? ResetName(type) : "알 수 없음",
            // 3회 재설정은 앞의 옵션이 같은 세 줄로 와서, 등급만 견주면 한 번 오른 것을 여러 번으로 셀 수 있다.
            // 오르지 않은 줄의 결과는 "실패"다(실제 응답). 다른 문구는 확인하지 못해 앞뒤 옵션의 등급을 견준다.
            json.OptionalText("item_upgrade_result") != "실패"
                && (Rose(json, "before_potential_option", "after_potential_option")
                    || Rose(json, "before_additional_potential_option", "after_additional_potential_option")),
            json.OptionalText("target_item") ?? "",
            isAdditional,
            GradeName(Rank(json, $"before_{side}")),
            GradeName(Rank(json, $"after_{side}")),
            json.FlexibleInteger("upgrade_guarantee_count") ?? 0,
            ReadOdds(json));
    }

    /// <summary>실제 이력을 본 적이 없어, 결과가 "성공"이고 등급도 오른 것만 등급 상승으로 센다.</summary>
    public static PotentialTry ReadSoul(JsonElement json)
    {
        var result = json.OptionalText("item_upgrade_result") ?? "";
        var isGradeUp = result == "성공" && Rose(json, "before_soul_potential_option", "after_soul_potential_option");
        var unknown = isGradeUp || result == "실패" ? null : result.Length > 0 ? result : "빈 글";
        return new(
            json.Text("id"),
            EnhancementPage.Day(json),
            json.Text("date_create"),
            json.OptionalText("character_name") ?? "",
            "소울 잠재능력 재설정",
            isGradeUp,
            json.OptionalText("target_item") ?? "",
            false,
            GradeName(Rank(json, "before_soul_potential_option")),
            GradeName(Rank(json, "after_soul_potential_option")),
            json.FlexibleInteger("upgrade_guarantee_count") ?? 0,
            // 올랐는지 모르는 시도가 섞이면 오른 수를 견줄 수 없다.
            ReadOdds(json) is var odds && odds == TryOdds.Known && unknown is not null ? TryOdds.Unknown : odds,
            unknown);
    }

    /// <summary>명세의 설명은 "잠재능력"이고 공개된 응답은 "잠재능력 재설정"이다. 둘을 같은 이름으로 만든다.</summary>
    private static string ResetName(string type) => $"{(type.EndsWith(" 재설정", StringComparison.Ordinal) ? type[..^4] : type)} 재설정";

    private static TryOdds ReadOdds(JsonElement json) =>
        json.LooseText("miracle_time_flag") is not ("" or "이벤트 적용되지 않음") ? TryOdds.Miracle
        : json.LooseText("upgrade_guarantee") == "true" ? TryOdds.Sure
        : TryOdds.Known;

    private static string GradeName(int rank) => rank > 0 ? Grades[rank - 1] : "";

    private static bool Rose(JsonElement json, string before, string after) =>
        Rank(json, before) is > 0 and var old && Rank(json, after) > old;

    /// <summary>가장 높은 등급의 순서. 등급이 없으면 0.</summary>
    private static int Rank(JsonElement json, string name) =>
        (json.OptionalItems(name, option => Array.IndexOf(Grades, option.OptionalText("grade")) + 1) ?? []).DefaultIfEmpty(0).Max();
}
