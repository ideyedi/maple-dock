using System.Globalization;
using MapleDock.Core.Models;

namespace MapleDock.Core.Bosses;

/// <param name="Text">"부족"이나 "흙도핑 부족"처럼 짧게.</param>
/// <param name="Verdict">글자색을 고를 때 쓴다. 셈하지 않았으면 null.</param>
public sealed record BossCutLine(string Text, BossVerdict? Verdict);

/// <summary>도핑 하나의 필요 전투력과, 내 전투력과 견준 결과.</summary>
/// <param name="Range">"3,800만~5,100만"처럼 필요 전투력.</param>
/// <param name="Text">"넉넉함"처럼 결과를 적은 말.</param>
public sealed record BossCutRow(string Doping, string Range, string Text, BossVerdict Verdict);

/// <summary>데미지가 들어가는 배율 한 줄.</summary>
/// <param name="Label">"배율"이나, 고른 물약의 방어율 무시까지 넣은 "물약 뒤".</param>
/// <param name="Text">"1.25배". 페이즈마다 다르면 필요 전투력을 셈할 때 쓰는 평균이다.</param>
/// <param name="Parts">"레벨 1.2 × 방어율 0.85 × 포스 1.1"처럼 배율의 내역. 페이즈마다 다르면 "페이즈마다 0.81~0.88배".</param>
public sealed record BossCutRate(string Label, string Text, string? Parts);

/// <summary>보스 한 칸에 보일 보스컷.</summary>
/// <param name="Rows">노도핑과, 흙도핑이나 고른 물약. 필요 전투력을 보이지 않는 보스면 비운다.</param>
/// <param name="Lines">필요 전투력 없이 결과나 까닭만 말할 때. 노도핑과 흙도핑이 같으면 하나만 둔다. 노도핑만 셈할 수 없으면 그 까닭이 Rows 와 함께 있다.</param>
/// <param name="Rates">들어갈 수 없는 보스면 비운다.</param>
/// <param name="Shortage">"포스 -180"처럼 짧게. 모자라지 않으면 null.</param>
public sealed record BossCutCell(IReadOnlyList<BossCutRow> Rows, IReadOnlyList<BossCutLine> Lines, string Tip, string? Shortage, bool IsWorthTrying)
{
    public IReadOnlyList<BossCutRate> Rates { get; init; } = [];
    public bool HasRows => Rows.Count > 0;
    public bool HasRates => Rates.Count > 0;
}

/// <summary>이 캐릭터의 스탯으로 보스마다 필요한 전투력을 셈해 화면에 적을 말로 바꾼다. 색은 화면이 정한다.</summary>
/// <param name="statFetchedAt">스탯을 받은 때. 화면에 보일 시간대로 바꿔 넘긴다.</param>
/// <param name="today">보스 표가 낡았는지 볼 때의 오늘.</param>
/// <param name="potions">고른 물약. null 이면 흙도핑으로 보인다.</param>
public sealed class BossCutModel(
    BossTable table, CombatState state, string job, DateTimeOffset statFetchedAt, GameDate today, IReadOnlyList<Potion>? potions = null)
{
    /// <summary>맞추는 데 쓴 기록이 몇 건 안 되는 전투력대. 이 밖은 더 어긋날 수 있다.</summary>
    private const long LeastPower = 20_000_000, MostPower = 300_000_000;

    /// <summary>스탯을 읽어 물약을 하나씩 셈할 수 있는가.</summary>
    public bool CanPickPotions => state.Damage is not null;

    /// <summary>같은 스탯에 물약만 바꾼 것. 물약을 셈할 수 없으면 그대로다.</summary>
    public BossCutModel With(IReadOnlyList<Potion> picked) => CanPickPotions ? new(table, state, job, statFetchedAt, today, picked) : this;

    private const string IgnoreText = "방무는 보스마다 효과가 달라 보스 칸에만 반영합니다";

    /// <summary>고른 물약이 내 데미지를 늘리는 정도. 방어율 무시는 보스마다 달라 여기에 넣지 않는다.</summary>
    public string? PotionText => potions switch
    {
        null => null,
        [] => "켠 물약이 없어 노도핑만 보입니다",
        _ when potions.All(potion => potion.OnlyIgnoresDefence) => $"내 도핑: {IgnoreText}",
        _ => $"내 도핑: 데미지 약 {Percent(potions)} ({table.Minutes}분 평균)"
            + (potions.Any(potion => potion.IgnoreDefence > 0) ? $" · {IgnoreText}" : ""),
    };

    /// <summary>고른 것과 상관없이 이 물약 하나만 먹었을 때. 합계(<see cref="PotionText"/>)와 같은 식이다. 물약을 셈할 수 없으면 null.</summary>
    public PotionGain? GainOf(Potion potion) =>
        !CanPickPotions ? null : potion.OnlyIgnoresDefence ? new("보스마다 다름", false) : new(Percent([potion]), true);

    /// <summary>물약마다의 숫자가 무엇인지. 고르는 칸의 맨 위에 둔다.</summary>
    public string GainNote => $"숫자는 그 물약 하나만 먹었을 때 늘어나는 데미지의 {table.Minutes}분 평균입니다. {IgnoreText}.";

    /// <summary>"장비에서 읽은 공격력% 95%"나 "공격력% 80%로 가정". 물약을 셈할 수 없으면 null.</summary>
    public string? AttackPercentText => state.Damage is { } stats ? GearAttackPercent.Text(stats.AttackPercent) : null;

    /// <summary>공격력%를 가정했을 때 어떻게 하면 읽는지. 일정에서는 장비를 새로 부르지 않는다.</summary>
    public string? GearHint => state.Damage is { AttackPercent: null } ? "장비 탭을 열면 장비에서 읽어 다시 계산합니다." : null;

    private string Percent(IReadOnlyCollection<Potion> active) =>
        PotionGain.Percent(BossCut.Gain(BossCut.Share(active, state.Damage!, table.Minutes), state.Power / 10_000d));

    public string PowerText { get; } = $"내 전투력 {PowerLabel(state.Power, 4, MidpointRounding.ToNegativeInfinity)}";

    /// <summary>이 캐릭터에게 식이 덜 맞을 까닭. 없으면 null.</summary>
    public string? Warning { get; } = WarningOf(job, state.Power);

    /// <summary>다음 목표 보스도 같은 까닭을 적는다.</summary>
    internal static string? WarningOf(string? job, long power) =>
        job is "제논" or "데몬어벤져" ? $"{job}{(job == "제논" ? "은" : "는")} 12월 17일에 전투력 계산이 바뀌어 덜 정확합니다"
        : power is < LeastPower or > MostPower ? "이 전투력대에서 혼자 잡은 기록이 적어 덜 정확합니다"
        : null;

    /// <summary>이 보스에 식이 덜 맞을 까닭. 없으면 null.</summary>
    internal static string? WarningOf(Boss boss) => boss.Clears == 0 ? "이 보스를 혼자 잡은 기록이 없어 덜 정확합니다" : null;

    /// <summary>보스 표가 낡았다는 한 줄. 아니면 null.</summary>
    public string? OldTableText { get; } = table.OldText(today);

    public string Basis { get; } = $"스탯 {statFetchedAt:M월 d일 HH:mm} 조회 · 보스 표 {table.Date:M월 d일} · 계산 근거";

    /// <summary>표에 없는 보스는 null.</summary>
    public BossCutCell? Cell(SchedulerEntry entry)
    {
        if (table.Find(entry.Name, entry.Difficulty) is not { } boss) return null;
        if (state.Level < boss.EntryLevel) return Blocked($"입장 {boss.EntryLevel}", $"레벨 {boss.EntryLevel}부터 들어갈 수 있습니다", null);
        var ignores = potions?.Any(potion => potion.IgnoreDefence > 0) ?? false;
        return Judge(boss) with { Rates = [Rate("배율", boss, state), .. ignores ? [Rate("물약 뒤", boss, state.With(potions!))] : (BossCutRate[])[]] };
    }

    private static BossCutRate Rate(string label, Boss boss, CombatState state)
    {
        var rates = boss.Phases.Select(phase => BossCut.Rate(boss.Force, phase, state)).ToList();
        var parts = rates.Select(rate => Parts(boss.Force, rate)).Distinct().ToList();
        var (least, most) = (Times(rates.Min(rate => rate.Total)), Times(rates.Max(rate => rate.Total)));
        return new(label, $"{Times(BossCut.Landed(boss, state))}배", parts.Count == 1 ? parts[0] : least == most ? null : $"페이즈마다 {least}~{most}배");
    }

    private BossCutCell Judge(Boss boss)
    {
        var required = boss.Phases.Max(phase => phase.Force);
        var owned = boss.Force == BossForce.Arcane ? state.Arcane : state.Authentic;
        var shortage = boss.Force != BossForce.None && owned < required ? $"포스 -{required - owned}" : null;
        List<string> facts =
        [
            .. boss.Note is { } note ? [note] : (string[])[],
            .. shortage is not null ? [$"{(boss.Force == BossForce.Arcane ? "아케인포스" : "어센틱포스")}가 {required - owned} 모자랍니다 ({owned} / {required})"] : (string[])[],
        ];
        if (BossCut.Lacking(boss, potions is null ? state : state.With(potions)) is { } lack)
        {
            var (text, tip) = Lack(lack, IgnoreGoal(boss, state, potions));
            return Blocked(text, string.Join('\n', [tip, .. facts]), shortage);
        }

        // 물약의 방어율 무시로만 절반을 넘으면 노도핑과 풀도핑은 셈할 수 없다.
        var bare = BossCut.Lacking(boss, state) is { } bareLack ? Lack(bareLack, IgnoreGoal(boss, state, null)) : ((string Text, string Tip)?)null;
        var none = BossCut.Make(boss, state, DopingKind.None, table.Minutes);
        var doped = potions is null ? BossCut.Make(boss, state, DopingKind.Cheap, table.Minutes)! : BossCut.Make(boss, state, potions, table.Minutes)!;
        var label = potions is null ? "흙도핑" : "내 도핑";
        var isDoped = potions is not [];
        var full = BossCut.Make(boss, state, DopingKind.Full, table.Minutes);
        var hasCut = boss.Caution != BossCaution.NoCut;
        // 식이 맞지 않는 보스는 노도핑으로도 아주 크게 남거나 도핑해도 아주 모자랄 때만 결과를 말한다.
        var isUnknown = !hasCut && none?.Verdict != BossVerdict.Ample && doped.Verdict != BossVerdict.Short;
        // 결론을 먼저, 그다음에 견줄 숫자 둘을 둔다. 셈한 과정은 적지 않는다.
        List<string> tips =
        [
            .. isUnknown ? (string[])[] : [Conclusion(doped.Verdict)],
            .. hasCut
                ? [PowerText, $"필요한 전투력 {Range(doped)} ({(isDoped ? label : "노도핑")})",
                    bare is { } why ? $"노도핑: {why.Tip}" : $"{(isDoped ? $"노도핑 {Range(none!)} · " : "")}풀도핑 {Range(full!)}"]
                : (string[])["이 보스는 계산이 실제와 잘 맞지 않아 필요한 전투력을 적지 않았습니다"],
            .. hasCut && WarningOf(boss) is { } warning ? [warning] : (string[])[],
            .. boss.Caution == BossCaution.Margin ? ["전투력이 남아도 실패할 수 있는 보스입니다"] : (string[])[],
            .. facts,
        ];
        if (isUnknown) return Blocked("어림 못 함", string.Join('\n', tips), shortage);
        return new BossCutCell(
            hasCut ? [.. none is null ? (BossCutRow[])[] : [Row("노도핑", none)], .. isDoped ? [Row(label, doped)] : (BossCutRow[])[]] : [],
            [
                .. bare is null ? (BossCutLine[])[] : [new($"노도핑 {bare.Value.Text}", null)],
                .. hasCut ? (BossCutLine[])[]
                    : none is null ? [Line(label + " ", doped)]
                    : none.Verdict == doped.Verdict ? [Line("", none)] : [Line("노도핑 ", none), Line(label + " ", doped)],
            ],
            string.Join('\n', tips), shortage, doped.Verdict is BossVerdict.Ample or BossVerdict.Varies);
    }

    /// <summary>방어율 무시가 모자랄 때 얼마까지 올려야 하는지. 더해지지 않고 곱해지는 값이라 몇 % 를 더하라고 하지 않는다. 얼마로도 안 되면 null.</summary>
    /// <param name="potions">켠 물약. 방무가 붙은 것이 있으면 그것까지 넣은 값이라고 적는다.</param>
    internal static string? IgnoreGoal(Boss boss, CombatState state, IReadOnlyList<Potion>? potions)
    {
        var drunk = potions?.Any(potion => potion.IgnoreDefence > 0) == true ? state.With(potions) : state;
        if (BossCut.IgnoreNeeded(boss, drunk) is not { } needed) return null;
        // 지금 값은 내려 적어, 모자란데 넘긴 것처럼 보이지 않게 한다. 나눗셈의 끝자리에 흔들리지 않게 먼저 다듬는다.
        var owned = Math.Floor(Math.Round(drunk.IgnoreDefence * 100, 4)) / 100;
        return $"방어율 무시 {Ignore(needed)}부터 (지금\u00a0{Ignore(owned)}{(drunk == state ? "" : ", 물약\u00a0포함")})";

        static string Ignore(double percent) => percent.ToString("0.##", CultureInfo.InvariantCulture) + "%";
    }

    /// <param name="ignoreGoal"><see cref="IgnoreGoal"/>.</param>
    private static (string Text, string Tip) Lack(BossLack lack, string? ignoreGoal) => lack switch
    {
        BossLack.Level => ("레벨 부족", "레벨이 너무 낮아 데미지가 들어가지 않습니다"),
        BossLack.Force => ("포스 부족", "포스가 모자라 데미지가 절반도 안 들어갑니다"),
        _ => ("방무 부족", (ignoreGoal is null ? "방어율 무시가 모자라 " : $"{ignoreGoal}. 지금은 ") + "데미지가 절반도 안 들어갑니다. 스킬에 붙은 방어율 무시는 빠져 있어 실제와 다를 수 있습니다"),
    };

    private static string Conclusion(BossVerdict verdict) => $"{Text(verdict)}: " + verdict switch
    {
        BossVerdict.Ample => "혼자 잡을 수 있습니다",
        BossVerdict.Varies => "전투력은 되지만 실패할 수도 있습니다",
        BossVerdict.Tight => "혼자 잡기에는 조금 모자랍니다",
        _ => "혼자 잡기에는 많이 모자랍니다",
    };

    /// <summary>좁은 칸에서는 × 앞에서만 줄이 바뀐다.</summary>
    private static string Parts(BossForce force, BossRate rate) =>
        $"레벨\u00a0{Times(rate.Level)} ×\u00a0방어율\u00a0{Times(rate.Defence)}{(force == BossForce.None ? "" : $" ×\u00a0포스\u00a0{Times(rate.Force)}")}";

    private static string Times(double rate) => Math.Round(rate, 2, MidpointRounding.AwayFromZero).ToString("0.##", CultureInfo.InvariantCulture);

    private static BossCutCell Blocked(string text, string tip, string? shortage) => new([], [new BossCutLine(text, null)], tip, shortage, false);

    private static BossCutRow Row(string doping, BossCut cut) => new(doping, Range(cut), Text(cut.Verdict), cut.Verdict);

    private static BossCutLine Line(string doping, BossCut cut) => new(doping + Text(cut.Verdict), cut.Verdict);

    private static string Text(BossVerdict verdict) => verdict switch
    {
        BossVerdict.Ample => "넉넉함",
        BossVerdict.Varies => "갈림",
        BossVerdict.Tight => "빠듯함",
        _ => "부족",
    };

    /// <summary>
    /// 어림한 값은 두 자리까지만 보인다. 그 아래는 맞는다고 할 수 없다.
    /// 필요 전투력은 올리고 내 전투력은 내려, 보이는 숫자로 앞값을 넘겼으면 결과도 빠듯함이나 부족이 아니다.
    /// </summary>
    internal static string Range(BossCut cut) => Range(cut.Low, cut.High, MidpointRounding.ToPositiveInfinity);

    /// <summary>"실전 예상 DPS 약 1,500억~1,900억". 전투력을 읽지 못했거나 1만도 되지 않으면 null.</summary>
    public static string? DpsText(long? power) =>
        power is > 0 and var known && BossCut.DamagePerSecond(known) is { Low: >= 10_000 } dps
            ? $"실전 예상 DPS 약 {Range(dps.Low, dps.High, MidpointRounding.AwayFromZero)}"
            : null;

    private static string Range(double from, double to, MidpointRounding rounding)
    {
        var (low, high) = (PowerLabel(from, 2, rounding), PowerLabel(to, 2, rounding));
        return low == high ? low : $"{low}~{high}";
    }

    internal static string PowerLabel(double power, int digits, MidpointRounding rounding)
    {
        var tens = power / 10_000;
        var step = Math.Pow(10, Math.Max(0, Math.Floor(Math.Log10(Math.Max(1, tens))) + 1 - digits));
        var rounded = Math.Round(tens / step, rounding) * step;
        if (rounded >= 100_000_000) return $"{(rounded / 100_000_000).ToString("#,0.####", CultureInfo.InvariantCulture)}조";
        return rounded >= 10_000 ? $"{(rounded / 10_000).ToString("#,0.####", CultureInfo.InvariantCulture)}억" : $"{rounded.ToString("#,0", CultureInfo.InvariantCulture)}만";
    }
}
