using MapleDock.Core.Bosses;

namespace MapleDock.Core.Models;

/// <summary>한 주의 주간 보스 결정. 월간 보스는 이번 주에 잡았는지 응답으로 알 수 없어 세지 않는다.</summary>
/// <param name="Cleared">잡은 보스의 수. 값을 모르는 것도 센다.</param>
/// <param name="Meso">잡은 보스의 값.</param>
/// <param name="UnknownCleared">잡았지만 값을 몰라 Meso 에서 뺀 보스의 수.</param>
/// <param name="LeftMeso">등록하고 아직 잡지 않은 보스의 값. 등록한 주간 보스가 없으면 null.</param>
/// <param name="UnknownLeft">값을 몰라 LeftMeso 에서 뺀 보스의 수.</param>
public sealed record WeeklyCrystals(int Cleared, long Meso, int UnknownCleared, long? LeftMeso, int UnknownLeft)
{
    public static WeeklyCrystals From(CharacterScheduler scheduler, CrystalPrice price)
    {
        var cleared = Weekly(scheduler.Boss).Where(entry => entry.IsComplete).GroupBy(entry => entry.Name).Select(ClearedMeso).ToList();
        // 같은 보스를 여러 난이도로 등록했으면 싼 것으로 센다. 한 주에 하나만 잡을 수 있다.
        var left = Weekly(scheduler.RemainingBosses()).Where(entry => entry.IsRegistered).GroupBy(entry => entry.Name).Select(entries => entries.Min(Find)).ToList();
        return new WeeklyCrystals(
            cleared.Count,
            cleared.Sum() ?? 0,
            cleared.Count(meso => meso is null),
            Weekly(scheduler.Boss).Any(entry => entry.IsRegistered) ? left.Sum() : null,
            left.Count(meso => meso is null));

        // 시즌 보스는 주간 보스의 수에 들지 않는다.
        static IEnumerable<SchedulerEntry> Weekly(IEnumerable<SchedulerEntry> bosses) =>
            bosses.Where(entry => entry.Cycle == "bossWeekly" && !entry.IsSeasonBoss);

        // 끝낸 난이도가 여럿으로 오면 무엇을 잡았는지 몰라, 등록한 것이 하나일 때만 그것으로 본다.
        long? ClearedMeso(IEnumerable<SchedulerEntry> entries)
        {
            List<SchedulerEntry> all = [.. entries], registered = [.. all.Where(entry => entry.IsRegistered)];
            return all.Count == 1 ? Find(all[0]) : registered.Count == 1 ? Find(registered[0]) : null;
        }

        long? Find(SchedulerEntry entry) => price.Find(entry.Name, entry.Difficulty);
    }

    public static WeeklyCrystals operator +(WeeklyCrystals one, WeeklyCrystals other) => new(
        one.Cleared + other.Cleared,
        one.Meso + other.Meso,
        one.UnknownCleared + other.UnknownCleared,
        one.LeftMeso is null ? other.LeftMeso : one.LeftMeso + (other.LeftMeso ?? 0),
        one.UnknownLeft + other.UnknownLeft);
}
