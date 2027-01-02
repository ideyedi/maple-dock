using MapleDock.Core.Models;

namespace MapleDock.Core.Bosses;

/// <summary>아직 혼자 잡지 못하는 보스 가운데 가장 가까운 것. 개요에 한 줄로 보인다. 셈은 보스컷과 같다.</summary>
/// <param name="Boss">보스컷에서 이 보스의 칸을 찾을 때 쓴다.</param>
/// <param name="Shortage">"전투력 약 3,000만 더 필요"나 "어센틱포스 120 더 필요", "방어율 무시 86.9%부터 (지금 80%)".</param>
/// <param name="Detail">필요한 전투력과 도핑. 포스나 방어율 무시가 모자라 셈하지 않았으면 그 까닭.</param>
public sealed record NextBoss(Boss Boss, string Shortage, string Detail)
{
    /// <summary>"선택받은 세렌 하드".</summary>
    public string Name => $"{Boss.Name} {SchedulerEntry.LabelOf(Boss.Difficulty)}";

    public const string Title = "다음 목표 보스";
    public const string Action = "보스컷 보기";

    /// <summary>모자란 전투력이 덜 정확한 까닭. 전투력을 말하지 않거나 까닭이 없으면 null.</summary>
    public string? Warning { get; init; }

    /// <summary>다 잡을 수 있거나 스탯을 읽지 못했으면 null.</summary>
    /// <param name="state">레벨, 포스, 방어율 무시, 전투력.</param>
    /// <param name="potions">고른 물약. null 이거나 물약을 셈할 수 없으면 흙도핑으로 본다.</param>
    /// <param name="job">전투력 계산이 바뀐 직업인지 볼 때 쓴다.</param>
    public static NextBoss? Find(BossTable table, CombatState? state, IReadOnlyList<Potion>? potions = null, string? job = null)
    {
        if (state is null) return null;
        var picked = state.Damage is null ? null : potions;
        var next = table.Bosses
            // 식이 맞지 않는 보스와 들어갈 수 없는 보스는 목표로 삼지 않는다.
            .Where(boss => boss.Caution != BossCaution.NoCut && state.Level >= boss.EntryLevel)
            .Select(boss => (Boss: boss, Cut: Make(boss, state), Rank: Make(boss, Filled(boss, state))?.Low))
            .Where(item => item.Rank is not null && item.Cut is not { Verdict: BossVerdict.Ample or BossVerdict.Varies })
            .OrderBy(item => item.Rank)
            .FirstOrDefault();
        if (next.Boss is not { } boss) return null;
        var needed = boss.Phases.Max(phase => phase.Force);
        var owned = boss.Force == BossForce.Arcane ? state.Arcane : state.Authentic;
        var force = boss.Force == BossForce.Arcane ? "아케인포스" : "어센틱포스";
        if (next.Cut is not { } cut)
        {
            return BossCut.Lacking(boss, picked is null ? state : state.With(picked)) == BossLack.Force
                ? new(boss, $"{force} {needed - owned} 더 필요", $"지금 {owned}, 요구치 {needed}")
                : BossCutModel.IgnoreGoal(boss, state, picked) is { } goal
                    ? new(boss, goal, "이 값부터 데미지가 절반 이상 들어갑니다. 스킬에 붙은 방어율 무시는 빠져 있습니다")
                    : new(boss, "방어율 무시 부족", "지금은 데미지가 절반도 들어가지 않습니다");
        }
        var doping = picked is null || picked.ToHashSet().SetEquals(Potion.Of(Potion.Cheap)) ? "흙도핑" : picked.Count == 0 ? "노도핑" : "내 도핑";
        // 포스가 조금 모자라면 잡을 수는 있지만, 채우면 필요한 전투력이 준다.
        var shortage = boss.Force != BossForce.None && owned < needed ? $" · {force}도 {needed - owned} 부족" : "";
        return new(boss, $"전투력 약 {BossCutModel.PowerLabel(Math.Max(1, cut.Low - state.Power), 2, MidpointRounding.ToPositiveInfinity)} 더 필요",
            $"혼자 잡는 데 필요한 전투력 {BossCutModel.Range(cut)} ({doping}){shortage}")
        {
            Warning = BossCutModel.WarningOf(job, state.Power) ?? BossCutModel.WarningOf(boss),
        };

        BossCut? Make(Boss boss, CombatState state) =>
            picked is null ? BossCut.Make(boss, state, DopingKind.Cheap, table.Minutes) : BossCut.Make(boss, state, picked, table.Minutes);
    }

    /// <summary>포스와 방어율 무시를 채웠다고 친 것. 모자란 보스도 전투력으로 차례를 정한다.</summary>
    private static CombatState Filled(Boss boss, CombatState state)
    {
        var force = boss.Phases.Max(phase => phase.Force);
        return state with
        {
            IgnoreDefence = Math.Max(state.IgnoreDefence, 95),
            Arcane = boss.Force == BossForce.Arcane ? Math.Max(state.Arcane, force) : state.Arcane,
            Authentic = boss.Force == BossForce.Authentic ? Math.Max(state.Authentic, force) : state.Authentic,
        };
    }
}
