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

/// <summary>보스 한 칸에 보일 보스컷.</summary>
/// <param name="Rows">노도핑과, 흙도핑이나 고른 물약. 필요 전투력을 보이지 않는 보스면 비운다.</param>
/// <param name="Lines">필요 전투력 없이 결과나 까닭만 말할 때. Rows 가 있으면 비운다. 노도핑과 흙도핑이 같으면 하나만 둔다.</param>
/// <param name="Rate">"1.25배"처럼 데미지가 들어가는 배율. 페이즈마다 다르면 "0.81~0.88배". 들어갈 수 없는 보스면 null.</param>
/// <param name="RateParts">"레벨 1.2 × 방어율 0.85 × 포스 1.1"처럼 배율의 내역. 페이즈마다 다르면 null 이고 Tip 에만 있다.</param>
/// <param name="Shortage">"포스 -180"처럼 짧게. 모자라지 않으면 null.</param>
public sealed record BossCutCell(IReadOnlyList<BossCutRow> Rows, IReadOnlyList<BossCutLine> Lines, string Tip, string? Shortage, bool IsWorthTrying,
    string? Rate = null, string? RateParts = null)
{
    public bool HasRows => Rows.Count > 0;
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

    private const string IgnoreText = "방무 물약의 효과는 보스마다 달라 아래 칸에만 넣습니다";

    /// <summary>고른 물약이 내 데미지를 늘리는 정도. 방어율 무시는 보스마다 달라 여기에 넣지 않는다.</summary>
    public string? PotionText => potions switch
    {
        null => null,
        [] => "켠 물약이 없어 노도핑만 보입니다",
        _ when potions.All(potion => potion.IgnoreDefence > 0) => $"내 도핑: {IgnoreText}",
        _ => $"내 도핑: 데미지 약 +{((BossCut.Gain(BossCut.Share(potions, state.Damage!, table.Minutes), state.Power / 10_000d) - 1) * 100).ToString("0.0", CultureInfo.InvariantCulture)}% ({table.Minutes}분 평균)"
            + (potions.Any(potion => potion.IgnoreDefence > 0) ? $" · {IgnoreText}" : ""),
    };

    public string PowerText { get; } = $"내 전투력 {PowerLabel(state.Power, 4, MidpointRounding.ToNegativeInfinity)}";

    /// <summary>이 캐릭터에게 식이 덜 맞을 까닭. 없으면 null.</summary>
    public string? Warning { get; } =
        job is "제논" or "데몬어벤져" ? $"{job}{(job == "제논" ? "은" : "는")} 12월 17일에 전투력 계산이 바뀌어 더 어긋날 수 있습니다"
        : state.Power is < LeastPower or > MostPower ? "이 전투력대에서 혼자 잡은 기록이 적어 더 어긋날 수 있습니다"
        : null;

    /// <summary>보스 표가 낡았다는 한 줄. 아니면 null.</summary>
    public string? OldTableText { get; } = table.OldText(today);

    public string Basis { get; } = $"스탯 {statFetchedAt:M월 d일 HH:mm} 조회 · 보스 표 {table.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)} · 셈한 근거";

    /// <summary>표에 없는 보스는 null.</summary>
    public BossCutCell? Cell(SchedulerEntry entry)
    {
        if (table.Find(entry.Name, entry.Difficulty) is not { } boss) return null;
        if (state.Level < boss.EntryLevel) return Blocked($"입장 {boss.EntryLevel}", $"레벨 {boss.EntryLevel}부터 들어갈 수 있습니다", null);

        var rates = boss.Phases.Select(phase => BossCut.Rate(boss.Force, phase, state)).ToList();
        var parts = rates.Select(rate => Parts(boss.Force, rate)).ToList();
        var isSame = parts.Distinct().Count() == 1;
        var (least, most) = (Times(rates.Min(rate => rate.Total)), Times(rates.Max(rate => rate.Total)));
        return Judge(boss) with { Rate = least == most ? $"{least}배" : $"{least}~{most}배", RateParts = isSame ? parts[0] : null };
    }

    private BossCutCell Judge(Boss boss)
    {
        var required = boss.Phases.Max(phase => phase.Force);
        var owned = boss.Force == BossForce.Arcane ? state.Arcane : state.Authentic;
        var shortage = boss.Force != BossForce.None && owned < required ? $"포스 -{required - owned}" : null;
        List<string> facts =
        [
            .. RateFacts(boss),
            .. boss.Note is { } note ? [note] : (string[])[],
            .. boss.Force != BossForce.None ? [$"{(boss.Force == BossForce.Arcane ? "아케인포스" : "어센틱포스")} {owned} / {required}"] : (string[])[],
            $"HP 약 {HpText(boss.Hp)} · {table.Minutes}분 · 최대 {boss.Party}명",
        ];
        if (BossCut.Lacking(boss, state) is { } lack)
        {
            var (text, tip) = lack switch
            {
                BossLack.Level => ("레벨 부족", "레벨이 너무 낮아 데미지가 들어가지 않습니다"),
                BossLack.Force => ("포스 부족", "방어율과 포스로 데미지가 절반 넘게 깎입니다. 포스가 더 모자랍니다"),
                _ => ("방무 부족", "방어율과 포스로 데미지가 절반 넘게 깎입니다. 방어율 무시가 더 모자랍니다. 스킬에 붙은 방어율 무시는 스탯창에 없어 실제와 다를 수 있습니다"),
            };
            return Blocked(text, string.Join('\n', [tip, .. facts]), shortage);
        }

        var none = BossCut.Make(boss, state, DopingKind.None, table.Minutes)!;
        var doped = potions is null ? BossCut.Make(boss, state, DopingKind.Cheap, table.Minutes)! : BossCut.Make(boss, state, potions, table.Minutes)!;
        var label = potions is null ? "흙도핑" : "내 도핑";
        var isDoped = potions is not [];
        var full = BossCut.Make(boss, state, DopingKind.Full, table.Minutes)!;
        var hasCut = boss.Caution != BossCaution.NoCut;
        List<string> tips =
        [
            .. hasCut
                ? [$"혼자 {table.Minutes}분에 잡는 데 필요한 전투력", $"노도핑 {Range(none)}", .. isDoped ? [$"{label} {Range(doped)}{Names()}"] : (string[])[], $"풀도핑 {Range(full)} (다른 사이트의 컷은 대개 이 기준)"]
                : (string[])["이 보스나 이 보스의 다른 난이도에서 셈한 값이 실제 기록이나 다른 사이트의 컷과 맞지 않아 필요 전투력을 보이지 않습니다"],
            .. !hasCut ? (string[])[]
                : [boss.Clears > 0 ? $"이 보스를 혼자 잡은 기록 {boss.Clears}건이 식에 들어 있습니다" : "이 보스를 혼자 잡은 기록은 식에 들어 있지 않습니다. 다른 보스의 기록에 맞춘 식으로 셈했습니다"],
            .. boss.Caution == BossCaution.Margin ? ["전투력이 남아도 실패할 수 있는 보스입니다"] : (string[])[],
            .. facts,
        ];
        // 식이 맞지 않는 보스는 노도핑으로도 아주 크게 남거나 도핑해도 아주 모자랄 때만 결과를 말한다.
        if (!hasCut && none.Verdict != BossVerdict.Ample && doped.Verdict != BossVerdict.Short) return Blocked("어림 못 함", string.Join('\n', tips), shortage);
        return new BossCutCell(
            hasCut ? [Row("노도핑", none), .. isDoped ? [Row(label, doped)] : (BossCutRow[])[]] : [],
            hasCut ? [] : none.Verdict == doped.Verdict ? [Line("", none)] : [Line("노도핑 ", none), Line(label + " ", doped)],
            string.Join('\n', tips), shortage, doped.Verdict is BossVerdict.Ample or BossVerdict.Varies);
    }

    private string Names() => potions is null ? "" : $" ({string.Join(", ", potions.Select(potion => potion.Name))})";

    /// <summary>페이즈마다 다르면 한 줄씩.</summary>
    private IEnumerable<string> RateFacts(Boss boss)
    {
        var lines = boss.Phases.Select(phase => BossCut.Rate(boss.Force, phase, state)).Select(rate => $"{Times(rate.Total)}배 ({Parts(boss.Force, rate)})").ToList();
        return lines.Distinct().Count() == 1 ? [$"배율 {lines[0]}"] : lines.Select((line, index) => $"{index + 1}페이즈 배율 {line}");
    }

    private static string Parts(BossForce force, BossRate rate) =>
        $"레벨 {Times(rate.Level)} × 방어율 {Times(rate.Defence)}{(force == BossForce.None ? "" : $" × 포스 {Times(rate.Force)}")}";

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
    internal static string Range(BossCut cut)
    {
        var (low, high) = (PowerLabel(cut.Low, 2, MidpointRounding.ToPositiveInfinity), PowerLabel(cut.High, 2, MidpointRounding.ToPositiveInfinity));
        return low == high ? low : $"{low}~{high}";
    }

    internal static string PowerLabel(long power, int digits, MidpointRounding rounding)
    {
        var tens = power / 10_000d;
        var step = Math.Pow(10, Math.Max(0, Math.Floor(Math.Log10(Math.Max(1, tens))) + 1 - digits));
        var rounded = Math.Round(tens / step, rounding) * step;
        return rounded >= 10_000 ? $"{(rounded / 10_000).ToString("#,0.####", CultureInfo.InvariantCulture)}억" : $"{rounded.ToString("#,0", CultureInfo.InvariantCulture)}만";
    }

    private static string HpText(double trillions) => trillions switch
    {
        >= 10_000 => $"{(trillions / 10_000).ToString("0.##", CultureInfo.InvariantCulture)}경",
        >= 1 => $"{trillions.ToString(trillions < 100 ? "0.#" : "#,0", CultureInfo.InvariantCulture)}조",
        _ => $"{trillions * 10_000:#,0}억",
    };
}
