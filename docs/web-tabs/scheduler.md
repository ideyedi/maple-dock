# 일정 탭 (웹)

데스크톱의 일정 탭(`Hexa/SchedulerView.axaml`, `Hexa/SchedulerModel.cs`)을 웹으로 옮길 때 필요한 것이다. 2026-12-24 의 `main` 과 웹 틀(개요, 장비)을 기준으로 적었다. 코드와 어긋나면 코드가 맞다.

- 앱의 파일은 `windows/MapleDock.App/`, 웹의 파일은 `web/MapleDock.Web/` 을 뺀 경로로 적는다. `Bosses/`, `Models/` 는 `windows/MapleDock.Core/` 아래다.
- 화면의 크기·간격·문구는 axaml 을 그대로 따른다. 여기에는 axaml 만 봐서는 알기 어려운 것만 적는다.
- 다른 탭과 함께 쓰는 것은 [common.md](common.md)에 있고 먼저 들어가 있다고 본다.
- 확인하지 못한 것은 맨 끝에 모았다.
- 모두 만들었다.

## 1. 넥슨 API

주소는 `scheduler/character-state?ocid=…` 다. **`character/` 아래가 아니다.** `date` 는 넣지 않는다.

| 언제 | 부르는 것 | 건수 |
|---|---|---|
| 그날 처음 열기 | 일정. `basic`·`stat` 은 없거나 받은 지 15분이 지났을 때만 | 1~3 |
| 다시 열기나 창으로 돌아오기: 받은 지 15분 안 | 없음 | 0 |
| 다시 열기나 창으로 돌아오기: 15분이 지남 | 일정 | 1 |
| 새로고침 | `basic`, 일정, `stat` 가운데 받은 지 15분이 지난 것. 일정은 오늘 받은 것이 아니면 15분 안이어도 | 0~3 |

- 저절로 받는 규칙은 데스크톱의 `CharacterModel.RefreshOldScheduleAsync` 와 같다.
  - 날짜는 한국 날짜로 견준다. 오늘 받은 것이 아니면 15분이 안 됐어도 다시 받는다.
  - 창으로 돌아왔을 때는 일정 탭을 보고 있을 때만 받는다.
  - 오늘 받은 일정이 있을 때 저절로 다시 받은 것이 비어 있으면, 보이던 일정과 조회 시각을 그대로 둔다. 날이 바뀌어 받은 빈 값과 새로고침해서 온 빈 값은 그대로 보인다. 어제의 완료 표시를 남기지 않는다.
  - 불러 본 시각을 적어 두고, 실패해도 같은 날 15분 안에는 다시 부르지 않는다. 다만 오늘 받은 것이 없으면 탭을 열 때마다 부른다.
- 새로고침은 `basic` → 일정 → `stat` 차례로 부른다(데스크톱은 일정이 먼저다). 모두 받은 뒤 한 번에 그리므로 화면은 같다.
- 레벨(`basic`)과 스탯은 보스컷이 쓴다. 탭의 필수 자료는 일정과 `basic` 이고, 스탯은 없어도 그린다.
- 이 창에서 세팅 탭이 받아 둔 어빌리티가 있으면 조각에 함께 보낸다(`ability`). 적용 중인 것에 사냥 옵션이 있으면 보스컷에 한 줄(`Ability.HuntingText`)을 적고 판정은 바꾸지 않는다. 이 탭에서 새로 부르지는 않는다.
- 보스 표를 확인한 지 63일이 지났으면 보스컷에 한 줄(`BossCutModel.OldTableText`)을 적는다. 앱과 같은 글이고 판정은 바꾸지 않는다.
- 개요는 일정을 부르지 않는다. 이 탭에서 오늘 받아 둔 것이 있을 때만 점검과 요약에 쓴다.
- 일정은 키를 발급받은 계정의 캐릭터만 온다. 그날 접속하지 않은 캐릭터는 비어 올 수 있다. 응답에 `ocid` 나 계정 식별자는 없다.
- 닉네임으로 추가한 캐릭터는 일정을 부르지 않는다. `basic` 과 `stat` 만 다른 탭처럼 받고(열 때 없는 것만, 새로고침은 15분이 지난 것만) 보스컷만 보인다. 받아 둔 어빌리티와 장비는 다른 캐릭터처럼 함께 보낸다. 창으로 돌아와도 부르지 않는다.
- 보스 얼굴은 Open API 가 아니라 홈페이지 그림(`lwi.nexon.com`)이다. 키를 싣지 않는다.

## 2. 서버 조각

`POST /fragments/scheduler`. 돌려주는 것은 `<div class="page-content" data-page="scheduler">` 다.

```json
{ "basic": {}, "scheduler": {}, "stat": {}, "stat-fetched-at": "2026-12-24T08:30:00.000Z", "ability": {}, "item-equipment": {} }
```

`stat-fetched-at` 은 브라우저가 스탯을 받은 시각이고, 나머지는 넥슨 응답 원문이다.

| 받은 것 | 하는 일 |
|---|---|
| `basic` 이 없거나 풀리지 않음 | 400 |
| `scheduler` 가 없거나 풀리지 않음 | "아직 불러온 스케줄러 정보가 없습니다" |
| `is-added` 가 `true`(닉네임으로 추가한 캐릭터) | `scheduler` 를 보지 않고 보스 표의 보스를 모두 그린다. 묶음의 제목은 "보스컷", 거르기는 전체와 해볼 만뿐이고 끝낸 수, 막대, "인게임 등록 항목만 보기"가 없다 |
| `is-added` 인데 보스컷을 셈할 수 없음 | "스탯이 없어 보스컷을 계산할 수 없습니다" |
| `scheduler` 가 비어 있음(`IsEmpty`) | "등록된 스케줄러 항목이 없습니다" |
| `stat` 이 없거나 풀리지 않음, `CombatState.From` 이 null | 보스컷 없이 일정만 그린다 |
| `stat` 은 있는데 시각이 없거나 읽을 수 없음 | 400 |
| `ability` 가 없거나 풀리지 않음 | 사냥 세팅 글 없이 그린다 |
| `item-equipment` 가 없거나 풀리지 않음 | 물약을 공격력% 80% 로 가정해 셈하고 그렇게 적는다 |

- `stat` 의 `{}` 는 Core 에서 `JsonException` 이다. 조각 전체를 400 으로 돌리면 접속하지 않은 캐릭터의 일정을 볼 수 없으므로 스탯만 버린다. 공용의 `DecodeReadable` 을 쓰고 이름을 `data-unreadable` 에 적는다.
- `BossCutModel` 은 넘긴 시각을 시간대 그대로 적는다(`Basis`). **한국 시각으로 바꿔 넘긴다.** `ToOffset` 은 9999년 끝에서 오류를 던지므로 그런 값은 400 으로 막는다.

```csharp
var basic = Decode(CharacterResource.Basic, responses.Basic);
var scheduler = DecodeReadable(CharacterResource.Scheduler, responses.Scheduler, "scheduler", unreadable);
var stat = DecodeReadable(CharacterResource.Stat, responses.Stat, "stat", unreadable);
var fetchedAt = responses.Stat is null ? default : KoreanTime(responses.StatFetchedAt ?? throw new JsonException());
var cut = CombatState.From(basic, stat) is { } state ? new BossCutModel(BossTable.Current, state, basic.Job, fetchedAt) : null;

static DateTimeOffset KoreanTime(DateTimeOffset time) =>
    time.Year < 9999 ? time.ToOffset(TimeSpan.FromHours(9)) : throw new JsonException();
```

조각은 보스컷이 있는 보스 100개에 136KB, 500개에 654KB, 본문 상한까지 채운 4,990개에 6.5MB 다(압축 전). 세 목록을 더한 항목 수가 `MaxRows`(500)를 넘으면 413 을 준다.

## 3. 쓰는 파일

**그대로 쓰는 것**

| 어디 | 무엇 |
|---|---|
| Core | `CharacterResource.Scheduler`, `CharacterScheduler.RemainingBosses()`, `SchedulerEntry` 의 `CountText`·`CycleLabel`·`DifficultyLabel`, `CombatState.From`, `BossTable.Current`, `BossCutModel`(칸에 적을 말과 결과), `BossCutText`(설명과 출처), `SchedulerNames.Shorten`(줄인 이름) |
| 앱 (DesktopAsset) | `Assets/Menu/scheduler.png` |
| 웹 | `CharacterBanner`(얇은 것), `ExperienceBar`, `Guide`, `Gauge`, `LineIcon` |

보스컷의 규칙과 문구는 모두 Core 에 있어 옮겨 적거나 Avalonia 형식을 흉내 낼 것이 없다. 웹은 색만 정한다.

`Hexa/SchedulerModel.cs`(CommunityToolkit)와 `Shared/BossArt.cs`(SkiaSharp)는 연결할 수 없다. 거르는 규칙은 `scheduler.js` 에, 얼굴의 주소와 자리는 `faces.js` 에 옮긴다.

**새로 쓰는 것**

- `Components/SchedulerPage.razor`
- `wwwroot/scheduler.js`, `wwwroot/faces.js`
- `web/MapleDock.Web.Tests/` 의 `SchedulerTests.cs`, `scheduler.test.mjs`, `faces.test.mjs`
- `wwwroot/character.css` 의 "일정" 토막

## 4. SchedulerPage.razor

서버가 모든 항목을 그리고, 거르기는 브라우저가 속성을 보고 한다. 뼈대는 다음과 같다. 이름은 9장의 CSS 와 10장이 쓰는 것이다.

```razor
<div class="page-content" data-page="scheduler" data-unreadable="@Unreadable">
    <CharacterBanner Basic="Basic" />
    @* 일정이 없거나 비었으면 .schedule 대신 Guide 하나를 둔다(2장). *@
    <div class="schedule scroll">
        <div class="schedule-top">@* 체크 상자, 결정석, "보스컷" *@</div>
        <section class="panel">@* 일일과 주간에 하나씩. ul.entries > li.entry, 이름은 .entry-name *@</section>
        <section class="panel bosses">@* 보스. ul.entries > li.boss *@</section>
        <div id="scheduler-tip" class="tooltip" popover></div>
    </div>
    <ExperienceBar Basic="Basic" />
</div>
```

| 자리 | 속성 |
|---|---|
| 콘텐츠와 보스 칸 | `data-registered`, `data-done`, `data-unknown`(끝냈는지 알 수 없는 것. 줄은 보이되 끝낸 수와 전체에서 빼고, 묶음이 모두 그러면 수와 막대를 숨긴다) |
| 보스 칸 | 위의 셋과 `data-cycle`(온 글자 그대로), `data-remaining`, `data-worth` |
| 보스 묶음 | `data-done`, `data-total`: 서버가 준 주간 횟수. null 이면 빠진다 |
| 거르는 버튼 | `data-filter` |
| "보스컷" | `data-show` |
| 얼굴의 첫 글자 | `data-boss`: 받은 그대로의 이름. `faces.js` 가 이 안의 글자를 얼굴로 바꾼다 |

- 참·거짓 속성은 Razor 가 거짓이면 뺀다. 스크립트와 CSS 는 속성이 있는지만 본다.
- `data-remaining` 은 `RemainingBosses()` 에 든 것이다. 난이도를 합치는 규칙과 주간 열둘 제한이 여기 있으므로 브라우저에 다시 적지 않는다. `data-worth` 는 그 가운데 `Cell(entry).IsWorthTrying` 인 것이다.
- 버튼의 차례는 전체, 남은 보스, 해볼 만, 완료, 주간, 월간, 일간이다. "해볼 만"은 보스컷이 있을 때만 둔다.
- 줄인 이름(`SchedulerNames.Shorten`)은 거르기 전의 묶음으로 정하고, 온 이름은 `title` 에 둔다.
- 끝낸 수와 막대는 거르면 달라져 수는 빈칸, 막대는 `<Gauge Value="0" />` 으로 두고 `scheduler.js` 가 채운다. 막대는 `.fill` 의 `width` 속성을 고친다.
- 보스컷을 보이면 `BossCutText` 의 설명과 출처를 모두 둔다. `Source` 는 `Basis` 줄의 툴팁이다.
- 칸의 `Tip` 은 칸을 덮는 투명한 버튼의 `title` 한 곳에만 적는다. 누르면 하나뿐인 팝오버에 그 글을 넣는다.

보스 칸은 다음과 같다. `remaining` 은 `scheduler.RemainingBosses().ToHashSet()`, `cut` 은 보스컷이 없으면 null 이다.

```razor
var cell = cut?.Cell(entry);
<li class="boss" data-cycle="@entry.Cycle" data-registered="@entry.IsRegistered" data-done="@entry.IsComplete" data-unknown="@entry.IsUnknown"
    data-remaining="@remaining.Contains(entry)" data-worth="@(remaining.Contains(entry) && cell is { IsWorthTrying: true })">
    @* 얼굴, 이름, 난이도, 주기와 cell.Shortage *@
    @if (cell is { Lines.Count: > 0 })
    {
        <div class="verdicts">@foreach (var line in cell.Lines) { <span class="@Color(line.Verdict)">@line.Text</span> }</div>
    }
    @if (cell is { HasRates: true })
    {
        <div class="cuts">@foreach (var rate in cell.Rates) { <div><span class="secondary">@rate.Label</span><span class="number">@rate.Text</span><span class="muted">@rate.Parts</span></div> }@foreach (var row in cell.Rows) { <div><span class="muted">@row.Doping</span><span class="number">@row.Range</span><strong class="@Color(row.Verdict)">@row.Text</strong></div> }</div>
    }
    @if (cell is not null)
    {
        <button type="button" class="tip" popovertarget="scheduler-tip" title="@cell.Tip" aria-label="@($"{entry.Name} {entry.DifficultyLabel} 보스컷 자세히")"></button>
    }
</li>
```

```csharp
private static string Color(BossVerdict? verdict) => verdict switch
{
    BossVerdict.Ample => "ok",
    BossVerdict.Varies => "star",
    BossVerdict.Tight => "warning",
    _ => "secondary",
};
```

`BossCutLine.Verdict` 는 셈하지 않았으면 null 이다. 글자는 `Verdict` 가 아니라 `Text` 를 쓴다.

## 5. scheduler.js

```js
const FILTERS = {
    all: () => true,
    remaining: entry => entry.isRemaining,
    worth: entry => entry.isWorth,
    done: entry => entry.isDone,
    bossWeekly: entry => entry.cycle === "bossWeekly",
    bossMonthly: entry => entry.cycle === "bossMonthly",
    bossDaily: entry => entry.cycle === "bossDaily",
};

/** 묶음 하나에서 보일 항목과 끝낸 수. fixed 는 서버가 준 주간 보스의 수이고, 있으면 세지 않고 그것을 쓴다. */
export function arrange(entries, { filter, registeredOnly }, fixed = {}) {
    const shown = entries.filter(entry => (!registeredOnly || entry.isRegistered) && FILTERS[filter](entry));
    return { shown, done: fixed.done ?? shown.filter(entry => entry.isDone).length, total: fixed.total ?? shown.length };
}

/** 한국 날짜. 일정은 한국 자정에 새로 시작한다. */
export const koreanDay = time => new Date(time.getTime() + 9 * 60 * 60 * 1000).toISOString().slice(0, 10);

/** 받은 적이 없으면(undefined) 거짓이다. */
export const isToday = (time, now = new Date()) => time !== undefined && koreanDay(time) === koreanDay(now);

/** 저절로 받을 응답의 이름. times 는 응답마다 받은 시각, triedAt 은 저절로든 새로고침이든 일정을 마지막으로 부른 시각이다. */
export function dueResponses(times, triedAt, now, { isOpening }) {
    const hasToday = isToday(times.scheduler, now);
    if (hasToday && isRecent(times.scheduler, now)) return [];
    if ((hasToday || !isOpening) && isRecent(triedAt, now) && isToday(triedAt, now)) return [];
    return hasToday ? ["scheduler"] : ["scheduler", ...["basic", "stat"].filter(name => !isRecent(times[name], now))];
}
```

- `isRecent` 는 `nexon.js` 의 것을 쓴다. 받은 적이 없어 `undefined` 면 거짓이다.
- 불러올 때 `document` 를 만지지 않는다. `node --test` 가 이 파일을 부른다. 손잡이는 `character.js` 가 조각을 붙이기 전에 부르는 `watchSchedule(새 .schedule, 보이던 .schedule)` 이 그 조각에 건다. 고른 것은 화면에만 있고, 보이던 것에서 새 것으로 옮긴다.
- 창으로 돌아온 것은 `window` 의 `focus` 와 `visibilitychange`(보이게 됐을 때)로 안다. 게임 창에서 돌아올 때는 앞의 것만, 휴대폰에서는 뒤의 것만 올 수 있어 둘 다 듣는다. 부르기 전에 `triedAt` 을 적으므로 두 번 부르지 않는다.
- 다른 칸의 툴팁을 누르면 닫혔다 열리지 않고 글만 바뀌게 한다: 팝오버가 열려 있고 글이 다르면 `preventDefault()` 한 뒤 글을 바꾼다.

## 6. 상태와 조작

모두 서버를 부르지 않는다.

| 조작 | 바뀌는 것 |
|---|---|
| "인게임 등록 항목만 보기" | 세 묶음을 함께 거른다. 일일·주간은 남은 것으로 수와 막대를 다시 세고, 남은 것이 없으면 묶음이 사라진다. 보스 묶음은 남는다 |
| 보스 거르기 | 보스만. 하나만 고르고, 등록 항목 조건과 함께 걸린다 |
| "보스컷" | 보스 묶음의 머리가 위에서 8 떨어진 자리에 오게 내리고 초점도 옮긴다 |
| 보스 칸, 근거 줄 | 마우스를 올리면 브라우저의 툴팁, 누르면 같은 글의 팝오버 |

- 보스의 수와 막대는 서버가 준 주간 횟수라 걸러도 그대로다. null 인 값만 남은 것으로 센다.
- 레벨이 낮은 캐릭터는 보스가 있어도 전체가 0 으로 온다. 수와 막대, 윗줄의 결정석을 숨긴다.
- 끝낸 수가 전체와 같으면 수의 색이 `--maple` 이 된다.
- 새로고침하거나 탭을 오가도 고른 것과 스크롤이 남는다. 다른 캐릭터를 열거나 키를 지우면 처음으로 돌아간다. 저장소에는 두지 않는다.
- 스탯이 없어져 "해볼 만"이 사라지면 전체로 돌아간다.

## 7. 비었을 때와 실패

| 상태 | 보이는 것 |
|---|---|
| 처음 받는 중 | "스케줄러 정보를 불러오는 중" |
| 일정을 못 받음(처음) | "아직 불러온 스케줄러 정보가 없습니다", 끊겼으면 "연결하지 못했습니다" + 알림 띠 |
| 새로고침이나 저절로 받기가 실패 | 보이던 것을 두고 알림 띠 |
| 스탯만 못 받음 | 일정은 보이고 알림 띠. 보스컷 버튼, 설명, "해볼 만", 칸의 결과가 없다 |
| 걸렀더니 묶음이 하나도 없음(보스가 원래 없음) | "조건에 맞는 스케줄러 항목이 없습니다." |
| 거른 보스가 없음 | 묶음과 버튼은 두고 "해당 조건의 항목이 없습니다." |
| 표에 없는 보스 | 결과와 툴팁 버튼 없이 얼굴·이름·난이도만 |
| 모르는 난이도·주기 | 온 글자 그대로. 난이도는 이지의 색 |

## 8. 보스 얼굴

사용자가 2026-12-25 에 쓰기로 정했다([plan.md](../plan.md)). `wwwroot/faces.js` 가 한다.

주소와 자리는 `Shared/BossArt.cs` 의 표를 `faces.js` 에 옮긴 것이고, `faces.test.mjs` 가 두 표를 견준다. 스물두 보스가 든 공지 그림은 876×30807 이라 통째로 풀면 100MB 를 넘는다. Mac 의 Chrome 에서 셋을 견주었다.

| 방법 | 화면 프로세스의 메모리 |
|---|---|
| `<svg viewBox>` 나 CSS 로 잘라 보이기 | +304MB. 그래픽 프로세스도 +313MB |
| `createImageBitmap(blob, x, y, …)` | +94MB, 끝나면 돌아옴 |
| **받는 대로 풀고 얼굴 줄에서 멈춤** | **+34~41MB** |

- 공지 그림은 셋째 방법으로, 저마다의 그림 일곱은 `createImageBitmap` 으로 자른다. 일곱은 커야 1199×1273 이라 통째로 풀어도 된다.
- 공지 그림은 앞의 42%(1.8MB)만 있으면 되고 거기서 연결을 끊는다. 빠른 회선에서는 끊기 전에 더 온다(2.0~3.9MB). 일곱의 합은 2.6MB 다. 그래서 얼굴이 화면에 들어올 때만 받는다.
- 결과는 보일 크기의 `<canvas>` 에 그린다. 큰 그림을 CSS 로 줄이면 거칠다. CSP 의 `img-src` 에 `blob:`·`data:` 가 없다. 자른 것은 그 창의 메모리에만 두고, 조각이 바뀌어도 다시 받지 않는다.
- 받기 전, 그림이 없는 보스, 받지 못함, 형식이 바뀜은 모두 이름의 첫 글자다. 자리 44×44 는 처음부터 있어 밀리지 않고, 알림은 띄우지 않는다.
- 서버에서 잘라 주지 않는다. 서버가 켜질 때마다 4MB 를 받아야 하고, 그림을 기기에서 받는 데스크톱과도 달라진다.

- 모듈은 일정을 처음 그릴 때 `character.js` 가 받는다. 첫 화면과 다른 탭은 받지 않는다. 모듈을 받지 못해도 첫 글자가 남고 알리지 않는다.
- 받지 못한 것(끊김, 60초 넘음, HTTP 오류)은 조각을 다시 그릴 때 다시 받는다. 받았는데 자를 수 없는 것은 창을 새로 열 때까지 다시 받지 않는다.

## 9. 화면

색 다섯을 `:root` 에 더한다. 이름이 `ThemeBrushes.cs` 와 같아 지금의 색 시험이 견준다.

`--easy: #66707f; --normal: #287c8f; --hard: #b83c62; --chaos: #6a4c9c; --extreme: #8e1f2b;`

- 끝낸 보스는 얼굴만 0.45 로 흐리다. 얼굴의 바탕은 그대로다.
- 같은 줄의 보스 칸은 가장 높은 것에 맞추고 내용은 세로 가운데다. 1200×800 에서 칸 높이는 콘텐츠 33, 보스 64, 필요 전투력이 있는 보스 107 이다.
- 빈 목록의 글("해당 조건의 항목이 없습니다.")은 선 아래 12 에 온다.

다시 찾기 번거로운 것만 남긴다.

```css
/* 결정석이 없어도 "보스컷"을 마지막 칸에 둔다. */
.schedule-top { display: grid; grid-template-columns: minmax(0, 1fr) auto auto; align-items: center; gap: 8px; min-height: 32px; }
.schedule-top button { grid-column: -2; }
.bosses { scroll-margin-top: 8px; }
/* relative: 숨은 글자 "완료"의 자리가 .scroll 밖으로 잡히면 문서에 스크롤이 하나 더 생긴다. */
.entry, .boss { position: relative; }
.boss .tip { position: absolute; inset: 0; padding: 0; border: 0; border-radius: 10px; background: transparent; }
.tooltip { max-width: min(480px, 100vw - 32px); max-height: calc(100dvh - 32px); margin: auto; white-space: pre-line; overflow-y: auto; }
@media (max-width: 700px) {
    .entries { display: grid; grid-template-columns: repeat(auto-fill, minmax(min(230px, 100%), 1fr)); }
    .bosses .entries { grid-template-columns: repeat(auto-fill, minmax(min(290px, 100%), 1fr)); }
    .entry, .boss { width: auto; }
    .entry-name { white-space: normal; }
}
```

**360px.** 체크 상자가 한 줄, 결정석과 "보스컷"이 다음 줄이다. 보스의 버튼은 제목 아랫줄로 내려가 줄을 바꾼다. 칸은 폭을 채우고 이름은 말줄임 대신 줄을 바꾼다. 누르는 곳은 32px 이상이다.

**접근성**

- 거르는 버튼은 `aria-pressed`, 묶음의 제목은 `h3`. 막대는 곁에 끝낸 수가 있어 화면 읽기에 숨긴다. 끝낸 것은 색 말고 숨은 글자 "완료"로도 읽힌다. 얼굴의 첫 글자는 `aria-hidden` 이다.
- 칸을 덮는 버튼의 이름은 "스우 하드 보스컷 자세히"처럼 적는다. 키보드로 닿고 Esc 나 바깥 누르기로 닫힌다.

## 10. 다른 탭과 함께 만지는 파일

표의 것은 모두 넣었다.

받기, 일부 실패, 안내 문구, 개요 다시 그리기, 탭 줄은 [common.md](common.md)에 있다. 이 탭이 더하는 것만 적는다.

**`wwwroot/character.js`.** 개요의 `extras` 에 `scheduler` 를, `PAGES` 에 아래를 더한다.

```js
    // 조회 시각은 일정을 받은 시각이다. 셋 가운데 가장 오래된 것이 아니다.
    scheduler: { calls: ["basic", "scheduler", "stat"], optional: ["stat"], extras: ["ability", "item-equipment"], dated: ["scheduler"] },
```

- `update` 는 조회 시각을 `dated` 에서, 없으면 `calls` 에서 센다.
- 일정의 주소만 `character/` 가 붙지 않는다. 주소를 만드는 줄을 `addressOf` 로 뗀다(스킬 탭이 먼저 떼었으면 거기에 더한다).
- `draw` 가 이 조각에만 `stat-fetched-at` 을 더한다. 값은 `responses.stat.time` 의 `toISOString()` 이다.
- 새로고침에서 일정은 오늘(한국 날짜) 받은 것일 때만 15분 규칙으로 뺀다.
- 탭을 고를 때와, 일정 탭을 보던 창으로 돌아올 때는 `isBehind` 대신 `dueResponses` 가 준 이름만 받는다. 이름은 차례(`turn`)가 와서 정말 부를 때 고르고, 받아 둔 `basic` 이 없으면 더한다. 준 것이 없어도 `drawn` 과 다르면(개요에서 스탯을 새로 받음) 조각만 다시 받는다.
- 오늘 받은 일정이 있어 일정 한 건만 저절로 다시 받았는데 조각에 `.schedule` 이 없고 보이던 화면에는 있으면, 새 응답과 조각을 버린다.
- 개요에는 오늘 받은 일정만 보낸다. 날이 바뀐 뒤 개요를 열면 뒤에서 다시 그린다.
- `show` 가 조각을 붙이기 전에 `watchSchedule` 을 부른다(넣었다). 고른 것이 화면에 있어 캐릭터를 닫을 때 알릴 것은 없다. 같은 자리에서 `faces.js` 를 받아 `watchFaces` 를 부른다.

| 파일 | 고칠 것 |
|---|---|
| `SecurityHeaders.cs` | `connect-src` 에 `https://lwi.nexon.com`. 없으면 얼굴 받기가 막힌다. `WebTests` 의 CSP 문자열도 고친다 |
| `Fragments.cs` | `CharacterResponses` 에 `scheduler`, `stat-fetched-at`. `/fragments/scheduler` 와 항목 수의 상한. 개요에도 일정을 넘긴다 |
| `Components/OverviewPage.razor` | 일정을 받아 `DiagnosticItem.Evaluate` 와 `CharacterSummaryText.Make` 에 넘긴다. 문구는 Core 에 있다 |
| `Components/Home.razor` | `Pages` 의 맨 끝에 `scheduler`(값은 [common.md](common.md) 4절). 바닥글을 "서체·아이콘·보스 표 고지"로 |
| `Components/Notices.razor` | `Shown` 에 `"MapleStory Wiki"`. 보스 표는 CC BY-NC-SA 3.0 이라 출처를 반드시 보인다. 제목과 시험 `고지에_서체와_아이콘만_있다` 도 고친다 |
| `wwwroot/app.css`, `wwwroot/character.css` | 색 다섯, 일정 토막 |
| `MapleDock.Web.csproj` | `Menu/scheduler.png` |
| `.github/workflows/web.yml` | paths 두 곳에 `Shared/BossArt.cs` |
| `web/MapleDock.Web.Tests/WebTests.cs` | `그림과_서체와_스타일을_지문이_붙은_주소로_준다` 의 이름에 `"scheduler"` |
| `web/README.md`, `docs/design.md`, `docs/status.md` | 탭 목록, 데스크톱과 다른 곳, 웹이 쓰는 앱의 파일 |

## 11. 시험

자료는 시험 안에 지어내 적는다. `ScreenCaptures.cs` 의 `scheduler/character-state` 자료를 옮기면 데스크톱 그림과 바로 견줄 수 있다.

`SchedulerTests.cs`

1. 세 묶음과 순서, 결정석, 줄인 이름과 `title` 의 온 이름, 완료·등록 속성
2. 남은 보스: 한 난이도를 끝내면 다른 난이도도 빠진다. 일간과 주간은 따로 센다. 주간 열둘을 채우면 주간 보스는 시즌 보스만 남는다. `data-worth` 는 `data-remaining` 이 있는 칸에만 있다
3. 보스컷: 배율과 내역, 방무 물약을 켰을 때의 "물약 뒤"와 "노도핑 방무 부족", 필요 전투력 두 줄, 결과만 있는 칸, "입장 N", "포스 -N", 표에 없는 보스, 결과의 색 클래스, `BossCutText` 의 문구가 모두 있음
4. 조회 시각이 한국 시각이다: `2026-12-24T15:30:00Z` 는 "12월 25일 00:30". 시각이 없거나 `9999-12-31T23:59:59Z` 이면 400
5. `stat` 이 없음(시각도 없음), `{}`, 방어율 무시가 빠짐: 200 이고 보스컷과 "해볼 만"이 없다. `{}` 만 `data-unreadable="stat"`
6. `scheduler` 가 `{}`, 없음, 풀리지 않음: 2장의 안내
7. 전체가 0 이면 결정석 글이 없고 `data-total="0"`
8. 이름·난이도·주기에 든 HTML 과 따옴표가 글자로 나온다. `조각에_스타일과_스크립트를_적지_않는다` 에도 더한다
9. 개요에 일정을 보내면 점검과 요약에 결정석이 든다. 고지에 "CC BY-NC-SA 3.0"이 있다
10. 항목 500개는 200, 501개는 413
`scheduler.test.mjs`

11. `arrange`: 필터 일곱, 등록과 함께, 서버의 수가 둘 다 / 하나만 / 없을 때
12. `koreanDay`: UTC 14:59 와 15:00
13. `dueResponses`: 15분 안과 뒤, 자정을 넘김, 불러 본 지 15분 안(오늘 것이 있을 때, 없을 때, 탭을 열 때와 창으로 돌아올 때)

`faces.test.mjs`

14. `BossArt.cs` 를 글로 읽어 이름, 주소, 자리가 `faces.js` 와 같다. 앱이 보스를 더하면 여기서 깨진다
15. `cutPng`: 지어낸 PNG(필터 0~4, IDAT 여럿, 조각난 바이트)에서 자른 값. 다른 색 형식, 자를 자리가 없음, 끊긴 자료, HTML 이면 오류

브라우저로 볼 것: 1장의 건수, 오늘 것이 있을 때 저절로 받은 빈 일정이 보이던 것을 지우지 않음, 어제 것은 빈 일정으로 바뀜, 다른 탭을 볼 때 창으로 돌아와도 부르지 않음, 조작할 때 서버 호출 0건, 새로고침 뒤 고른 것이 남음, 얼굴 요청에 키 헤더가 없음, 그림 호스트를 막았을 때 첫 글자, 콘텐츠가 많아도 문서에 스크롤이 생기지 않음, 1200·768·360 의 화면.

## 12. 데스크톱과 다른 것

| 다른 것 | 까닭 |
|---|---|
| 툴팁이 브라우저의 모양이고, 누르면 화면 가운데에 팝오버로도 나온다 | 터치와 키보드로 닿게 한다 |
| 보스컷이 있는 칸에서는 이름에 올려도 칸의 툴팁이 나온다 | 버튼이 칸을 덮는다 |
| 스탯의 조회 시각은 한국 시각, 배너의 조회 시각은 기기 시각이다 | 앞은 서버가, 뒤는 브라우저가 적는다. 한국 밖에서만 다르다 |
| 얼굴은 화면에 들어올 때 받는다 | 휴대폰의 데이터를 아낀다 |
| 700px 아래의 배치 | 데스크톱에 없는 폭 |
| "물약 고르기"가 "내 전투력" 줄에 있다. 데스크톱은 설명 아래, 펼쳐지는 칸 바로 위에 있다 | 데스크톱은 설명을 접지 않아 그 줄에 두면 칸과 멀어진다 |
| 펼친 물약 칸은 다른 캐릭터를 보고 돌아와도 남는다. 데스크톱은 다시 접힌다 | 데스크톱은 캐릭터를 옮기면 화면을 새로 만든다 |

## 13. 확인한 것과 확인하지 못한 것

**돌려 본 것**

- 2장의 처리와 4장의 칸은 새 `main` 의 Core 에 붙여 빌드하고, 지어낸 응답으로 조각을 받아 보았다. 빌드 경고는 없었다.
- 5장과 얼굴의 `cutPng` 는 Node 로 돌렸다.
- 2절부터 7절까지와 9절은 만든 뒤 `SchedulerTests.cs`, `scheduler.test.mjs` 로 시험했다. 창 없는 Chrome 에서 `ScreenCaptures.cs` 와 같은 자료로 1200×800, 768, 360 을 보았고, 1200 에서 칸의 자리가 데스크톱 그림과 3px 안으로 맞았다.
- 가짜 넥슨을 두고 `character.js` 에 일정의 주소와 `stat-fetched-at` 만 임시로 넣어 써 보았다. 개요 뒤에 열면 일정 1건이고, 거르기는 호출 0건, 새로고침 뒤에 고른 것과 스크롤이 남으며, 스탯이 `{}` 로 오면 "해볼 만"에서 전체로 돌아가고, 문서에 스크롤이 생기지 않았다.
- 얼굴 받기, 메모리, 칸 높이, 320·360px 에서 가로로 넘치지 않는 것은 손으로 적은 같은 모양의 HTML 을 창 없는 Chrome(Mac)에 띄워 쟀다. 막대는 그때 `<progress>` 였다. "남은 보스" 버튼을 넣기 전이라 버튼 줄은 다시 본다.
- 얼굴은 2026-12-25 에 실제 그림 여덟으로 보았다. 폭 1200 과 360 에서 스물아홉 보스가 모두 제 얼굴로 잘렸다. 받은 것은 5.6~6.1MB(공지 3.0~3.5, 나머지 2.6)이고, 화면 프로세스는 탭을 여는 것까지 더해 150MB 쯤에서 많아야 205MB 였다(창 없는 Chrome, Mac). 가짜 그림으로 자르는 자리와, 받지 못하면 첫 글자가 남는 것은 `e2e.mjs` 가 본다.

**확인하지 못한 것**

- 창으로 돌아오는 것은 창 없는 Chrome 에 `focus` 를 보내 봤다(`e2e.mjs`). 실제 창과 휴대폰에서 오가 보지는 않았다.
- 항목 500개는 그려지는지만 보았다. 512MiB 컨테이너에서 동시에 4건은 재지 않았다.
- 웹 조각을 실제 응답으로 그려 보지 않았다. 콘텐츠와 보스가 몇 개 오는지, 한 난이도를 끝냈을 때 다른 난이도도 완료로 오는지 모른다.
- Safari, Firefox, 휴대폰의 메모리와 시간. `DecompressionStream` 은 Safari 16.4, `popover` 는 17 부터로 알고 있다. 틀은 17.4 전의 Safari 에서도 돌게 `AbortSignal.any` 를 쓰지 않는다.
- 연결을 끊은 공지 그림을 다음에 캐시에서 쓰는지는 Chrome 에서만 보았다. 다른 브라우저는 다시 받을 수 있다.
- 체크한 상자의 모양은 데스크톱 그림에 없다. 테마대로 주황 바탕에 어두운 체크(`--on-maple`)로 짐작해 넣었다.

## 물약 고르기 (2026-12-26)

데스크톱에 넣은 물약별 보스컷을 웹에도 넣었다. 규칙과 수치의 근거는 [design.md](../design.md)의 "보스컷"에 있다.

- `BossCutText` 의 설명은 "숫자 보는 법"(`.cut-help`)에 접어 둔다. 새로 받아도 펼친 채로 남는다. 경고와 `Basis` 줄은 접지 않는다.
- 물약의 목록은 접어 두고 "내 전투력" 줄의 "물약 고르기"로 펼친다. 합계는 접어도 보인다. 처음에는 늘 펼쳐 두었는데, 보스가 첫 화면 아래로 밀려나 얼굴도 늦게 받았다(e2e 가 잡았다). 새로 받아도 펼친 채로 남는다.
- 켠 물약의 이름은 `localStorage` 의 `potions` 에 켠 차례대로 두고 모든 캐릭터가 함께 쓴다. 없거나 깨졌으면 흙도핑이다. 저장하지 못하면 창을 닫을 때까지만 남는다. 다른 캐릭터에서 바꾸고 돌아오면 받아 둔 일정도 다시 셈한다. 키 지우기를 누르면 지운다.
- 조각에 `potions` 로 함께 보내고 셈은 서버가 한다. 모르는 이름은 버린다. 보내지 않으면(앞 배포의 화면) 고르는 칸 없이 흙도핑으로 그린다. 공격력이나 크뎀을 읽지 못해도 같다.
- 켜고 끄는 규칙(`fitPotions`, `togglePotion`)만 브라우저에 옮겨 적었다. 저장한 것을 읽을 때도 거쳐, 없어진 물약이나 지금은 함께 쓸 수 없는 것은 켜지지 않는다. 누르면 바로 표시가 바뀌고 숫자가 뒤따른다. 함께 쓸 수 없는 묶음과 자리는 서버가 `data-kinds`, `data-slot` 으로 준다. 처음 켜진 것과 자리의 수가 Core 와 같은지는 `SchedulerTests` 가 본다.
- 물약마다 그림과, 그 물약 하나만 먹었을 때의 증가율(20분 평균)을 적는다. 방무만 올리는 것은 숫자 대신 "보스마다 다름"이다. 그림은 넥슨의 주소(`MapleImage.Potion`)이고, 주소가 없는 넷은 데스크톱의 `Assets/Potion` 을 함께 싣는다. 받지 못하면 이름의 첫 글자가 나온다.
- 장비나 만료 탭에서 받아 둔 장비가 있으면 거기서 읽은 공격력%로 셈한다. 이 탭에서 새로 부르지는 않는다.
- 함께 먹을 수 없거나 자리가 모자라 저절로 꺼진 물약은 이름과 까닭을 칸 아래에 적는다(`turnedOff`).
- 고르는 칸(`PotionPicker.razor`)은 허수딜 기록과 함께 쓴다. 허수딜에서는 첫 화면이 커지지 않게 조각(`DummyResult.razor`)에 담아 준다. 데스크톱도 물약 칸을 `PotionPicker` 로 나눠 두 화면이 함께 쓴다.
- 받은 조각에서 합계와 칸의 결과, 툴팁, "해볼 만"만 옮긴다. 얼굴과 초점, 스크롤, 고른 필터가 그대로다. 넥슨은 부르지 않는다.
- 빠르게 여러 번 누르면 마지막 것만 쓴다. 서버에 닿지 못하면 켠 것을 앞으로 되돌리고 합계 자리에 까닭을 적는다.
