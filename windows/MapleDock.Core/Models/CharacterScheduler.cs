using System.Globalization;
using System.Text.Json;

namespace MapleDock.Core.Models;

/// <summary>캐릭터 스케줄러 상태 (`scheduler/character-state`).</summary>
public sealed record CharacterScheduler(
    IReadOnlyList<SchedulerEntry> Daily,
    IReadOnlyList<SchedulerEntry> Weekly,
    IReadOnlyList<SchedulerEntry> Boss,
    int? WeeklyBossClearCount,
    int? WeeklyBossClearLimitCount)
{
    public bool IsEmpty => Daily.Count == 0 && Weekly.Count == 0 && Boss.Count == 0;

    /// <summary>
    /// 오래 접속하지 않아 줄어든 응답이다. 주간 보스의 상한이 0 이고 보스는 등록하지 않은 월간 보스만 오거나 하나도 오지 않는다(2026-12-29 실제 응답).
    /// 레벨이 낮은 캐릭터도 상한이 0 으로 와서 둘을 가르지 못한다. 등록한 보스가 없다는 뜻이 아니다.
    /// </summary>
    public bool IsReduced => WeeklyBossClearLimitCount == 0 && !Boss.Any(entry => entry.IsRegistered || entry.IsComplete);

    /// <summary>이번 주의 보스를 알 수 없는 응답이다. 줄어든 응답이라도 레벨이 낮은 캐릭터의 일간·주간 보스가 왔으면 그것을 보인다.</summary>
    public bool LacksBosses => Boss.Count == 0 || IsReduced && Boss.All(entry => entry.Cycle == "bossMonthly");

    /// <summary>
    /// 아직 잡을 수 있는 보스. 같은 보스는 난이도를 합쳐 하루(주간은 한 주, 월간은 한 달)에 한 번만 잡을 수 있어, 한 난이도를 잡았으면 다른 난이도도 뺀다.
    /// 응답이 다른 난이도까지 완료로 주는지는 문서에 없다. 주간 보스를 열둘 잡으면 그 주에는 더 도전할 수 없는데, 시즌 보스는 세지 않는다.
    /// </summary>
    public IReadOnlyList<SchedulerEntry> RemainingBosses()
    {
        var cleared = Boss.Where(entry => entry.IsComplete).Select(entry => (entry.Name, entry.Cycle)).ToHashSet();
        var isFull = WeeklyBossClearLimitCount is > 0 and var limit && WeeklyBossClearCount >= limit;
        return
        [
            .. Boss.Where(entry => !cleared.Contains((entry.Name, entry.Cycle))
                && !(isFull && entry.Cycle == "bossWeekly" && !entry.IsSeasonBoss)),
        ];
    }

    /// <summary>게임의 스케줄러에 등록한 보스. 주간 보스 화면과 점검이 함께 쓴다.</summary>
    internal static List<SchedulerEntry> Registered(IEnumerable<SchedulerEntry> entries, string cycle) =>
        [.. entries.Where(entry => entry.IsRegistered && entry.Cycle == cycle)];

    internal static CharacterScheduler Read(JsonElement json)
    {
        var boss = Rows("boss_contents", "boss").OrderBy(entry => entry.ListOrderNo ?? int.MaxValue).ToList();
        return new CharacterScheduler(
            Rows("daily_contents", "daily_content"),
            Rows("weekly_contents", "weekly_content"),
            boss,
            json.FlexibleInteger("weekly_boss_clear_count"),
            json.FlexibleInteger("weekly_boss_clear_limit_count"));

        // 이름 없이 오는 줄은 무엇인지 보일 수 없고, 그것만 오면 빈 응답이다.
        List<SchedulerEntry> Rows(string name, string otherName) =>
            [.. (json.OptionalItems(name, SchedulerEntry.Read) ?? json.OptionalItems(otherName, SchedulerEntry.Read) ?? []).Where(entry => entry.Name.Length > 0)];
    }
}

public sealed record SchedulerEntry(
    string Name,
    string? Type,
    string? Difficulty,
    string? Cycle,
    int? ListOrderNo,
    bool IsRegistered,
    int? NowCount,
    int? MaxCount,
    string? QuestState,
    bool IsComplete)
{
    /// <summary>끝냈는지 응답으로 알 수 없다. 무릉도장이나 지하 수로처럼 점수만 오고 최대 횟수가 0 인 것이 그렇다. 완료로도 미완료로도 세지 않는다.</summary>
    public bool IsUnknown { get; init; }

    /// <summary>주간 보스로 오지만 한 주의 열둘에 세지 않는다.</summary>
    internal bool IsSeasonBoss => Name.StartsWith("시즌 보스", StringComparison.Ordinal);

    /// <summary>최대 횟수가 없으면 받은 수가 점수라 그것만 적는다.</summary>
    public string? CountText => (NowCount, MaxCount) switch
    {
        (_, > 0) => $"{NowCount ?? 0} / {MaxCount}",
        ( > 0, 0) => NowCount.Value.ToString("N0", CultureInfo.InvariantCulture),
        _ => null,
    };

    public string? CycleLabel => Cycle switch
    {
        "bossDaily" => "일간",
        "bossWeekly" => "주간",
        "bossMonthly" => "월간",
        { Length: > 0 } other => other,
        _ => null,
    };

    /// <summary>보스 난이도. 영어로 온다. 모르는 값은 온 그대로 둔다.</summary>
    public string? DifficultyLabel => LabelOf(Difficulty);

    internal static string? LabelOf(string? difficulty) => difficulty?.ToLowerInvariant() switch
    {
        "easy" => "이지",
        "normal" => "노멀",
        "hard" => "하드",
        "chaos" => "카오스",
        "extreme" => "익스트림",
        _ => difficulty,
    };

    internal static SchedulerEntry Read(JsonElement json)
    {
        var name = json.OptionalText("content_name")
            ?? json.OptionalText("boss_name")
            ?? json.OptionalText("name")
            ?? "";
        var type = json.OptionalText("type");
        var difficulty = json.OptionalText("difficulty") ?? json.OptionalText("boss_difficulty");
        var cycle = json.OptionalText("cycle");
        var listOrderNo = json.FlexibleInteger("list_order_no");
        var isRegistered = json.Flag("registration_flag") ?? true;
        var nowCount = json.FlexibleInteger("now_count");
        var maxCount = json.FlexibleInteger("max_count");
        var questState = json.OptionalText("quest_state") is { Length: > 0 } state ? state : null;

        bool isComplete, isUnknown = false;
        if ((json.Flag("complete_flag")
            ?? json.Flag("complete")
            ?? json.Flag("is_complete")
            ?? json.Flag("clear")) is { } flagged)
        {
            isComplete = flagged;
        }
        else if (type == "quest" && questState is not null)
        {
            isComplete = questState == "2";
        }
        else if (maxCount is > 0 and var max && nowCount is { } now)
        {
            isComplete = now >= max;
        }
        else if (questState is not null)
        {
            isComplete = questState == "2";
        }
        else
        {
            (isComplete, isUnknown) = (false, maxCount is not > 0);
        }

        return new SchedulerEntry(name, type, difficulty, cycle, listOrderNo, isRegistered, nowCount, maxCount, questState, isComplete) { IsUnknown = isUnknown };
    }
}
