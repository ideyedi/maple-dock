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

    internal static CharacterScheduler Read(JsonElement json)
    {
        var daily = json.OptionalItems("daily_contents", SchedulerEntry.Read)
            ?? json.OptionalItems("daily_content", SchedulerEntry.Read)
            ?? [];
        var weekly = json.OptionalItems("weekly_contents", SchedulerEntry.Read)
            ?? json.OptionalItems("weekly_content", SchedulerEntry.Read)
            ?? [];
        var bossRows = json.OptionalItems("boss_contents", SchedulerEntry.Read)
            ?? json.OptionalItems("boss", SchedulerEntry.Read)
            ?? [];
        var boss = bossRows.OrderBy(entry => entry.ListOrderNo ?? int.MaxValue).ToList();
        return new CharacterScheduler(
            daily,
            weekly,
            boss,
            json.FlexibleInteger("weekly_boss_clear_count"),
            json.FlexibleInteger("weekly_boss_clear_limit_count"));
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
    public string? CountText => MaxCount is > 0 and var max ? $"{NowCount ?? 0} / {max}" : null;

    public string? CycleLabel => Cycle switch
    {
        "bossDaily" => "일간",
        "bossWeekly" => "주간",
        "bossMonthly" => "월간",
        { Length: > 0 } other => other,
        _ => null,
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
        var questState = json.OptionalText("quest_state");

        bool isComplete;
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
            isComplete = false;
        }

        return new SchedulerEntry(name, type, difficulty, cycle, listOrderNo, isRegistered, nowCount, maxCount, questState, isComplete);
    }
}
