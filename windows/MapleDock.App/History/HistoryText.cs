using System.Globalization;
using MapleDock.App.Overview;
using MapleDock.App.Shared;
using MapleDock.Core.Models;
using MapleDock.Core.Storage;

namespace MapleDock.App.History;

/// <param name="PowerText">이 변경 하나만 있던 날이면 그날 달라진 전투력. 아니면 비어 있다. 두 날을 견준 전투력의 줄에서는 그 차이다.</param>
/// <param name="PowerDelta">글자색을 고를 값.</param>
internal sealed record ChangeLineModel(string Label, string Title, IReadOnlyList<string> Details, string PresetText, string PowerText, long PowerDelta)
{
    public bool HasDetails => Details.Count > 0;
    public bool HasPresetText => PresetText.Length > 0;
    public bool HasPowerText => PowerText.Length > 0;
}

/// <summary>달라진 스탯 하나. "STR", "40,000 → 40,500", "+500".</summary>
/// <param name="Delta">글자색을 고를 값.</param>
internal sealed record StatLineModel(string Label, string Text, string ChangeText, long Delta);

/// <summary>원인 하나로 달라진 전투력.</summary>
internal sealed record PowerShareModel(string Caption, string Text);

/// <summary>한 프리셋의 합계와 원인별 합.</summary>
/// <param name="Total">글자색을 고를 값.</param>
internal sealed record PowerTotalModel(string Caption, long Total, string TotalText, IReadOnlyList<PowerShareModel> Shares);

/// <summary>가장 크게 오른 날 한 줄.</summary>
internal sealed record LargestGainModel(GameDate Date, string DateText, string ChangeText, string CauseText)
{
    /// <summary>누르면 그날의 줄로 간다.</summary>
    public string AccessibleName => $"{DateText} {ChangeText} {CauseText}";
}

/// <summary>기록이 있는 기간의 전투력 변화.</summary>
/// <param name="Totals">견준 날이 있는 프리셋마다 한 줄. 서로 다른 프리셋의 것은 더하지 않는다.</param>
/// <param name="SkippedText">바로 앞이 아닌 기록과 견준 날 가운데 심볼·HEXA 를 받지 않아 원인을 다 알지 못하는 날이 있으면 그 수. 그런 날의 것은 따로 받지 않는다.</param>
internal sealed record HistorySummary(
    string PeriodText, IReadOnlyList<PowerTotalModel> Totals, string? SkippedText, IReadOnlyList<LargestGainModel> Largest)
{
    public const string Note = "전투력은 같은 프리셋의 앞 기록과 견줍니다. 유니온·어빌리티·스킬처럼 기록에 남지 않는 변화는 '그 밖'에 들어갑니다.";

    public bool HasLargest => Largest.Count > 0;

    /// <summary>견줄 수 있는 날이 하나도 없으면 숫자가 모두 0 이라 보일 것이 없다. 그때는 null.</summary>
    /// <param name="logs">최근 날짜부터. 프리셋을 골랐으면 <see cref="DayLog.ForPreset"/> 로 거른 것이다.</param>
    /// <param name="preset">고른 프리셋. 전체면 null.</param>
    /// <param name="first">기간의 첫날. 견주기는 모든 날로 해 두고 여기서 자르므로, 첫날의 변화도 기간 앞의 기록과 견준 그대로 남는다.</param>
    public static HistorySummary? From(IReadOnlyList<DayLog> logs, int? preset, GameDate? first = null)
    {
        // 프리셋이 여럿일 때만 어느 프리셋의 것인지 적는다. 기간에 하나만 들어도 적는다.
        var isMixed = preset is null && PresetPower.Choices(logs.Select(log => log.Record)).Count > 0;
        if (first is { } day) logs = [.. logs.TakeWhile(log => log.Record.Date >= day)];
        List<DayLog> changed = [.. logs.Where(log => log.Gain is not null)];
        if (changed.Count == 0) return null;
        List<GameDate> dates = [.. logs.Where(log => preset is null || log.Record.Preset == preset).Select(log => log.Record.Date)];
        var skipped = changed.Count(log => log.SkipsForPower && log.MissesDetail);
        return new HistorySummary(
            $"{dates[^1].ShortText()} ~ {dates[0].ShortText()}",
            [
                .. logs.Where(log => log.PowerSince is not null).GroupBy(log => log.Record.Preset).OrderBy(group => group.Key).Select(group =>
                {
                    var summary = PowerGainSummary.From(group);
                    return new PowerTotalModel(
                        isMixed ? $"프리셋 {group.Key} 합계" : "합계", summary.Total, PowerWording.Signed(summary.Total),
                        [.. summary.Shares.Select(share => new PowerShareModel(PowerWording.Caption(share), PowerWording.Signed(share.Change)))]);
                }),
            ],
            skipped > 0 ? $"바로 앞이 아닌 기록과 견준 {skipped}일은 심볼·HEXA 기록을 받지 않아 원인에서 빠졌을 수 있습니다." : null,
            [
                .. PowerGainSummary.From(changed).Largest.Select(gain => new LargestGainModel(
                    gain.Date, gain.Date.ShortText(), PowerWording.Change(gain),
                    (isMixed ? $"프리셋 {gain.Preset} · " : "") + PowerWording.Cause(gain))),
            ]);
    }

    /// <summary>기록이 하나도 없을 때의 안내. 기록 채우기는 옆 화면인 추이에 있다.</summary>
    public const string EmptyText = "추이에서 기록 채우기를 누르면 날짜별 변화가 나옵니다.";

    /// <summary>고른 기간에 저장된 날이 없다.</summary>
    public const string NoDaysText = "이 기간에는 기록이 없습니다.";

    /// <summary>고른 기간에 기록은 있는데 요약할 것이 없다. 프리셋이 달라 견주지 못한 날도 있어 전투력이 그대로라고는 하지 않는다.</summary>
    public const string NoGainText = "이 기간에는 같은 프리셋에서 달라진 전투력이 없습니다.";

    /// <summary>추이를 여는 버튼. 성장 탭을 눌러서는 마지막에 본 기록이 다시 열린다.</summary>
    public const string OpenGrowthText = "추이 열기";

    /// <summary>심볼·HEXA 기록을 받지 않아 원인을 다 알지 못하는 날이 있으면 채우는 법을 알린다.</summary>
    public static string? MissingText(int days) =>
        days > 0 ? $"{days}일은 심볼·HEXA 기록을 받지 않아 원인에서 빠졌을 수 있습니다. 추이의 기록 채우기로 받습니다." : null;
}

internal sealed class DayRowModel
{
    public required GameDate Date { get; init; }
    public required string DateText { get; init; }
    public required string LevelText { get; init; }
    public required string PowerText { get; init; }
    public required string? PowerChange { get; init; }
    /// <summary>글자색을 고를 값. 견주지 않은 날은 0.</summary>
    public required long PowerDelta { get; init; }
    public required string? CauseText { get; init; }
    public required string? GapText { get; init; }
    public required string? PresetChange { get; init; }
    public required IReadOnlyList<ChangeLineModel> Changes { get; init; }
    /// <summary>앞 기록과 달라진 것이 하나라도 있는 날.</summary>
    public required bool HasChange { get; init; }
    /// <summary>전투력이 달라진 날에, 전투력을 견준 기록보다 달라진 스탯. 펼쳐야 보인다.</summary>
    public required IReadOnlyList<StatLineModel> Stats { get; init; }
    /// <summary>전투력이 달라졌는데 보일 스탯이 없는 까닭.</summary>
    public required string? NoStatsText { get; init; }

    public const string StatsNote = "조회할 때 걸려 있던 버프가 섞일 수 있어, 모두 성장한 값은 아닐 수 있습니다.";

    public string StatsTitle => $"달라진 스탯 {Stats.Count}개";
    public bool HasStats => Stats.Count > 0;
    /// <summary>스탯을 펼쳐 두었다. 줄을 더 보여도 남는다.</summary>
    public bool ShowsStats { get; set; }
    public bool HasNoStatsText => NoStatsText is not null;

    public bool HasPowerChange => PowerChange is not null;
    public bool HasCause => CauseText is not null;
    public bool HasGap => GapText is not null;
    public bool HasPresetChange => PresetChange is not null;

    /// <param name="preset">고른 프리셋. 전체면 null.</param>
    /// <param name="isCut">앞의 날을 빼고 만든 기록이다. 그러면 첫 기록인지 알 수 없어 적지 않는다.</param>
    public static DayRowModel From(DayLog log, int? preset, bool isCut = false)
    {
        var record = log.Record;
        var levelText = record.Level is { } level
            ? record.ExperienceRate is { } rate
                ? $"Lv. {level} {GameDateText.ExperienceRate(rate)}%"
                : $"Lv. {level}"
            : "-";

        var gain = log.Gain;

        string? presetChange = log.Previous?.Preset is { } oldPreset && record.Preset is { } newPreset && oldPreset != newPreset
            ? $"{oldPreset} → {newPreset}"
            : null;

        List<string> gaps = [];
        if (log.Previous is null)
        {
            if (!isCut) gaps.Add("첫 기록");
        }
        else if (log.Previous.Date.AddDays(1) != record.Date) gaps.Add($"{log.Previous.Date.ShortText()} 기록과 비교");
        if (gain is not null && log.SkipsForPower) gaps.Add($"{(gain.Stats is null ? "전투력은" : "전투력과 스탯은")} {log.PowerSince?.ShortText()} 기록과 비교");

        // 달라진 까닭이 하나뿐이고 그것이 이날의 줄에 있으면, 달라진 전투력을 그 줄에 붙인다. 여럿이면 어느 것의 몫인지 가를 수 없다.
        // 더 앞의 기록과 견준 날의 변경은 이날의 줄과 다른 것이라 붙지 않고 머리줄에 나온다.
        object? only = gain switch
        {
            { Cause: PowerCause.Gear, Gear: [var gear] } when log.Gear.Any(change => ReferenceEquals(change, gear)) => gear,
            { Cause: PowerCause.Symbol } when ReferenceEquals(gain.Symbols, log.Symbols) && log.Symbols is [var symbol] => symbol,
            { Cause: PowerCause.Hexa } when ReferenceEquals(gain.Hexa, log.Hexa) && log.Hexa is [var core] => core,
            _ => null,
        };

        // 전투력의 증감이 비는 까닭.
        string? noGain = record.Preset is not { } applied ? null
            : preset is not null && applied != preset ? $"프리셋 {applied} 적용 중"
            : record.CombatPower is not null && log.PowerSince is null && log.Previous is not null && !isCut ? $"프리셋 {applied}의 첫 기록"
            : null;

        // 전투력이 달라졌는데 스탯을 보일 수 없는 까닭. 스탯을 받지 않은 날은 까닭도 모르므로 적지 않는다.
        string? noStats = gain is not null ? gain.Stats is [] ? "견준 스탯은 그대로입니다." : null
            : log.PowerSince is not null || log.Previous is not { CombatPower: { } oldPower } || record.CombatPower is not { } power || oldPower == power ? null
            : record.Preset is null || log.Previous.Preset is null ? "프리셋을 몰라 스탯을 견주지 않았습니다."
            : presetChange is not null ? "앞 기록과 프리셋이 달라 스탯을 견주지 않았습니다."
            : null;

        return new DayRowModel
        {
            Date = record.Date,
            DateText = record.Date.LongText(),
            LevelText = levelText,
            PowerText = record.CombatPower?.ToKoreanGrouped() ?? "-",
            PowerChange = gain is null ? null : PowerWording.Change(gain),
            PowerDelta = gain?.Change ?? 0,
            // 하나뿐인 변경은 아래 줄에 전투력과 함께 나오므로 머리줄에서 되풀이하지 않는다.
            CauseText = gain is null ? noGain : only is null ? PowerWording.Cause(gain) : null,
            GapText = gaps.Count > 0 ? string.Join(" · ", gaps) : null,
            PresetChange = presetChange,
            Changes =
            [
                .. log.Gear.Select(change => ToGearLine(change, ReferenceEquals(change, only) ? gain : null)),
                .. log.Symbols.Select(change => ToLevelLine("심볼", change, ReferenceEquals(change, only) ? gain : null)),
                .. log.Hexa.Select(change => ToLevelLine("HEXA", change, ReferenceEquals(change, only) ? gain : null)),
            ],
            HasChange = gain is not null || log.Gear.Count > 0 || log.Symbols.Count > 0 || log.Hexa.Count > 0 || presetChange is not null
                || (log.Previous?.Level is { } before && record.Level is { } after && before != after),
            Stats = [.. (gain?.Stats ?? []).Select(ToStatLine)],
            NoStatsText = noStats,
        };
    }

    internal static StatLineModel ToStatLine(StatChange change)
    {
        var delta = change.After - change.Before;
        return new StatLineModel(
            change.Name, $"{Text(change.Before, change.Unit)} → {Text(change.After, change.Unit)}",
            // 비율끼리의 차이는 %p 다.
            (delta > 0 ? "+" : "-") + Text(Math.Abs(delta), change.Unit == "%" ? "%p" : change.Unit), Math.Sign(delta));

        static string Text(decimal value, string unit) => StatGroup.Text(value.ToString(CultureInfo.InvariantCulture), unit);
    }

    internal static ChangeLineModel ToGearLine(GearChange change, PowerGain? gain)
    {
        var details = new List<string>();
        if (change.Before is { } b && change.After is { } a && b.Name == a.Name)
        {
            if (b.Starforce != a.Starforce) details.Add($"스타포스 {b.Starforce} → {a.Starforce}");
            if (b.Additional is { } old && a.Additional is { } current && old != current) details.Add($"추가옵션 {OrNone(old)} → {OrNone(current)}");
            AddPotentialDiff(details, "잠재능력", b.Potential, a.Potential);
            AddPotentialDiff(details, "에디셔널", b.AdditionalPotential, a.AdditionalPotential);
            if (b.SpecialRingLevel is { } low && a.SpecialRingLevel is { } high && low != high) details.Add($"특수 반지 레벨 {low} → {high}");
        }

        var presetText = change.Presets.Count < 3
            ? "프리셋 " + string.Join("·", change.Presets)
            : "";

        return new ChangeLineModel(
            change.Slot, PowerWording.Title(change), details, presetText,
            gain is null ? "" : $"전투력 {PowerWording.Signed(gain.Change)}", gain?.Change ?? 0);

        static string OrNone(string options) => options.Length == 0 ? "없음" : options;
    }

    internal static ChangeLineModel ToLevelLine(string label, LevelChange change, PowerGain? gain) => new(
        label, PowerWording.Title(change), [], "",
        gain is null ? "" : $"전투력 {PowerWording.Signed(gain.Change)}", gain?.Change ?? 0);

    private static void AddPotentialDiff(List<string> lines, string title, Potential? before, Potential? after)
    {
        if (Equals(before, after)) return;
        var options = after is null ? "" : string.Join(", ", after.Lines);
        var grade = before?.Grade == after?.Grade
            ? after?.Grade ?? ""
            : $"{before?.Grade ?? "없음"} → {after?.Grade ?? "없음"}";
        lines.Add($"{title} {grade}" + (options.Length == 0 ? "" : $": {options}"));
    }
}

/// <summary>고른 두 날을 견준 한 장.</summary>
/// <param name="Changes">전투력이 맨 앞이다. 견주지 못했으면 없다.</param>
/// <param name="Notes">견주지 못한 것과 그 까닭.</param>
/// <param name="SameText">견준 것이 모두 그대로일 때의 글.</param>
internal sealed record DayComparisonModel(
    string PeriodText, IReadOnlyList<ChangeLineModel> Changes, IReadOnlyList<StatLineModel> Stats, IReadOnlyList<string> Notes, string? SameText)
{
    public const string Title = "두 날 비교", StartLabel = "시작 날", EndLabel = "끝 날";

    /// <summary>같은 날을 골랐다.</summary>
    public const string SameDayText = "서로 다른 두 날을 골라 주세요.";

    public bool HasStats => Stats.Count > 0;
    public string StatsTitle => $"달라진 스탯 {Stats.Count}개";
    public bool HasSameText => SameText is not null;

    public static DayComparisonModel From(DayComparison days)
    {
        var (before, after) = (days.Before, days.After);
        List<string> notes = [];
        if (before.Preset is null || after.Preset is null) notes.Add("프리셋을 몰라 전투력과 스탯은 견주지 않았습니다.");
        else if (!days.IsSamePreset) notes.Add($"프리셋이 달라({before.Preset} → {after.Preset}) 전투력과 스탯은 견주지 않았습니다.");
        foreach (var lacks in days.Lacks.GroupBy(lack => (lack.IsBefore, lack.IsAfter)))
        {
            var parts = string.Join("·", lacks.Select(lack => Name(lack.Part))).Replace("HEXA 코어·HEXA 스탯", "HEXA");
            var when = lacks.Key is (true, true) ? "두 날 모두" : $"{(lacks.Key.IsBefore ? before : after).Date.ShortText()}에";
            notes.Add($"{parts} 기록이 {when} 없어 견주지 않았습니다.");
        }
        List<ChangeLineModel> changes =
        [
            .. days.Gear.Select(change => DayRowModel.ToGearLine(change, null)),
            .. days.Symbols.Select(change => DayRowModel.ToLevelLine("심볼", change, null)),
            .. days.Hexa.Select(change => DayRowModel.ToLevelLine("HEXA", change, null)),
        ];
        var isSame = days.ComparesAny && days.Gain is null && changes.Count == 0 && days.Stats is not { Count: > 0 };
        if (days.KnowsPower)
        {
            changes.Insert(0, new(
                "전투력", $"{before.CombatPower!.Value.ToKoreanGrouped()} → {after.CombatPower!.Value.ToKoreanGrouped()}", [], "",
                days.Gain is { } gain ? PowerWording.Change(gain) : "그대로", days.Gain?.Change ?? 0));
        }
        return new(
            $"{before.Date.ShortText()} → {after.Date.ShortText()}", changes, [.. (days.Stats ?? []).Select(DayRowModel.ToStatLine)], notes,
            isSame ? "견준 것은 모두 그대로입니다." : null);

        static string Name(DayPart part) => part switch
        {
            DayPart.Gear => "장비",
            DayPart.Symbol => "심볼",
            DayPart.Hexa => "HEXA 코어",
            DayPart.HexaStat => "HEXA 스탯",
            DayPart.Power => "전투력",
            _ => "스탯",
        };
    }
}

/// <summary>전투력 변화를 글로 옮긴다.</summary>
internal static class PowerWording
{
    public static string Signed(long change) => (change > 0 ? "+" : "") + change.ToKoreanGrouped();

    /// <summary>"+12만 3456 (+1.2%)". 비율이 너무 작으면 뺀다.</summary>
    public static string Change(PowerGain gain) => Math.Abs(gain.Percent) >= 0.05
        ? $"{Signed(gain.Change)} ({(gain.Change > 0 ? "+" : "")}{GameDateText.DecimalOne(gain.Percent)}%)"
        : Signed(gain.Change);

    /// <summary>그날 바뀐 것을 모두 적는다. "장비 2곳 변경, 레벨업".</summary>
    public static string Cause(PowerGain gain) => gain.Causes.Count == 0
        ? "그 밖의 변화"
        : string.Join(", ", gain.Causes.Select(cause => cause switch
        {
            PowerCause.Gear when gain.Gear is [var only] => Title(only),
            PowerCause.Gear => $"장비 {gain.Gear.Count}곳 변경",
            PowerCause.Level => "레벨업",
            PowerCause.Symbol => "심볼",
            _ => "HEXA",
        }));

    public static string Caption(PowerShare share) => share.Cause switch
    {
        PowerCause.Gear => $"장비를 바꾼 {share.Days}일",
        PowerCause.Level => $"레벨업한 {share.Days}일",
        PowerCause.Symbol => $"심볼을 올린 {share.Days}일",
        PowerCause.Hexa => $"HEXA를 올린 {share.Days}일",
        PowerCause.Mixed => $"여러 가지가 바뀐 {share.Days}일",
        _ => $"그 밖 {share.Days}일",
    };

    /// <summary>"세르니움 5 → 6". 게임의 이름 앞에 붙는 "어센틱심볼 : " 은 뺀다.</summary>
    public static string Title(LevelChange change)
    {
        var colon = change.Name.IndexOf(" : ", StringComparison.Ordinal);
        var name = colon < 0 ? change.Name : change.Name[(colon + 3)..];
        return (change.Before, change.After) switch
        {
            ({ } before, { } after) => $"{name} {before} → {after}",
            (null, { } after) => $"{name} {after} 새로 생김",
            _ => $"{name} 없어짐",
        };
    }

    public static string Title(GearChange change) => (change.Before, change.After) switch
    {
        ({ } before, { } after) when before.Name != after.Name => $"{Name(before)} → {Name(after)}",
        ({ } before, null) => $"{Name(before)} 해제",
        (null, { } after) => $"{Name(after)} 착용",
        ({ } before, { } after) when before.Starforce != after.Starforce => $"{after.Name} ★{before.Starforce} → ★{after.Starforce}",
        (_, { } after) => after.Name,
        (null, null) => "",
    };

    private static string Name(GearState state) => state.Starforce > 0 ? $"{state.Name} ★{state.Starforce}" : state.Name;
}
