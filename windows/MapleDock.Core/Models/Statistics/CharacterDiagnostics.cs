namespace MapleDock.Core.Models;

public enum DiagnosticSeverity
{
    Warning,
    Info,
    Ok,
}

public sealed record DiagnosticItem(string Id, DiagnosticSeverity Severity, string Title, string Detail)
{
    private static readonly string[] CoreSlots = ["무기", "보조무기", "엠블렘", "모자", "상의", "하의", "신발", "장갑", "망토", "어깨장식"];

    /// <param name="scheduler">닉네임으로 추가한 캐릭터는 받을 수 없어 다 받았어도 null 이다.</param>
    /// <param name="isComplete">살펴볼 수 있는 자료를 모두 받았는가. 아니면 이상이 없다고 단정하지 않는다.</param>
    public static List<DiagnosticItem> Evaluate(
        CharacterBasic? basic,
        ItemEquipment? equipment,
        SymbolEquipment? symbols,
        HexaMatrix? hexaMatrix,
        IReadOnlyCollection<ExpirationItem>? expirationItems,
        CharacterScheduler? scheduler,
        bool isComplete,
        DateTimeOffset? now = null)
    {
        var results = new List<DiagnosticItem>();

        if (expirationItems is not null)
        {
            var summary = ExpirationSummary.From(expirationItems, now);
            if (summary.Expired > 0)
            {
                results.Add(new DiagnosticItem("expired", DiagnosticSeverity.Warning,
                    $"만료된 아이템 {summary.Expired}개", "만료 탭에서 장비·펫·캐시 옵션을 확인하세요."));
            }
            if (summary.WithinWeek > 0)
            {
                results.Add(new DiagnosticItem("soon-expire", DiagnosticSeverity.Warning,
                    $"7일 이내 만료 예정 {summary.WithinWeek}개", "기간 연장이나 교체가 필요한 항목이 있습니다."));
            }
        }

        if (equipment is not null)
        {
            var worn = equipment.Equipped.Select(item => item.Slot).ToHashSet(StringComparer.Ordinal);
            var missing = CoreSlots.Where(slot => !worn.Contains(slot)).ToList();
            if (missing.Count > 0)
            {
                results.Add(new DiagnosticItem("missing-slots", DiagnosticSeverity.Warning,
                    $"빈 핵심 장비 {missing.Count}곳", string.Join(", ", missing)));
            }
            var unpotential = equipment.Equipped.Where(item => CoreSlots.Contains(item.Slot) && item.Potential is null).ToList();
            if (unpotential.Count > 0)
            {
                results.Add(new DiagnosticItem("no-potential", DiagnosticSeverity.Info,
                    $"잠재능력 없는 핵심 장비 {unpotential.Count}개", string.Join(", ", unpotential.Select(item => item.Slot))));
            }
        }

        if (scheduler is { WeeklyBossClearCount: { } cleared, WeeklyBossClearLimitCount: > 0 and var limit })
        {
            var remaining = Math.Max(limit - cleared, 0);
            results.Add(new DiagnosticItem("weekly-boss", remaining == 0 ? DiagnosticSeverity.Ok : DiagnosticSeverity.Info,
                remaining == 0 ? "주간 보스 결정석 완료" : $"주간 보스 결정석 {remaining}개 남음", $"{cleared} / {limit} 처치"));
        }

        if (symbols is { Symbols.Count: > 0 })
        {
            var growing = symbols.Symbols.Count(symbol => symbol.RequireGrowthCount > 0);
            results.Add(new DiagnosticItem("symbols", growing == 0 ? DiagnosticSeverity.Ok : DiagnosticSeverity.Info,
                growing == 0 ? "모든 심볼 최대 레벨" : $"성장 중인 심볼 {growing}개", string.Join(" · ", symbols.ForceTexts)));
        }

        if (hexaMatrix is { Cores.Count: > 0 })
        {
            var maxed = hexaMatrix.Cores.Count(core => core.Level >= 30);
            results.Add(new DiagnosticItem("hexa", maxed == hexaMatrix.Cores.Count ? DiagnosticSeverity.Ok : DiagnosticSeverity.Info,
                $"HEXA 코어 {maxed} / {hexaMatrix.Cores.Count} 만렙", $"활성 코어 {hexaMatrix.Cores.Count}개"));
        }

        if (results.Count == 0 && basic is not null)
        {
            results.Add(isComplete
                ? new DiagnosticItem("ready", DiagnosticSeverity.Ok, "특이 사항 없음", $"장비·펫·캐시·심볼·{(scheduler is null ? "HEXA를" : "HEXA·일정을")} 모두 살펴봤습니다.")
                : new DiagnosticItem("ready", DiagnosticSeverity.Info, "받은 자료에서는 특이 사항 없음", "추가 탭을 열면 더 자세한 점검 항목이 표시됩니다."));
        }

        return results;
    }
}

/// <summary>개요 화면에서 클립보드로 복사하는 캐릭터 요약 텍스트.</summary>
public static class CharacterSummaryText
{
    public static string Make(
        CharacterBasic basic,
        CharacterStat stat,
        ItemEquipment? equipment,
        SymbolEquipment? symbols,
        CharacterScheduler? scheduler)
    {
        var lines = new List<string> { $"{basic.Name} ({basic.World} · {basic.Job} · Lv.{basic.Level})" };
        if (stat.CombatPower is { } power) lines.Add($"전투력: {power.ToKoreanGrouped()}");
        var statParts = new List<string>();
        foreach (var (key, label) in new[] { ("보스 몬스터 데미지", "보공"), ("방어율 무시", "방무"), ("크리티컬 데미지", "크뎀") })
        {
            if (stat[key] is { Length: > 0 } value) statParts.Add($"{label} {value}%");
        }
        if (statParts.Count > 0) lines.Add(string.Join(" / ", statParts));
        if (equipment is not null) lines.Add($"스타포스 합계: ★{equipment.Equipped.Sum(item => (long)item.Starforce)}");
        if (symbols is { Symbols.Count: > 0 }) lines.Add(string.Join(" / ", symbols.ForceTexts));
        if (scheduler is { WeeklyBossClearCount: { } cleared, WeeklyBossClearLimitCount: { } limit })
        {
            lines.Add($"주간 보스 결정석: {cleared} / {limit}");
        }
        return string.Join('\n', lines);
    }
}
