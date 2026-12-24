using System.Globalization;
using Avalonia.Media;
using MapleDock.App.Shared;
using MapleDock.Core.Bosses;
using MapleDock.Core.Models;

namespace MapleDock.App.Hexa;

/// <param name="Text">"부족"이나 "흙도핑 부족"처럼 짧게.</param>
internal sealed record BossCutLine(string Text, IBrush Brush);

/// <summary>도핑 하나의 필요 전투력과, 내 전투력과 견준 결과.</summary>
/// <param name="Range">"3,800만~5,100만"처럼 필요 전투력.</param>
internal sealed record BossCutRow(string Doping, string Range, string Verdict, IBrush Brush);

/// <summary>보스 한 칸에 보일 보스컷.</summary>
/// <param name="Rows">노도핑과 흙도핑. 필요 전투력을 보이지 않는 보스면 비운다.</param>
/// <param name="Lines">필요 전투력 없이 결과나 까닭만 말할 때. Rows 가 있으면 비운다. 노도핑과 흙도핑이 같으면 하나만 둔다.</param>
/// <param name="Shortage">"포스 -180"처럼 짧게. 모자라지 않으면 null.</param>
internal sealed record BossCutCell(IReadOnlyList<BossCutRow> Rows, IReadOnlyList<BossCutLine> Lines, string Tip, string? Shortage, bool IsWorthTrying)
{
    public bool HasRows => Rows.Count > 0;
}

/// <summary>이 캐릭터의 스탯으로 보스마다 필요한 전투력을 셈한다.</summary>
internal sealed class BossCutModel(BossTable table, CombatState state, string job, DateTimeOffset statFetchedAt)
{
    /// <summary>맞추는 데 쓴 기록이 몇 건 안 되는 전투력대. 이 밖은 더 어긋날 수 있다.</summary>
    private const long LeastPower = 20_000_000, MostPower = 300_000_000;

    public string PowerText { get; } = $"내 전투력 {PowerLabel(state.Power, 4)}";

    /// <summary>이 캐릭터에게 식이 덜 맞을 까닭. 없으면 null.</summary>
    public string? Warning { get; } =
        job is "제논" or "데몬어벤져" ? $"{job}{(job == "제논" ? "은" : "는")} 12월 17일에 전투력 계산이 바뀌어 더 어긋날 수 있습니다"
        : state.Power is < LeastPower or > MostPower ? "이 전투력대에서 혼자 잡은 기록이 적어 더 어긋날 수 있습니다"
        : null;

    public string Basis { get; } = $"스탯 {statFetchedAt.ToLocalTime():M월 d일 HH:mm} 조회 · 보스 표 {table.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)} · 셈한 근거";

    public static string BasisTip =>
        "2026년 6월 18일 패치 뒤에 혼자 20분 안에 잡았다고 올린 기록 77건과 실패 16건에 맞춘 식입니다. 범위의 앞은 잡은 사람들만, 뒤는 실패까지 넣어 셈한 값입니다. 앞의 값은 20분 안에 잡은 사람만 놓고 셈해, 보통 사람에게는 낮을 수 있습니다.\n"
        + "노도핑은 버프 물약 없이 본인 스킬과 길드 스킬만, 흙도핑은 세이람의 영약·익스트림 레드(블루)·반짝이는 빨간별까지입니다. 노도핑과 전투력을 함께 밝힌 클리어 기록이 없어 도핑의 효과만큼 셈해서 뺐습니다.\n"
        + "다른 사이트의 컷은 대개 풀도핑이 바탕이라 이보다 낮습니다. 필요 전투력이 보이는 칸에 마우스를 올리면 풀도핑일 때의 값도 보입니다.\n"
        + "기록은 스스로 올린 것이고 셋에 하나는 레테입니다. 직업과 숙련도, HEXA와 스킬 레벨은 셈에 없습니다. HEXA를 많이 올렸으면 실제로는 더 쉽습니다.\n"
        + "입장 레벨과 제한 시간은 넥슨 공식 안내, 보스의 HP·방어율·포스는 MapleStory Wiki(CC BY-NC-SA 3.0)의 커뮤니티 추정치입니다. 익스트림 세렌 2페이즈의 HP만 mitemprice.kr의 값으로 셈했습니다.";

    /// <summary>표에 없는 보스는 null.</summary>
    public BossCutCell? Cell(SchedulerEntry entry)
    {
        if (table.Find(entry.Name, entry.Difficulty) is not { } boss) return null;
        if (state.Level < boss.EntryLevel) return Blocked($"입장 {boss.EntryLevel}", $"레벨 {boss.EntryLevel}부터 들어갈 수 있습니다", null);

        var required = boss.Phases.Max(phase => phase.Force);
        var owned = boss.Force == BossForce.Arcane ? state.Arcane : state.Authentic;
        var shortage = boss.Force != BossForce.None && owned < required ? $"포스 -{required - owned}" : null;
        List<string> facts =
        [
            $"데미지가 {string.Join(" → ", boss.Phases.Select(phase => $"{BossCut.Landed(boss.Force, phase, state) * 100:0}%").Distinct())} 들어갑니다(레벨 보너스까지 넣은 값)",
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
        var cheap = BossCut.Make(boss, state, DopingKind.Cheap, table.Minutes)!;
        var full = BossCut.Make(boss, state, DopingKind.Full, table.Minutes)!;
        var hasCut = boss.Caution != BossCaution.NoCut;
        List<string> tips =
        [
            .. hasCut
                ? [$"혼자 {table.Minutes}분에 잡는 데 필요한 전투력", $"노도핑 {Range(none)}", $"흙도핑 {Range(cheap)}", $"풀도핑 {Range(full)} (다른 사이트의 컷은 대개 이 기준)"]
                : (string[])["이 보스나 이 보스의 다른 난이도에서 셈한 값이 실제 기록이나 다른 사이트의 컷과 맞지 않아 필요 전투력을 보이지 않습니다"],
            .. !hasCut ? (string[])[]
                : [boss.Clears > 0 ? $"이 보스를 혼자 잡은 기록 {boss.Clears}건이 식에 들어 있습니다" : "이 보스를 혼자 잡은 기록은 식에 들어 있지 않습니다. 다른 보스의 기록에 맞춘 식으로 셈했습니다"],
            .. boss.Caution == BossCaution.Margin ? ["전투력이 남아도 실패할 수 있는 보스입니다"] : (string[])[],
            .. facts,
        ];
        // 식이 맞지 않는 보스는 노도핑으로도 아주 크게 남거나 흙도핑으로도 아주 모자랄 때만 결과를 말한다.
        if (!hasCut && none.Verdict != BossVerdict.Ample && cheap.Verdict != BossVerdict.Short) return Blocked("어림 못 함", string.Join('\n', tips), shortage);
        return new BossCutCell(
            hasCut ? [Row("노도핑", none), Row("흙도핑", cheap)] : [],
            hasCut ? [] : none.Verdict == cheap.Verdict ? [Line("", none)] : [Line("노도핑 ", none), Line("흙도핑 ", cheap)],
            string.Join('\n', tips), shortage, cheap.Verdict is BossVerdict.Ample or BossVerdict.Varies);
    }

    private static BossCutCell Blocked(string text, string tip, string? shortage) => new([], [new BossCutLine(text, ThemeBrushes.Secondary)], tip, shortage, false);

    private static BossCutRow Row(string doping, BossCut cut)
    {
        var (text, brush) = Verdict(cut);
        return new(doping, Range(cut), text, brush);
    }

    private static BossCutLine Line(string doping, BossCut cut)
    {
        var (text, brush) = Verdict(cut);
        return new(doping + text, brush);
    }

    private static (string Text, IBrush Brush) Verdict(BossCut cut) => cut.Verdict switch
    {
        BossVerdict.Ample => ("넉넉함", ThemeBrushes.Gain),
        BossVerdict.Varies => ("갈림", ThemeBrushes.Star),
        BossVerdict.Tight => ("빠듯함", ThemeBrushes.Maple),
        _ => ("부족", ThemeBrushes.Secondary),
    };

    private static string Range(BossCut cut) => $"{PowerLabel(cut.Low, 2)}~{PowerLabel(cut.High, 2)}";

    /// <summary>어림한 값은 두 자리까지만 보인다. 그 아래는 맞는다고 할 수 없다.</summary>
    internal static string PowerLabel(long power, int digits)
    {
        var tens = power / 10_000d;
        var step = Math.Pow(10, Math.Max(0, Math.Floor(Math.Log10(Math.Max(1, tens))) + 1 - digits));
        var rounded = Math.Round(tens / step, MidpointRounding.AwayFromZero) * step;
        return rounded >= 10_000 ? $"{(rounded / 10_000).ToString("#,0.####", CultureInfo.InvariantCulture)}억" : $"{rounded.ToString("#,0", CultureInfo.InvariantCulture)}만";
    }

    private static string HpText(double trillions) => trillions switch
    {
        >= 10_000 => $"{(trillions / 10_000).ToString("0.##", CultureInfo.InvariantCulture)}경",
        >= 1 => $"{trillions.ToString(trillions < 100 ? "0.#" : "#,0", CultureInfo.InvariantCulture)}조",
        _ => $"{trillions * 10_000:#,0}억",
    };
}
