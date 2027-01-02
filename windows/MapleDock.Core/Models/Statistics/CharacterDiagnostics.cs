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

    /// <summary>점검에 쓰는 자료 가운데 받지 않은 것의 이름. 만료 목록은 장비만 있어도 만들어져 그것으로는 알 수 없다.</summary>
    /// <param name="scheduler">오늘 받은 일정.</param>
    /// <param name="hasSchedule">일정을 받을 수 있는 캐릭터인가. 닉네임으로 추가한 캐릭터는 받을 수 없다.</param>
    public static List<string> Missing(
        ItemEquipment? equipment, PetEquipment? pets, CashItemEquipment? cash, SymbolEquipment? symbols, HexaMatrix? hexaMatrix, CharacterScheduler? scheduler,
        bool hasSchedule = true) =>
    [
        .. new (object? Value, string Name)[] { (equipment, "장비"), (pets, "펫"), (cash, "캐시"), (symbols, "심볼"), (hexaMatrix, "HEXA"), (scheduler, "오늘 일정") }
            .Where(entry => entry.Value is null && (hasSchedule || entry.Name != "오늘 일정")).Select(entry => entry.Name),
    ];

    /// <summary>받지 않은 자료를 한꺼번에 받는 버튼. 자료마다 한 건이다. 받지 않은 자료의 이름을 적는 마지막 칸에 둔다.</summary>
    public static string FetchText(int count) => $"나머지 받기 · 호출 {count}건";
    public const string FetchingText = "불러오는 중";

    /// <summary>받지 못한 자료의 이름과 까닭. 까닭이 같으면 한 번만 적는다. 웹은 character.js 에 같은 글이 있다.</summary>
    public static string FailureText(IEnumerable<(string Name, string Reason)> failures)
    {
        var groups = failures.GroupBy(failure => failure.Reason).Select(group => (Names: string.Join(", ", group.Select(failure => failure.Name)), Reason: group.Key)).ToList();
        return groups is [var only] ? $"받지 못한 자료: {only.Names}. {only.Reason}" : $"받지 못한 자료가 있습니다. {string.Join(' ', groups.Select(group => $"{group.Names}: {group.Reason}"))}";
    }

    /// <param name="missing">받지 않은 자료의 이름(<see cref="Missing"/>). 하나라도 있으면 이상이 없다고 단정하지 않고 끝에 적는다.</param>
    public static List<DiagnosticItem> Evaluate(
        CharacterBasic? basic,
        ItemEquipment? equipment,
        SymbolEquipment? symbols,
        HexaMatrix? hexaMatrix,
        IReadOnlyCollection<ExpirationItem>? expirationItems,
        CharacterScheduler? scheduler,
        IReadOnlyCollection<string> missing,
        DateTimeOffset? now = null)
    {
        var results = new List<DiagnosticItem>();

        if (expirationItems is not null)
        {
            var summary = ExpirationSummary.From(expirationItems, now);
            if (summary.Expired > 0)
            {
                results.Add(new DiagnosticItem("expired", DiagnosticSeverity.Warning,
                    $"만료된 아이템 {summary.Expired}개", "장비 탭의 만료에서 장비·펫·캐시 옵션을 확인하세요."));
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
            var empty = CoreSlots.Where(slot => !worn.Contains(slot) && ItemEquipment.Cover(equipment.Equipped, slot) is null).ToList();
            if (empty.Count > 0)
            {
                results.Add(new DiagnosticItem("missing-slots", DiagnosticSeverity.Warning,
                    $"빈 핵심 장비 {empty.Count}곳", string.Join(", ", empty)));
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
            results.Add(WeeklyBoss(scheduler, cleared, limit));
        }

        if (symbols is { Symbols.Count: > 0 })
        {
            var growing = symbols.Symbols.Count(symbol => symbol.RequireGrowthCount > 0);
            var ready = symbols.Symbols.Count(symbol => symbol.CanLevelUp);
            results.Add(new DiagnosticItem("symbols", growing == 0 ? DiagnosticSeverity.Ok : DiagnosticSeverity.Info,
                growing == 0 ? "모든 심볼 최대 레벨" : $"성장 중인 심볼 {growing}개{(ready > 0 ? $" · 지금 올릴 수 있음 {ready}개" : "")}", string.Join(" · ", symbols.ForceTexts)));
        }

        if (hexaMatrix is { Cores.Count: > 0 })
        {
            var maxed = hexaMatrix.Cores.Count(core => core.IsMaxed);
            results.Add(new DiagnosticItem("hexa", maxed == hexaMatrix.Cores.Count ? DiagnosticSeverity.Ok : DiagnosticSeverity.Info,
                $"HEXA 코어 {maxed} / {hexaMatrix.Cores.Count} 만렙", $"활성 코어 {hexaMatrix.Cores.Count}개"));
        }

        var unseen = string.Join(", ", missing);
        if (results.Count > 0)
        {
            if (missing.Count > 0) results.Add(new DiagnosticItem("missing", DiagnosticSeverity.Info, "아직 받지 않은 자료", unseen));
        }
        else if (basic is not null)
        {
            results.Add(missing.Count == 0
                ? new DiagnosticItem("ready", DiagnosticSeverity.Ok, "특이 사항 없음", $"장비·펫·캐시·심볼·{(scheduler is null ? "HEXA를" : "HEXA·일정을")} 모두 살펴봤습니다.")
                : new DiagnosticItem("ready", DiagnosticSeverity.Info, "받은 자료에서는 특이 사항 없음", $"아직 받지 않은 자료: {unseen}"));
        }

        return results;
    }

    /// <summary>주간 보스 화면처럼 등록한 보스 가운데 남은 것을 말한다. 상한을 채우지 않는 캐릭터도 등록한 것을 다 잡으면 끝이다. 등록한 보스가 없을 때만 상한까지 남은 수를 말한다.</summary>
    private static DiagnosticItem WeeklyBoss(CharacterScheduler scheduler, int cleared, int limit)
    {
        var remaining = scheduler.RemainingBosses();
        var shortened = SchedulerNames.Shorten(scheduler.Boss.Select(entry => entry.Name));
        var (weekly, monthly) = (Left("bossWeekly"), Left("bossMonthly"));
        var (kind, slots) = (weekly is null ? "월간" : "주간", Math.Max(limit - cleared, 0));
        var (isDone, title, names) = (weekly ?? monthly) switch
        {
            { Count: > 0 } left => (false, $"남은 {kind} 보스 {left.Count}마리", string.Join(", ", left)),
            _ when slots == 0 => (true, "주간 보스 결정석 완료", null),
            not null => (true, $"등록한 {kind} 보스를 다 잡았습니다", null),
            null => (false, $"주간 보스 결정석 {slots}개 남음", (string?)null),
        };
        var also = weekly is not null && monthly is { Count: > 0 } ? $"월간 보스 {string.Join(", ", monthly)} 남음" : null;
        // 수는 주간 보스의 것이라, 제목이 월간 보스면 무엇의 수인지 적는다.
        var count = $"{(weekly is null && monthly is not null ? "주간 보스 " : "")}{cleared} / {limit} 처치";
        return new DiagnosticItem("weekly-boss", isDone ? DiagnosticSeverity.Ok : DiagnosticSeverity.Info, title,
            string.Join(" · ", new[] { names, also, count }.OfType<string>()));

        // 같은 보스를 여러 난이도로 등록해도 한 마리다. 등록한 것이 없으면 null.
        List<string>? Left(string cycle) => CharacterScheduler.Registered(scheduler.Boss, cycle).Count == 0 ? null
            : [.. CharacterScheduler.Registered(remaining, cycle).Select(entry => shortened[entry.Name]).Distinct()];
    }
}

/// <summary>개요 화면에서 클립보드로 복사하는 캐릭터 요약 텍스트.</summary>
public static class CharacterSummaryText
{
    public static string Make(
        CharacterBasic basic,
        CharacterStat stat,
        ItemEquipment? equipment,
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
        // 심볼 밖에서 오르는 몫이 있어 심볼의 합이 아니라 스탯창의 값을 적는다.
        var forces = new[] { "아케인포스", "어센틱포스" }.Where(name => stat[name] is { Length: > 0 } and not "0").Select(name => $"{name} {stat[name]}").ToList();
        if (forces.Count > 0) lines.Add(string.Join(" / ", forces));
        if (scheduler is { WeeklyBossClearCount: { } cleared, WeeklyBossClearLimitCount: { } limit })
        {
            lines.Add($"주간 보스 결정석: {cleared} / {limit}");
        }
        return string.Join('\n', lines);
    }
}
