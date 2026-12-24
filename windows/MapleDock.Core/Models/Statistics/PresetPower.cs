namespace MapleDock.Core.Models;

/// <summary>한 장비 프리셋의 전투력 추이. 서버는 적용 중인 상태의 전투력 하나만 주므로, 그 프리셋을 적용해 둔 날만 들어간다.</summary>
/// <param name="Records">날짜순. 하루 이상이고 모두 전투력이 있다.</param>
public sealed record PresetPower(int Preset, IReadOnlyList<DailyRecord> Records)
{
    public long First => Records[0].CombatPower!.Value;
    public long Last => Records[^1].CombatPower!.Value;
    public long Highest => Records.Max(record => record.CombatPower!.Value);

    /// <summary>날짜순 기록을 프리셋마다 나눠 번호순으로 돌려준다. 전투력이나 프리셋 번호가 비어 온 날은 넣지 않는다.</summary>
    public static IReadOnlyList<PresetPower> From(IEnumerable<DailyRecord> records) =>
    [
        .. records.Where(record => record is { CombatPower: not null, Preset: not null })
            .GroupBy(record => record.Preset!.Value)
            .OrderBy(group => group.Key)
            .Select(group => new PresetPower(group.Key, [.. group])),
    ];

    /// <summary>전투력은 있으나 프리셋 번호가 비어 온 날. 어느 선에도 잇지 않고 점으로만 보인다.</summary>
    public static IReadOnlyList<DailyRecord> Unknown(IEnumerable<DailyRecord> records) =>
        [.. records.Where(record => record is { CombatPower: not null, Preset: null })];

    /// <summary>골라 볼 수 있는 프리셋. 하나뿐이면 고를 것이 없으므로 비어 있다.</summary>
    public static IReadOnlyList<int> Choices(IEnumerable<DailyRecord> records) =>
        From(records) is { Count: > 1 } all ? [.. all.Select(power => power.Preset)] : [];
}
