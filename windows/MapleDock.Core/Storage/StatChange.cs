using System.Globalization;
using System.Text.Json;
using MapleDock.Core.Models;

namespace MapleDock.Core.Storage;

/// <summary>앞 기록과 값이 다른 스탯 하나.</summary>
/// <param name="Unit">값 뒤에 붙는 단위. 없으면 빈 글자.</param>
public sealed record StatChange(string Name, string Unit, decimal Before, decimal After);

/// <summary>하루치 스탯을 "이름 탭 값" 줄로 적어 둔 글.</summary>
internal static class StatText
{
    /// <summary>견줄 스탯. 이 차례로 보인다. Name 은 응답의 이름이고, 화면에 다르게 적을 것만 Label 이 있다.</summary>
    /// <remarks>
    /// 전투력에 들어간다고 알려진 것을 앞에, 보스에게 주는 피해를 바꾸는 나머지를 뒤에 둔다.
    /// 이것들에서 셈해지는 스탯 공격력, 심볼과 별의 줄에 이미 나오는 포스와 스타포스, 사냥과 이동에 쓰는 것은 뺀다.
    /// </remarks>
    internal static readonly IReadOnlyList<(string Name, string Unit, string? Label)> Kept =
    [
        ("STR", "", null), ("DEX", "", null), ("INT", "", null), ("LUK", "", null), ("HP", "", null), ("공격력", "", null), ("마력", "", null),
        ("데미지", "%", null), ("보스 몬스터 데미지", "%", null), ("최종 데미지", "%", null), ("크리티컬 데미지", "%", null),
        ("방어율 무시", "%", null), ("크리티컬 확률", "%", null), ("속성 내성 무시", "%", null), ("상태이상 추가 데미지", "%", null),
        ("재사용 대기시간 감소 (초)", "초", "재사용 대기시간 감소"), ("재사용 대기시간 감소 (%)", "%", "재사용 대기시간 감소"),
    ];

    /// <summary>게임에 나올 수 없는 크기는 뺀다. 전투력의 것과 같다.</summary>
    private const decimal Limit = 1_000_000_000_000_000;

    /// <summary>견줄 스탯이 하나도 오지 않았으면 null.</summary>
    public static string? Read(JsonElement json) => Read(json, "final_stat");

    /// <param name="field">스탯의 목록이 든 이름. 웹은 줄인 것을 다른 이름으로 저장한다.</param>
    public static string? Read(JsonElement json, string field)
    {
        var stats = json.OptionalItems(field, stat => (Name: stat.OptionalText("stat_name"), Value: stat.OptionalText("stat_value"))) ?? [];
        List<string> lines =
        [
            .. Kept.SelectMany(kept => stats.Where(stat => stat.Name == kept.Name).Take(1))
                .Select(stat => decimal.TryParse(stat.Value, NumberStyles.Number, CultureInfo.InvariantCulture, out var value) && Math.Abs(value) <= Limit
                    ? $"{stat.Name}\t{value.ToString(CultureInfo.InvariantCulture)}" : null)
                .OfType<string>(),
        ];
        return lines.Count == 0 ? null : string.Join('\n', lines);
    }

    /// <summary>한쪽에만 온 스탯은 견주지 않는다. 견줄 것이 하나도 없으면 null 이고, 모두 그대로면 비어 있다.</summary>
    public static IReadOnlyList<StatChange>? Between(string? before, string? after)
    {
        if (before is null || after is null) return null;
        var (old, current) = (Parse(before), Parse(after));
        if (!old.Keys.Any(current.ContainsKey)) return null;
        return
        [
            .. Kept.Where(kept => old.ContainsKey(kept.Name) && current.ContainsKey(kept.Name) && old[kept.Name] != current[kept.Name])
                .Select(kept => new StatChange(kept.Label ?? kept.Name, kept.Unit, old[kept.Name], current[kept.Name])),
        ];
    }

    private static Dictionary<string, decimal> Parse(string text) => text.Split('\n').Select(line => line.Split('\t'))
        .ToDictionary(parts => parts[0], parts => decimal.Parse(parts[1], NumberStyles.Number, CultureInfo.InvariantCulture));
}
