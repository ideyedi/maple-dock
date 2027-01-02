using System.Globalization;
using MapleDock.Core.Bosses;

namespace MapleDock.Core.Models;

/// <summary>주간 보스 화면에서 한 캐릭터가 어떤 상태인지. 줄을 놓는 차례이기도 하다.</summary>
public enum WeeklyBossState
{
    /// <summary>주간 보스가 남았다.</summary>
    Remaining,
    /// <summary>월간 보스만 남았다.</summary>
    MonthlyRemaining,
    /// <summary>받지 않았거나, 지난주에 받았거나, 비거나 줄어 와서 알 수 없다.</summary>
    Unknown,
    /// <summary>등록한 보스가 없다.</summary>
    NotRegistered,
    /// <summary>등록한 보스를 다 끝냈다.</summary>
    Cleared,
}

/// <summary>이번에 받아 본 결과. 새로 받은 것이 저장됐으면 None 이다.</summary>
public enum WeeklyBossAttempt
{
    None,
    Failed,
    /// <summary>비거나 줄어든 응답이 와서 이번 주에 받아 둔 것을 그대로 두었다.</summary>
    Empty,
}

/// <summary>주간 보스 화면의 한 줄에서 이름을 뺀 나머지. 글은 온 그대로 보인다.</summary>
/// <param name="CountText">이번 주에 끝낸 수와 게임이 주는 상한. `7 / 12`. 응답에 없거나 상한이 0 이면 null.</param>
/// <param name="RemainingText">남은 주간 보스의 이름과 난이도. 없으면 null.</param>
/// <param name="MonthlyText">남은 월간 보스. 없으면 null.</param>
/// <param name="Note">남은 주간 보스 대신 적는 글. 있으면 null.</param>
/// <param name="AttemptText">이번에 받지 못했을 때의 글. 아니면 null.</param>
/// <param name="FetchedText">받은 때. 받은 적이 없으면 빈칸.</param>
/// <param name="IsOld">오늘 받은 것이 아니라 흐리게 보인다. 그 뒤에 잡은 보스가 있을 수 있다.</param>
public sealed record WeeklyBossStatus(
    WeeklyBossState State,
    string? CountText,
    string? RemainingText,
    string? MonthlyText,
    string? Note,
    string? AttemptText,
    string FetchedText,
    bool IsOld)
{
    /// <summary>이번 주에 잡은 것과 남은 것의 값. 이번 주의 보스를 알 수 없으면 null.</summary>
    public WeeklyCrystals? Crystals { get; init; }

    /// <summary>남은 주간 보스의 값. `남은 값 3억 2000만`. 다 잡았거나 값을 하나도 모르면 null.</summary>
    public string? LeftText => Crystals is { LeftMeso: > 0 and var left, UnknownLeft: var unknown }
        ? WeeklyBossText.Left + WeeklyBossText.MesoText(left, unknown) + (unknown > 0 ? WeeklyBossText.Missing(unknown) : "")
        : null;

    /// <summary>받아 둔 일정에서 만든다. 게임의 스케줄러에 등록한 주간·월간 보스만 보고, 무엇이 남았는지는 일정 탭과 같다.</summary>
    /// <param name="scheduler">받은 적이 없으면 null.</param>
    public static WeeklyBossStatus From(CharacterScheduler? scheduler, DateTimeOffset fetchedAt, DateTimeOffset now, WeeklyBossAttempt attempt = WeeklyBossAttempt.None)
    {
        var (day, today) = (GameDate.Containing(fetchedAt), GameDate.Containing(now));
        var unknown = new WeeklyBossStatus(
            WeeklyBossState.Unknown, null, null, null, null,
            attempt switch
            {
                WeeklyBossAttempt.Failed => WeeklyBossText.Failed,
                WeeklyBossAttempt.Empty => WeeklyBossText.EmptyKept,
                _ => null,
            },
            scheduler is null ? "" : FetchedAt(fetchedAt, now),
            scheduler is not null && day != today);
        if (scheduler is null) return unknown with { Note = attempt == WeeklyBossAttempt.Failed ? null : WeeklyBossText.NotReceived };
        if (!IsThisWeek(fetchedAt, now)) return unknown with { Note = WeeklyBossText.BeforeThisWeek };
        if (scheduler.IsEmpty) return unknown with { Note = WeeklyBossText.EmptyResponse };
        if (scheduler.IsReduced) return unknown with { Note = WeeklyBossText.ReducedResponse };

        var status = unknown with
        {
            CountText = scheduler is { WeeklyBossClearCount: { } cleared, WeeklyBossClearLimitCount: > 0 and var limit } ? $"{cleared} / {limit}" : null,
            Crystals = WeeklyCrystals.From(scheduler, CrystalPrice.Current),
        };
        var names = SchedulerNames.Shorten(scheduler.Boss.Select(entry => entry.Name));
        var (weekly, monthly) = (CharacterScheduler.Registered(scheduler.Boss, "bossWeekly"), CharacterScheduler.Registered(scheduler.Boss, "bossMonthly"));
        if (weekly.Count + monthly.Count == 0)
        {
            var hasBoss = scheduler.Boss.Any(entry => entry.Cycle is "bossWeekly" or "bossMonthly");
            return status with { State = WeeklyBossState.NotRegistered, Note = hasBoss ? WeeklyBossText.NotRegistered : WeeklyBossText.NoBoss };
        }

        var remaining = scheduler.RemainingBosses();
        var (weeklyLeft, monthlyLeft) = (CharacterScheduler.Registered(remaining, "bossWeekly"), CharacterScheduler.Registered(remaining, "bossMonthly"));
        // 월간은 한 달에 한 번이라, 달이 바뀌기 전에 받은 것으로는 남았는지 말할 수 없다.
        var isMonthlyUnknown = monthly.Count > 0 && (day.Date.Year, day.Date.Month) != (today.Date.Year, today.Date.Month);
        return status with
        {
            State = weeklyLeft.Count > 0 ? WeeklyBossState.Remaining
                : isMonthlyUnknown ? WeeklyBossState.Unknown
                : monthlyLeft.Count > 0 ? WeeklyBossState.MonthlyRemaining
                : WeeklyBossState.Cleared,
            RemainingText = weeklyLeft.Count > 0 ? Names(weeklyLeft) : null,
            MonthlyText = isMonthlyUnknown ? WeeklyBossText.BeforeThisMonth : monthlyLeft.Count > 0 ? "월간 " + Names(monthlyLeft) : null,
            Note = weeklyLeft.Count > 0 ? null
                : !isMonthlyUnknown && monthlyLeft.Count == 0 ? WeeklyBossText.Cleared
                : weekly.Count == 0 ? WeeklyBossText.NoWeekly
                : WeeklyBossText.WeeklyCleared,
        };

        // 이름과 난이도가 다른 줄로 갈라지지 않게 한다.
        string Names(IEnumerable<SchedulerEntry> entries) => string.Join("\u00a0· ", entries.Select(entry => $"{names[entry.Name]}\u00a0{entry.DifficultyLabel}".TrimEnd()));
    }

    /// <summary>이번 주에 받은 것인지. 아니면 지난주의 것이라 끝낸 수로 세지 않는다.</summary>
    public static bool IsThisWeek(DateTimeOffset fetchedAt, DateTimeOffset now) => GameDate.Containing(fetchedAt).BossWeekStart() == GameDate.Containing(now).BossWeekStart();

    /// <summary>한국 시각으로 적는다.</summary>
    private static string FetchedAt(DateTimeOffset at, DateTimeOffset now)
    {
        var day = GameDate.Containing(at) == GameDate.Containing(now) ? "오늘" : Notice.DateText(at, now);
        return $"{day} {at.ToOffset(GameDate.Korea):HH:mm} 조회";
    }
}

/// <summary>주간 보스 화면의 글.</summary>
public static class WeeklyBossText
{
    public const string Title = "주간 보스";
    public const string Subtitle = "고른 캐릭터에게 이번 주에 남은 보스";
    /// <summary>끝낸 수의 이름. 일정 탭과 같다. 줄에는 수만 적고 화면 읽기에만 붙인다.</summary>
    public const string CountName = "주간 보스 결정석";
    public static string Caution { get; } = "이름 옆의 수는 이번 주에 끝낸 수와 상한입니다(일정 탭의 " + CountName + "). 게임의 스케줄러에 등록한 주간·월간 보스만 보입니다. 주간 보스는 목요일 0시에 새로 시작합니다. 서버 값은 평균 15분 뒤에 바뀝니다."
        + $" 결정 값은 {CrystalPrice.Current.Date.ToString("yy.MM.dd", CultureInfo.InvariantCulture)} 업데이트까지의 넥슨 공지에서 옮겼습니다.";

    public const string ClearedTile = "잡은 주간 보스";
    public static string ClearedNote { get; } = $"판매 한도는 메이플ID마다 {CrystalPrice.Current.WeeklyLimit}개";
    public const string MesoTile = "결정 값";
    /// <summary>여럿이 잡으면 값을 나눠 받는데 몇 명이 잡았는지는 응답에 없다.</summary>
    public const string MesoNote = "혼자 잡았을 때의 값";
    public const string LeftTile = "남은 보스의 값";
    /// <summary>줄의 남은 값 앞에 붙인다.</summary>
    internal const string Left = "남은 값 ";
    public const string LeftNote = "게임에 등록한 보스만";
    /// <summary>값을 모르는 보스가 있을 때 설명 뒤에 붙인다.</summary>
    public static string Missing(int count) => $", {count}마리 빠짐";
    /// <summary>모르는 것을 0 으로 보이지 않는다.</summary>
    public static string MesoText(long? meso, int unknown) => meso is not { } known || known == 0 && unknown > 0 ? "-" : known.ToKoreanGrouped();
    /// <summary>세지 못한 캐릭터가 있을 때 숫자 아래에 적는다.</summary>
    public static string PartlyCounted(int picked, int counted) => $"{picked}명 가운데 이번 주 보스를 알 수 있는 {counted}명만 셌습니다.";

    public const string PickOpen = "캐릭터 고르기";
    public const string PickClose = "접기";
    public const string PickGuide = "볼 캐릭터를 고르고 받기를 누르면 한 명에 한 번씩 부릅니다. 저절로 부르지 않습니다.";
    public const string PickAll = "모두 고르기";
    public const string PickNone = "모두 빼기";
    /// <summary>고를 수 없는 캐릭터가 있을 때만 적는다.</summary>
    public const string ManualReason = "닉네임으로 더한 캐릭터는 고를 수 없습니다. 일정은 API 키를 발급받은 계정의 캐릭터만 볼 수 있습니다.";
    public static string Picked(int count) => $"고른 캐릭터 {count}명";

    /// <summary>받는 버튼. 받은 지 15분이 안 된 캐릭터는 호출에서 뺀다.</summary>
    public static string Fetch(int calls) => $"받기 · 호출 {calls}건";
    public static string Progress(int finished, int total) => $"{finished} / {total}건";
    public const string Stop = "멈추기";

    public const string Stopped = "멈췄습니다. 다시 누르면 남은 캐릭터부터 이어집니다.";
    public const string DailyLimit = "새로고침에 쓸 몫을 남기고 오늘의 호출을 다 썼습니다. 내일 다시 받아 주세요.";
    /// <summary>계속해도 소용없는 오류로 멈췄을 때 오류의 문구 뒤에 붙인다.</summary>
    public const string StoppedByError = "나머지는 받지 않았습니다.";
    public static string PartlyFailed(int count) => $"{count}명은 받지 못했습니다. 잠시 뒤 다시 눌러 주세요.";

    internal const string NotReceived = "아직 받지 않았습니다";
    internal const string BeforeThisWeek = "이번 주가 시작되기 전에 받은 것입니다. 다시 받아 주세요.";
    internal const string BeforeThisMonth = "월간 보스는 달이 바뀌어 다시 받아야 압니다";
    internal const string EmptyResponse = "빈 응답이 왔습니다. 그날 접속하지 않은 캐릭터는 비어 올 수 있습니다.";
    internal const string ReducedResponse = "이번 주의 보스를 알 수 없는 응답이 왔습니다. 오래 접속하지 않았다면 게임에 접속한 뒤 다시 받아 주세요.";
    internal const string EmptyKept = "다시 받은 것에 보스가 없어 전에 받은 것을 보입니다";
    internal const string Failed = "받지 못했습니다";
    internal const string NoBoss = "응답에 주간·월간 보스가 없습니다";
    internal const string NotRegistered = "등록한 보스가 없습니다";
    public const string NoWeekly = "등록한 주간 보스가 없습니다";
    internal const string WeeklyCleared = "남은 주간 보스가 없습니다";
    internal const string Cleared = "남은 보스가 없습니다";
}
