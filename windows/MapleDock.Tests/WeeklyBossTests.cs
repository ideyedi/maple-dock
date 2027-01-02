using MapleDock.Core.Models;

namespace MapleDock.Tests;

public class WeeklyBossTests
{
    // 2026-12-25 는 금요일이다. 주간 보스의 이번 주는 12월 24일 0시에 시작했다.
    private static readonly DateTimeOffset Now = At("2026-12-25T15:00");

    [Theory]
    [InlineData("2026-12-23", "2026-12-17"), InlineData("2026-12-24", "2026-12-24"), InlineData("2026-12-30", "2026-12-24"), InlineData("2026-12-31", "2026-12-31"), InlineData("2027-01-03", "2026-12-31")]
    public void 주간_보스의_한_주는_목요일에_시작한다(string day, string first) => Assert.Equal(Stub.Day(first), Stub.Day(day).BossWeekStart());

    [Fact]
    public void 등록한_주간_보스의_남은_것과_월간을_따로_적는다()
    {
        var status = WeeklyBossStatus.From(
            Scheduler(7, 12, Boss("[주간] 가", "hard"), Boss("[주간] 나", "chaos", clear: true), Boss("[주간] 나", "normal"), Boss("[주간] 다", "easy", registered: false),
                Boss("라", null), Boss("마", "extreme", "bossMonthly"), Boss("바", "easy", "bossDaily")),
            At("2026-12-25T09:05"), Now);
        // 한 난이도를 잡은 "나"는 다른 난이도도 뺀다. 되풀이되는 말머리는 일정 탭처럼 뗀다.
        Assert.Equal(new WeeklyBossStatus(WeeklyBossState.Remaining, "7 / 12", "가\u00a0하드\u00a0· 라", "월간 마\u00a0익스트림", null, null, "오늘 09:05 조회", false) { Crystals = new(1, 0, 1, 0, 2) }, status);
    }

    [Fact]
    public void 등록한_보스가_없는_것과_다_끝낸_것과_빈_응답을_가른다()
    {
        Check(WeeklyBossState.NotRegistered, "등록한 보스가 없습니다", "3 / 12", Scheduler(3, 12, Boss("가", registered: false), Boss("나", registered: false, clear: true)));
        // 등록하지도 잡지도 않았어도 상한이 오면 접속한 것이다.
        Check(WeeklyBossState.NotRegistered, "등록한 보스가 없습니다", "0 / 12", Scheduler(0, 12, Boss("가", registered: false)));
        Check(WeeklyBossState.NotRegistered, "응답에 주간·월간 보스가 없습니다", null, Scheduler(0, 0, Boss("가", cycle: "bossDaily")));
        Check(WeeklyBossState.Cleared, "남은 보스가 없습니다", "2 / 12", Scheduler(2, 12, Boss("가", clear: true), Boss("나", cycle: "bossMonthly", clear: true), Boss("다", registered: false)));
        // 열둘을 채우면 등록한 것이 남아도 그 주에는 더 잡을 수 없다.
        Check(WeeklyBossState.Cleared, "남은 보스가 없습니다", "12 / 12", Scheduler(12, 12, Boss("가")));
        Check(WeeklyBossState.MonthlyRemaining, "남은 주간 보스가 없습니다", "1 / 12", Scheduler(1, 12, Boss("가", clear: true), Boss("나", cycle: "bossMonthly")));
        Check(WeeklyBossState.MonthlyRemaining, "등록한 주간 보스가 없습니다", null, Scheduler(null, 12, Boss("나", cycle: "bossMonthly")));
        Check(WeeklyBossState.Unknown, "빈 응답이 왔습니다. 그날 접속하지 않은 캐릭터는 비어 올 수 있습니다.", null, Scheduler(0, 12));
        // 보스가 월간뿐이어도 등록한 것이 있으면 줄어든 응답이 아니다.
        Check(WeeklyBossState.MonthlyRemaining, "등록한 주간 보스가 없습니다", null, Scheduler(0, 0, Boss("나", "hard", "bossMonthly"), Boss("나", "extreme", "bossMonthly", registered: false)));
        Check(WeeklyBossState.MonthlyRemaining, "등록한 주간 보스가 없습니다", "0 / 12", Scheduler(0, 12, Boss("가", registered: false), Boss("나", cycle: "bossMonthly")));
        Check(WeeklyBossState.Unknown, "아직 받지 않았습니다", null, null);

        static void Check(WeeklyBossState state, string note, string? count, CharacterScheduler? scheduler)
        {
            var status = WeeklyBossStatus.From(scheduler, Now, Now);
            Assert.Equal((state, note, count, null), (status.State, status.Note, status.CountText, status.RemainingText));
        }
    }

    [Fact]
    public void 오래_접속하지_않아_줄어든_응답은_등록한_보스가_없다고_하지_않는다()
    {
        CharacterScheduler[] reduced =
        [
            Scheduler(0, 0, Boss("검은 마법사", "hard", "bossMonthly", registered: false), Boss("검은 마법사", "extreme", "bossMonthly", registered: false)),
            // 보스가 하나도 오지 않기도 한다.
            Scheduler(0, 0) with { Weekly = [Boss("주간 콘텐츠", registered: false)] },
            // 상한이 0 이면 등록하지 않은 주간 보스가 함께 와도 같다.
            Scheduler(0, 0, Boss("가", registered: false)),
        ];
        Assert.All(reduced, scheduler => Assert.Equal(
            new WeeklyBossStatus(WeeklyBossState.Unknown, null, null, null, "이번 주의 보스를 알 수 없는 응답이 왔습니다. 오래 접속하지 않았다면 게임에 접속한 뒤 다시 받아 주세요.", null, "오늘 15:00 조회", false),
            WeeklyBossStatus.From(scheduler, Now, Now)));
        // 등록하지 않고 잡은 것이 있으면 접속한 것이다.
        Assert.False(Scheduler(1, 0, Boss("가", registered: false, clear: true)).IsReduced);
    }

    [Fact]
    public void 오늘_받은_것이_아니면_흐리고_이번_주가_시작되기_전의_것은_세지_않는다()
    {
        var scheduler = Scheduler(7, 12, Boss("가"));
        var old = WeeklyBossStatus.From(scheduler, At("2026-12-24T00:00"), Now);
        Assert.Equal((WeeklyBossState.Remaining, "7 / 12", true, "12월 24일 00:00 조회"), (old.State, old.CountText, old.IsOld, old.FetchedText));

        // UTC 로는 같은 날이지만 한국에서는 목요일이 되기 전이다.
        var before = WeeklyBossStatus.From(scheduler, new DateTimeOffset(2026, 12, 23, 14, 59, 0, TimeSpan.Zero), Now);
        Assert.Equal(
            new WeeklyBossStatus(WeeklyBossState.Unknown, null, null, null, "이번 주가 시작되기 전에 받은 것입니다. 다시 받아 주세요.", null, "12월 23일 23:59 조회", true), before);
    }

    [Fact]
    public void 달이_바뀌기_전에_받은_월간_보스는_남았다고도_끝냈다고도_하지_않는다()
    {
        // 12월 31일(목)과 1월 1일은 같은 주다.
        var (fetched, now) = (At("2026-12-31T20:00"), At("2027-01-01T10:00"));
        var status = WeeklyBossStatus.From(Scheduler(1, 12, Boss("가"), Boss("나", cycle: "bossMonthly", clear: true)), fetched, now);
        Assert.Equal((WeeklyBossState.Remaining, "가", "월간 보스는 달이 바뀌어 다시 받아야 압니다"), (status.State, status.RemainingText, status.MonthlyText));
        status = WeeklyBossStatus.From(Scheduler(1, 12, Boss("가", clear: true), Boss("나", cycle: "bossMonthly")), fetched, now);
        Assert.Equal((WeeklyBossState.Unknown, "남은 주간 보스가 없습니다"), (status.State, status.Note));
        // 등록한 월간 보스가 없으면 달이 바뀌어도 상관없다.
        status = WeeklyBossStatus.From(Scheduler(1, 12, Boss("가", clear: true)), fetched, now);
        Assert.Equal((WeeklyBossState.Cleared, null), (status.State, status.MonthlyText));
    }

    [Fact]
    public void 이번에_받지_못했으면_받아_둔_것_곁에_적는다()
    {
        var kept = WeeklyBossStatus.From(Scheduler(7, 12, Boss("가")), At("2026-12-24T10:00"), Now, WeeklyBossAttempt.Empty);
        Assert.Equal(("가", "다시 받은 것에 보스가 없어 전에 받은 것을 보입니다"), (kept.RemainingText, kept.AttemptText));
        var failed = WeeklyBossStatus.From(null, default, Now, WeeklyBossAttempt.Failed);
        Assert.Equal((WeeklyBossState.Unknown, null, "받지 못했습니다", ""), (failed.State, failed.Note, failed.AttemptText, failed.FetchedText));
    }

    /// <summary>주간 보스 화면이 남은 것이 없다고 하면 점검도 남았다고 하지 않는다.</summary>
    [Fact]
    public void 점검은_등록한_보스_가운데_남은_것을_말한다()
    {
        var cleared = Scheduler(5, 12, [.. "가나다라마".Select(name => Boss(name.ToString(), clear: true)), Boss("바", registered: false)]);
        Assert.Equal("남은 보스가 없습니다", WeeklyBossStatus.From(cleared, Now, Now).Note);
        Check(DiagnosticSeverity.Ok, "등록한 주간 보스를 다 잡았습니다", "5 / 12 처치", cleared);

        // 같은 보스는 난이도가 여럿이어도 한 마리다.
        Check(DiagnosticSeverity.Info, "남은 주간 보스 2마리", "가, 나 · 3 / 12 처치",
            Scheduler(3, 12, Boss("가", "normal"), Boss("가", "hard"), Boss("나", "hard"), Boss("다", "normal"), Boss("다", "hard", clear: true), Boss("라", registered: false), Boss("마", cycle: "bossDaily")));
        Check(DiagnosticSeverity.Info, "남은 주간 보스 1마리", "가 · 월간 보스 나 남음 · 0 / 12 처치", Scheduler(0, 12, Boss("가"), Boss("나", "hard", "bossMonthly"), Boss("나", "extreme", "bossMonthly")));
        Check(DiagnosticSeverity.Ok, "등록한 주간 보스를 다 잡았습니다", "월간 보스 나 남음 · 1 / 12 처치", Scheduler(1, 12, Boss("가", clear: true), Boss("나", cycle: "bossMonthly")));
        Check(DiagnosticSeverity.Info, "남은 월간 보스 1마리", "나 · 주간 보스 0 / 12 처치", Scheduler(0, 12, Boss("가", registered: false), Boss("나", cycle: "bossMonthly")));
        Check(DiagnosticSeverity.Ok, "등록한 월간 보스를 다 잡았습니다", "주간 보스 0 / 12 처치", Scheduler(0, 12, Boss("나", cycle: "bossMonthly", clear: true)));
        // 열둘을 채우면 등록한 것이 남아도 더 잡을 수 없다.
        Check(DiagnosticSeverity.Ok, "주간 보스 결정석 완료", "12 / 12 처치", Scheduler(12, 12, Boss("가")));

        // 등록한 보스가 없으면 상한까지 남은 수를 말한다.
        Check(DiagnosticSeverity.Info, "주간 보스 결정석 9개 남음", "3 / 12 처치", Scheduler(3, 12, Boss("가", registered: false)));
        Assert.Empty(Diagnose(Scheduler(0, 0, Boss("검은 마법사", "hard", "bossMonthly", registered: false))));

        static List<DiagnosticItem> Diagnose(CharacterScheduler scheduler) => DiagnosticItem.Evaluate(null, null, null, null, null, scheduler, []);
        static void Check(DiagnosticSeverity severity, string title, string detail, CharacterScheduler scheduler) =>
            Assert.Equal(new DiagnosticItem("weekly-boss", severity, title, detail), Assert.Single(Diagnose(scheduler)));
    }

    private static DateTimeOffset At(string korean) => DateTimeOffset.Parse(korean + ":00+09:00");

    private static SchedulerEntry Boss(string name, string? difficulty = null, string cycle = "bossWeekly", bool registered = true, bool clear = false) =>
        new(name, null, difficulty, cycle, null, registered, null, null, null, clear);

    private static CharacterScheduler Scheduler(int? cleared, int? limit, params SchedulerEntry[] bosses) => new([], [], bosses, cleared, limit);
}
