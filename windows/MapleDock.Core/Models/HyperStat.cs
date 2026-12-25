using System.Globalization;
using System.Text.Json;

namespace MapleDock.Core.Models;

/// <summary>하이퍼스탯 정보 (`character/hyper-stat`).</summary>
/// <param name="ActivePreset">적용 중인 프리셋 번호(1~3). 모르면 null.</param>
/// <param name="Presets">프리셋 1~3. 순서가 번호와 같다.</param>
public sealed record HyperStat(int? ActivePreset, IReadOnlyList<HyperStatPreset> Presets)
{
    internal bool IsEmpty => Presets.All(preset => preset.Stats.Count == 0);

    /// <summary>프리셋 셋을 견주는 표의 줄. 어느 프리셋에서도 올리지 않은 스탯은 뺀다.</summary>
    public IReadOnlyList<HyperStatRow> Rows =>
    [
        .. from name in Presets.SelectMany(preset => preset.Stats).Select(stat => stat.Name).Distinct(StringComparer.Ordinal)
           let stats = Presets.Select(preset => (preset.IsActive, Stat: preset.Stats.FirstOrDefault(stat => stat.Name == name))).ToList()
           where stats.Any(entry => entry.Stat is { Level: > 0 })
           select new HyperStatRow(
               name,
               [.. stats.Select(entry => new HyperStatCell(entry.Stat?.Level ?? 0, entry.IsActive))],
               stats.FirstOrDefault(entry => entry.IsActive).Stat?.Increase ?? ""),
    ];

    internal static HyperStat Read(JsonElement json)
    {
        var active = json.PresetNumber("use_preset_no");
        return new HyperStat(active, [.. Enumerable.Range(1, 3).Select(number => new HyperStatPreset(
            number,
            number == active,
            [.. json.PresentItems($"hyper_stat_preset_{number}", HyperStatLevel.Read).Where(stat => stat.Name.Length > 0)],
            json.FlexibleInteger($"hyper_stat_preset_{number}_remain_point")))]);
    }
}

/// <param name="RemainingPoints">남은 포인트. 모르면 null.</param>
public sealed record HyperStatPreset(int Number, bool IsActive, IReadOnlyList<HyperStatLevel> Stats, int? RemainingPoints)
{
    public string Title => IsActive ? $"프리셋 {Number} 적용 중" : $"프리셋 {Number}";

    /// <summary>모르면 빈칸.</summary>
    public string RemainingText => RemainingPoints is { } points ? $"남은 포인트 {points.ToString("#,0", CultureInfo.InvariantCulture)}" : "";

    /// <summary>더 올릴 포인트가 있어 주황으로 알린다.</summary>
    public bool HasRemaining => RemainingPoints > 0;
}

/// <param name="Increase">상승량을 적은 글. 레벨이 0 이면 비어 올 수 있다.</param>
public sealed record HyperStatLevel(string Name, int Level, string Increase)
{
    /// <summary>레벨의 이름이 아예 없으면 0 으로 보지 않는다. 0 으로 보면 올린 것이 없다는 틀린 말이 나온다.</summary>
    internal static HyperStatLevel Read(JsonElement json) => new(
        json.PresentText("stat_type"),
        json.Present("stat_level") is null ? 0 : json.FlexibleInteger("stat_level") ?? 0,
        json.FlexibleText("stat_increase"));
}

/// <summary>스탯 하나를 프리셋끼리 견준 한 줄.</summary>
/// <param name="Cells">프리셋 1~3 의 레벨.</param>
/// <param name="Increase">적용 중인 프리셋의 상승량. 모르면 빈칸.</param>
public sealed record HyperStatRow(string Name, IReadOnlyList<HyperStatCell> Cells, string Increase);

public sealed record HyperStatCell(int Level, bool IsActive)
{
    /// <summary>올리지 않아 흐리게 보인다.</summary>
    public bool IsZero => Level == 0;
}
