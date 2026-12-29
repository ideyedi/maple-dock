using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace MapleDock.Core.Models;

/// <summary>유니온 정보 (`user/union`).</summary>
/// <param name="Level">모르면 null.</param>
/// <param name="Grade">비어 올 수 있다.</param>
public sealed record Union(int? Level, string Grade)
{
    internal bool IsEmpty => Level is null && Grade.Length == 0;

    /// <summary>"레벨 8,500 · 그랜드 마스터 유니온 2". 모르는 것은 뺀다.</summary>
    public string Text => IsEmpty ? UnionText.NoLevel : string.Join(" · ", new[]
    {
        Level is { } level ? $"레벨 {level.ToString("#,0", CultureInfo.InvariantCulture)}" : "",
        Grade,
    }.Where(part => part.Length > 0));

    internal static Union Read(JsonElement json) => new(json.Present("union_level") is null ? null : json.FlexibleInteger("union_level"), json.PresentText("union_grade"));
}

/// <summary>유니온 공격대 정보 (`user/union-raider`).</summary>
/// <remarks>
/// 2026-06-18 업데이트로 전투지도가 없어지고 공격대 점령 효과가 유니온 스탯 효과로 바뀌었다. 점령 효과, 배치, 블록, 공격대 프리셋 1~5 는
/// 그 전의 날짜를 조회할 때만 와서 읽지 않는다. 공격대원 효과는 이제 배치와 상관없이 적용되어 프리셋이 없다.
/// </remarks>
/// <param name="Stats">프리셋마다의 유니온 스탯. 열 벌까지 온다.</param>
/// <param name="Members">공격대원 효과. 온 그대로다.</param>
public sealed record UnionRaider(UnionPresets Stats, IReadOnlyList<string> Members)
{
    internal bool IsEmpty => Stats.Shown.Count == 0 && Members.Count == 0;

    internal static UnionRaider Read(JsonElement json) => new(
        UnionPresets.Compare(
            json.LenientInt("use_preset_no"),
            Stat(json),
            json.OptionalItems("union_state_stat_preset", preset => (preset.LenientInt("preset_no") is > 0 and var number ? number : (int?)null, Stat(preset))) ?? []),
        json.PresentItems("union_raider_stat", UnionEffect.ReadText).Where(text => text.Length > 0).ToList());

    private static List<UnionEffect> Stat(JsonElement json) =>
        [.. json.PresentItems("union_state_stat", UnionEffect.ReadText).Where(text => text.Length > 0).Select(text => UnionEffect.From(text))];
}

/// <summary>유니온 아티팩트 정보 (`user/union-artifact`). 크리스탈의 유효기간은 2026-12-17 뒤로 null 이라 읽지 않는다.</summary>
/// <param name="Effects">프리셋마다의 아티팩트 효과. 세 벌까지 온다.</param>
/// <param name="RemainingAp">적용 중인 프리셋의 남은 AP. 응답에 없으면 null.</param>
public sealed record UnionArtifact(UnionPresets Effects, int? RemainingAp)
{
    internal bool IsEmpty => Effects.Shown.Count == 0 && !HasRemaining;

    /// <summary>더 쓸 AP 가 있어 주황으로 알린다.</summary>
    public bool HasRemaining => RemainingAp > 0;

    /// <summary>남은 것이 0 이면 null. 응답에 없으면 0 으로 읽히지 않게 그렇다고 적는다.</summary>
    public string? RemainingText => RemainingAp switch
    {
        > 0 and var ap => $"아티팩트 AP {ap.ToString("#,0", CultureInfo.InvariantCulture)} 남음",
        null => UnionText.UnknownAp,
        _ => null,
    };

    internal static UnionArtifact Read(JsonElement json)
    {
        var active = json.LenientInt("use_preset_no");
        var presets = Enumerable.Range(1, 3)
            .Select(number => (Number: number, Json: json.OptionalObject($"union_artifact_preset_{number}")))
            .Where(preset => preset.Json is not null)
            .Select(preset => (preset.Number, Json: preset.Json!.Value))
            .ToList();
        var effects = UnionPresets.Compare(active, ReadEffects(json), presets.Select(preset => ((int?)preset.Number, ReadEffects(preset.Json))));
        // 바깥의 값도 잔여 AP 지만, 프리셋마다 따로 오므로 적용 중인 프리셋의 것을 먼저 본다. 효과에서 번호를 믿지 않았으면 여기서도 믿지 않는다.
        var applied = effects.Shown.Any(preset => preset is { Number: null, IsActive: true })
            ? null
            : presets.Where(preset => preset.Number == active).Select(preset => preset.Json.FlexibleInteger("union_artifact_remain_ap")).FirstOrDefault();
        return new UnionArtifact(effects, applied ?? json.FlexibleInteger("union_artifact_remain_ap"));
    }

    private static List<UnionEffect> ReadEffects(JsonElement json) =>
    [
        .. json.PresentItems("union_artifact_effect", effect => (Text: effect.PresentText("name"), Level: effect.FlexibleInteger("level")))
            .Where(effect => effect.Text.Length > 0)
            .Select(effect => UnionEffect.From(effect.Text, effect.Level)),
    ];
}

/// <summary>유니온 챔피언 정보 (`user/union-champion`). 챔피언마다의 이름과 휘장은 읽지 않는다.</summary>
/// <param name="Badges">챔피언 휘장 효과의 합계. 응답이 합계를 따로 주므로 더하지 않고 온 그대로 둔다.</param>
public sealed record UnionChampion(IReadOnlyList<string> Badges)
{
    internal bool IsEmpty => Badges.Count == 0;

    internal static UnionChampion Read(JsonElement json) => new(
        json.PresentItems("champion_badge_total_info", badge => badge.PresentText("stat")).Where(text => text.Length > 0).ToList());
}

/// <summary>효과 하나.</summary>
/// <param name="Name">"보스 몬스터 공격 시 데미지 증가"처럼 수치를 뺀 글. 수치를 가려내지 못하면 온 그대로다.</param>
/// <param name="Value">"40%"나 "150, 7500 · Lv.10". 수치를 가려내지 못했으면 "있음", 그 프리셋에 없으면 "-".</param>
public sealed partial record UnionEffect(string Name, string Value)
{
    private const string Included = "있음", Missing = "-";

    /// <summary>다른 프리셋에는 있고 이 프리셋에는 없어 흐리게 보인다.</summary>
    public bool IsMissing => Value == Missing;

    internal static UnionEffect MissingOf(string name) => new(name, Missing);

    /// <summary>수치를 떼어 내 레벨만 다른 같은 효과가 같은 이름이 되게 한다. "올스탯 20, 최대 HP 1000 증가"처럼 여럿이면 온 차례대로 "20, 1000"으로 적는다.</summary>
    internal static UnionEffect From(string text, int? level = null)
    {
        var grade = level is { } number ? $"Lv.{number}" : null;
        var name = string.Join(' ', Number().Replace(text, "").Split(' ', StringSplitOptions.RemoveEmptyEntries));
        var numbers = string.Join(", ", Number().Matches(text).Select(match => match.Groups["value"].Value));
        if (numbers.Length == 0 || !name.Any(char.IsLetter) || name.Any(char.IsDigit)) return new(text, grade ?? Included);
        return new(name, grade is null ? numbers : $"{numbers} · {grade}");
    }

    internal static string ReadText(JsonElement json) => json.ValueKind == JsonValueKind.String ? json.GetString()! : throw new JsonException("효과: 글자가 아닌 값");

    // 공백은 이어진 것의 처음에서만 센다. 공백마다 다시 세면 긴 공백에서 제곱으로 느려진다.
    [GeneratedRegex(@"(^|(?<!\s)\s+)(?<value>[+-]?[0-9]+(,[0-9]{3})*(\.[0-9]+)?%?)(?=[\s,]|$)", RegexOptions.ExplicitCapture)]
    private static partial Regex Number();
}

/// <summary>프리셋 하나.</summary>
/// <param name="Number">몇 번인지 모르면 null.</param>
/// <param name="Effects">모든 프리셋이 같은 이름을 같은 차례로 둔다.</param>
public sealed record UnionPreset(int? Number, bool IsActive, IReadOnlyList<UnionEffect> Effects)
{
    public string Title => (Number, IsActive) switch
    {
        (null, true) => "적용 중",
        (null, false) => "번호를 모르는 프리셋",
        ({ } number, true) => $"프리셋 {number} 적용 중",
        ({ } number, false) => $"프리셋 {number}",
    };
}

/// <summary>나란히 견주는 프리셋.</summary>
/// <param name="Shown">효과가 있는 것. 몇 번이 적용 중인지 알 수 없으면 적용 중인 것을 맨 앞에 따로 둔다.</param>
/// <param name="EmptyText">효과 없이 온 프리셋의 번호를 적은 글. 없으면 null.</param>
public sealed record UnionPresets(IReadOnlyList<UnionPreset> Shown, string? EmptyText)
{
    /// <param name="active">응답이 적용 중이라고 한 번호. 모르면 0.</param>
    /// <param name="applied">응답이 따로 준 적용 중인 효과. 그 번호의 프리셋과 다르면 번호를 믿지 않는다.</param>
    internal static UnionPresets Compare(int active, List<UnionEffect> applied, IEnumerable<(int? Number, List<UnionEffect> Effects)> presets)
    {
        var all = presets.ToList();
        var filled = all.Where(preset => preset.Effects.Count > 0)
            .Select(preset => new UnionPreset(preset.Number, preset.Number == active && (applied.Count == 0 || IsSame(preset.Effects, applied)), preset.Effects))
            .ToList();
        if (applied.Count > 0 && !filled.Any(preset => preset.IsActive)) filled.Insert(0, new UnionPreset(null, true, applied));

        var names = filled.SelectMany(preset => preset.Effects).Select(effect => effect.Name).Distinct(StringComparer.Ordinal).ToList();
        var empty = all.Where(preset => preset.Effects.Count == 0 && preset.Number is not null)
            .Select(preset => applied.Count == 0 && preset.Number == active ? $"{preset.Number}번(적용 중)" : $"{preset.Number}번").ToList();
        return new UnionPresets(
            [.. filled.Select(preset => preset with { Effects = [.. names.Select(name => Row(preset.Effects, name))] })],
            filled.Count == 0 || empty.Count == 0 ? null : $"비어 온 프리셋: {string.Join(", ", empty)}");
    }

    private static bool IsSame(List<UnionEffect> left, List<UnionEffect> right) =>
        left.Count == right.Count && left.OrderBy(Key, StringComparer.Ordinal).SequenceEqual(right.OrderBy(Key, StringComparer.Ordinal));

    private static string Key(UnionEffect effect) => $"{effect.Name}\n{effect.Value}";

    /// <summary>한 프리셋에 같은 이름이 둘이면 더하지 않고 나란히 적는다. 방어율 무시처럼 더할 수 없는 것이 있다.</summary>
    private static UnionEffect Row(IReadOnlyList<UnionEffect> effects, string name)
    {
        var values = effects.Where(effect => effect.Name == name).Select(effect => effect.Value).ToList();
        return values.Count == 0 ? UnionEffect.MissingOf(name) : new UnionEffect(name, string.Join(" · ", values));
    }
}
