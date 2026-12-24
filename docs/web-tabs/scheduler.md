# 일정 탭 (웹)

데스크톱의 일정 탭(`Hexa/SchedulerView.axaml`, `Hexa/SchedulerModel.cs`)을 웹으로 옮길 때 필요한 것이다. 2026-12-24 의 `main` 과 웹 틀(개요, 장비)을 기준으로 적었다. 코드와 어긋나면 코드가 맞다.

- 앱의 파일은 `windows/MapleDock.App/`, 웹의 파일은 `web/MapleDock.Web/` 을 뺀 경로로 적는다. `Bosses/`, `Models/` 는 `windows/MapleDock.Core/` 아래다.
- 화면의 크기·간격·문구는 axaml 을 그대로 따른다. 여기에는 axaml 만 봐서는 알기 어려운 것만 적는다.
- 다른 탭과 함께 쓰는 것은 [common.md](common.md)에 있고 먼저 들어가 있다고 본다.
- 확인하지 못한 것은 맨 끝에 모았다.
- 2절부터 7절까지와 9절은 만들었다. 남은 것은 `character.js` 에 잇는 일(10절)과 보스 얼굴(8절)이다.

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
- 개요는 일정을 부르지 않는다. 이 탭에서 오늘 받아 둔 것이 있을 때만 점검과 요약에 쓴다.
- 일정은 키를 발급받은 계정의 캐릭터만 온다. 그날 접속하지 않은 캐릭터는 비어 올 수 있다. 응답에 `ocid` 나 계정 식별자는 없다.
- 보스 얼굴은 Open API 가 아니라 홈페이지 그림(`lwi.nexon.com`)이다. 키를 싣지 않는다.

## 2. 서버 조각

`POST /fragments/scheduler`. 돌려주는 것은 `<div class="page-content" data-page="scheduler">` 다.

```json
{ "basic": {}, "scheduler": {}, "stat": {}, "stat-fetched-at": "2026-12-24T08:30:00.000Z" }
```

앞의 셋은 넥슨 응답 원문이고, 마지막은 브라우저가 스탯을 받은 시각이다.

| 받은 것 | 하는 일 |
|---|---|
| `basic` 이 없거나 풀리지 않음 | 400 |
| `scheduler` 가 없거나 풀리지 않음 | "아직 불러온 스케줄러 정보가 없습니다" |
| `scheduler` 가 비어 있음(`IsEmpty`) | "등록된 스케줄러 항목이 없습니다" |
| `stat` 이 없거나 풀리지 않음, `CombatState.From` 이 null | 보스컷 없이 일정만 그린다 |
| `stat` 은 있는데 시각이 없거나 읽을 수 없음 | 400 |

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
- `wwwroot/scheduler.js`. 얼굴을 넣기로 하면 `wwwroot/faces.js`
- `web/MapleDock.Web.Tests/SchedulerTests.cs`, `web/MapleDock.Web.Tests/scheduler.test.mjs`
- `wwwroot/app.css` 의 "일정" 토막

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
| 콘텐츠와 보스 칸 | `data-registered`, `data-done` |
| 보스 칸 | 위의 둘과 `data-cycle`(온 글자 그대로), `data-remaining`, `data-worth` |
| 보스 묶음 | `data-done`, `data-total`: 서버가 준 주간 횟수. null 이면 빠진다 |
| 거르는 버튼 | `data-filter` |
| "보스컷" | `data-show` |
| 얼굴 | `data-boss`: 받은 그대로의 이름. 얼굴을 넣을 때 더한다 |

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
<li class="boss" data-cycle="@entry.Cycle" data-registered="@entry.IsRegistered" data-done="@entry.IsComplete"
    data-remaining="@remaining.Contains(entry)" data-worth="@(remaining.Contains(entry) && cell is { IsWorthTrying: true })">
    @* 얼굴, 이름, 난이도, 주기와 cell.Shortage *@
    @if (cell is { Lines.Count: > 0 })
    {
        <div class="verdicts">@foreach (var line in cell.Lines) { <span class="@Color(line.Verdict)">@line.Text</span> }</div>
    }
    @if (cell is { HasRows: true })
    {
        <div class="cuts">@foreach (var row in cell.Rows) { <div><span class="muted">@row.Doping</span><span class="number">@row.Range</span><strong class="@Color(row.Verdict)">@row.Text</strong></div> }</div>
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

/** 저절로 받을 응답의 이름. times 는 응답마다 받은 시각, triedAt 은 저절로든 새로고침이든 일정을 마지막으로 부른 시각이다. */
export function dueResponses(times, triedAt, now, { isOpening }) {
    const isToday = time => time !== undefined && koreanDay(time) === koreanDay(now);
    const hasToday = isToday(times.scheduler);
    if (hasToday && isRecent(times.scheduler, now)) return [];
    if ((hasToday || !isOpening) && isRecent(triedAt, now) && isToday(triedAt)) return [];
    return hasToday ? ["scheduler"] : ["scheduler", ...["basic", "stat"].filter(name => !isRecent(times[name], now))];
}
```

- `isRecent` 는 지금 이 파일에 있다. `nexon.js` 에 생기면 그것을 쓰고 지운다. 받은 적이 없어 `undefined` 면 거짓이다.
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

쓸지는 아직 정하지 않았다([README.md](README.md) "사용자가 정할 것"). 정할 때까지 이름의 첫 글자만 두고, `faces.js` 와 그 시험, `Shared/BossArt.cs` 연결, CSP 변경을 뺀다.

주소와 자리는 `Shared/BossArt.cs` 의 표를 `faces.js` 에 옮기고, 시험이 두 표를 견준다. 스물두 보스가 든 공지 그림은 876×30807 이라 통째로 풀면 100MB 를 넘는다. Mac 의 Chrome 에서 셋을 견주었다.

| 방법 | 화면 프로세스의 메모리 |
|---|---|
| `<svg viewBox>` 나 CSS 로 잘라 보이기 | +304MB. 그래픽 프로세스도 +313MB |
| `createImageBitmap(blob, x, y, …)` | +94MB, 끝나면 돌아옴 |
| **받는 대로 풀고 얼굴 줄에서 멈춤** | **+34~41MB** |

- 공지 그림은 셋째 방법으로, 저마다의 그림 일곱은 `createImageBitmap` 으로 자른다. 일곱은 커야 1199×1273 이라 통째로 풀어도 된다.
- 공지 그림은 앞의 42%(1.8MB)만 있으면 되고 거기서 연결을 끊는다. 빠른 회선에서는 끊기 전에 더 온다(2.0~3.9MB). 일곱의 합은 2.6MB 다. 그래서 얼굴이 화면에 들어올 때만 받는다.
- 결과는 `<canvas>` 로 보인다. CSP 의 `img-src` 에 `blob:`·`data:` 가 없다. 자른 것은 그 창의 메모리에만 두고, 조각이 바뀌어도 다시 받지 않는다.
- 받기 전, 그림이 없는 보스, 받지 못함, 형식이 바뀜은 모두 이름의 첫 글자다. 자리 44×44 는 처음부터 있어 밀리지 않고, 알림은 띄우지 않는다.
- 서버에서 잘라 주지 않는다. 서버가 켜질 때마다 4MB 를 받아야 하고, 그림을 기기에서 받는 데스크톱과도 달라진다.

돌려 본 코드다. `FACES` 는 `{ 이름: [주소, x, y, 한 변] }`, `BOARD` 는 공지 그림의 주소, `ICONS` 는 거기서 얼굴이 모인 자리 `{ x: 319, y: 9702, width: 230, height: 150 }`, `HOMEPAGE` 는 `https://lwi.nexon.com/maplestory/` 다.

```js
/** 얼굴이 화면에 들어올 때 받는다. 그 전과 받지 못했을 때는 서버가 그려 둔 이름의 첫 글자가 보인다. */
export function watchFaces(content) {
    const watcher = new IntersectionObserver(seen => {
        for (const { isIntersecting, target } of seen) {
            if (!isIntersecting) continue;
            watcher.unobserve(target);
            showFace(target);
        }
    });
    for (const portrait of content.querySelectorAll("[data-boss]")) {
        if (Object.hasOwn(FACES, portrait.dataset.boss)) watcher.observe(portrait);
    }
}

async function showFace(portrait) {
    const [address, x, y, side] = FACES[portrait.dataset.boss];
    const picture = await load(address);
    if (!picture) return;
    const face = document.createElement("canvas");
    face.width = face.height = side;
    face.getContext("2d").drawImage(picture.bitmap, picture.x - x, picture.y - y);
    portrait.replaceChildren(face);
}

const loading = new Map();

/** 자른 그림과 그것의 왼쪽 위 자리. 이 창에만 둔다. 받지 못한 것은 다음에 다시 받고, 받았는데 자를 수 없으면 다시 받지 않는다. */
function load(address) {
    if (!loading.has(address)) {
        loading.set(address, cut(address).catch(error => {
            if (error instanceof TypeError || error.name === "TimeoutError") loading.delete(address);
        }));
    }
    return loading.get(address);
}

async function cut(address) {
    const enough = new AbortController();
    setTimeout(() => enough.abort(new DOMException("", "TimeoutError")), 60_000);
    const response = await fetch(HOMEPAGE + address, { redirect: "error", signal: enough.signal });
    if (!response.ok) throw new TypeError(`HTTP ${response.status}`);
    if (address === BOARD) {
        const pixels = await cutPng(response.body, ICONS);
        enough.abort();
        return { bitmap: await createImageBitmap(new ImageData(pixels, ICONS.width)), ...ICONS };
    }
    const [, x, y, side] = Object.values(FACES).find(face => face[0] === address);
    const whole = await createImageBitmap(await response.blob());
    // 그림 밖을 자르면 오류 없이 투명한 그림이 온다. 그림이 바뀌었으면 자를 자리가 없을 수 있다.
    if (x + side > whole.width || y + side > whole.height) throw new Error("자를 자리가 없음");
    const bitmap = await createImageBitmap(whole, x, y, side, side);
    whole.close();
    return { bitmap, x, y };
}

/** PNG 를 받는 대로 한 줄씩 풀어 필요한 자리의 RGBA 만 남기고, 그 아래는 읽지 않는다. 뜻밖의 형식이면 오류를 던진다. */
export async function cutPng(body, { x, y, width, height }) {
    const { header, packed } = await openPng(body);
    const [fullWidth, fullHeight] = [header.getUint32(0), header.getUint32(4)];
    // 8비트 RGBA 이고 줄을 건너뛰어 담지 않은 것만 푼다. 그림이 바뀌었으면 자를 자리가 없을 수 있다.
    if (header.getUint8(8) !== 8 || header.getUint8(9) !== 6 || header.getUint8(12) !== 0) throw new Error("다른 형식");
    if (x + width > fullWidth || y + height > fullHeight) throw new Error("자를 자리가 없음");

    const pixels = new Uint8ClampedArray(width * height * 4);
    let row = new Uint8Array(1 + fullWidth * 4), above = new Uint8Array(row.length);
    let filled = 0, at = 0;
    // Safari 는 스트림을 for await 로 읽지 못한다.
    const rows = packed.pipeThrough(new DecompressionStream("deflate")).getReader();
    for (;;) {
        const { value: bytes, done } = await rows.read();
        if (done) throw new Error("끝까지 오지 않음");
        for (let from = 0; from < bytes.length;) {
            const part = bytes.subarray(from, from + row.length - filled);
            row.set(part, filled);
            from += part.length;
            filled += part.length;
            if (filled < row.length) break;
            restore(row, above);
            if (at >= y) pixels.set(row.subarray(1 + x * 4, 1 + (x + width) * 4), (at - y) * width * 4);
            if (++at === y + height) {
                rows.cancel().catch(() => {});
                return pixels;
            }
            [row, above, filled] = [above, row, 0];
        }
    }
}

/** 첫 칸의 번호대로 왼쪽(a), 위(b), 왼쪽 위(c)의 값을 더해 원래 값으로 되돌린다. 한 점은 네 칸이다. */
function restore(row, above) {
    const filter = row[0];
    if (filter === 0) return;
    for (let i = 1; i < row.length; i++) {
        const a = i > 4 ? row[i - 4] : 0, b = above[i], c = i > 4 ? above[i - 4] : 0;
        if (filter === 1) row[i] += a;
        else if (filter === 2) row[i] += b;
        else if (filter === 3) row[i] += (a + b) >> 1;
        else {
            const [toA, toB, toC] = [Math.abs(b - c), Math.abs(a - c), Math.abs(a + b - 2 * c)];
            row[i] += toA <= toB && toA <= toC ? a : toB <= toC ? b : c;
        }
    }
}

/** 머리(IHDR)와, 이어지는 IDAT 의 내용만 흘려 주는 스트림. */
async function openPng(body) {
    const reader = body.getReader();
    let rest = new Uint8Array();
    const some = async most => {
        while (rest.length === 0) {
            const { value, done } = await reader.read();
            if (done) throw new Error("끝까지 오지 않음");
            rest = value;
        }
        const part = rest.subarray(0, most);
        rest = rest.subarray(part.length);
        return part;
    };
    const take = async count => {
        const all = new Uint8Array(count);
        for (let at = 0; at < count;) {
            const part = await some(count - at);
            all.set(part, at);
            at += part.length;
        }
        return new DataView(all.buffer);
    };
    const chunk = async () => {
        const head = await take(8);
        return { length: head.getUint32(0), isPixels: head.getUint32(4) === 0x49444154 };
    };

    // PNG 가 아니면 뒤의 길이가 엉뚱한 큰 수라, 읽기 전에 멈춘다.
    const [signature, first] = [await take(8), await chunk()];
    if (signature.getUint32(0) !== 0x89504e47 || first.length !== 13) throw new Error("다른 형식");
    const header = await take(first.length);
    await take(4);
    let { length, isPixels } = await chunk();
    while (!isPixels) {
        await take(length + 4);
        ({ length, isPixels } = await chunk());
    }
    const packed = new ReadableStream({
        async pull(controller) {
            while (length === 0) {
                await take(4);
                ({ length, isPixels } = await chunk());
                if (!isPixels) return controller.close();
            }
            const part = await some(length);
            length -= part.length;
            controller.enqueue(part);
        },
    });
    return { header, packed };
}
```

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

`PAGES` 에 이름만 넣고 `watchSchedule` 만 이었다. 아래 `character.js` 의 나머지가 들어가기 전에는 일정의 주소가 틀려 탭이 열리지 않는다. 표의 것은 보스 얼굴에 드는 것(CSP, `faces.js`, `Shared/BossArt.cs`)만 빼고 넣었다.

받기, 일부 실패, 안내 문구, 개요 다시 그리기, 탭 줄은 [common.md](common.md)에 있다. 이 탭이 더하는 것만 적는다.

**`wwwroot/character.js`.** 개요의 `extras` 에 `scheduler` 를, `PAGES` 에 아래를 더한다.

```js
    // 조회 시각은 일정을 받은 시각이다. 셋 가운데 가장 오래된 것이 아니다.
    scheduler: { calls: ["basic", "scheduler", "stat"], optional: ["stat"], dated: ["scheduler"] },
```

- `update` 는 조회 시각을 `dated` 에서, 없으면 `calls` 에서 센다.
- 일정의 주소만 `character/` 가 붙지 않는다. 주소를 만드는 줄을 `addressOf` 로 뗀다(스킬 탭이 먼저 떼었으면 거기에 더한다).
- `draw` 가 이 조각에만 `stat-fetched-at` 을 더한다. 값은 `responses.stat.time` 의 `toISOString()` 이다.
- 새로고침에서 일정은 오늘(한국 날짜) 받은 것일 때만 15분 규칙으로 뺀다.
- 탭을 고를 때와, 일정 탭을 보던 창으로 돌아올 때는 `isBehind` 대신 `dueResponses` 가 준 이름만 받는다. 이름은 차례(`turn`)가 와서 정말 부를 때 고르고, 받아 둔 `basic` 이 없으면 더한다. 준 것이 없어도 `drawn` 과 다르면(개요에서 스탯을 새로 받음) 조각만 다시 받는다.
- 오늘 받은 일정이 있어 일정 한 건만 저절로 다시 받았는데 조각에 `.schedule` 이 없고 보이던 화면에는 있으면, 새 응답과 조각을 버린다.
- 개요에는 오늘 받은 일정만 보낸다. 날이 바뀐 뒤 개요를 열면 뒤에서 다시 그린다.
- `show` 가 조각을 붙이기 전에 `watchSchedule` 을 부른다(넣었다). 고른 것이 화면에 있어 캐릭터를 닫을 때 알릴 것은 없다.

| 파일 | 고칠 것 |
|---|---|
| `SecurityHeaders.cs` | `connect-src` 에 `https://lwi.nexon.com`. 없으면 얼굴 받기가 막힌다. `WebTests` 의 CSP 문자열도 고친다 |
| `Fragments.cs` | `CharacterResponses` 에 `scheduler`, `stat-fetched-at`. `/fragments/scheduler` 와 항목 수의 상한. 개요에도 일정을 넘긴다 |
| `Components/OverviewPage.razor` | 일정을 받아 `DiagnosticItem.Evaluate` 와 `CharacterSummaryText.Make` 에 넘긴다. 문구는 Core 에 있다 |
| `Components/Home.razor` | `Pages` 의 맨 끝에 `scheduler`(값은 [common.md](common.md) 4절), `Modules` 에 `faces.js`·`scheduler.js`. 바닥글을 "서체·아이콘·보스 표 고지"로 |
| `Components/Notices.razor` | `Shown` 에 `"MapleStory Wiki"`. 보스 표는 CC BY-NC-SA 3.0 이라 출처를 반드시 보인다. 제목과 시험 `고지에_서체와_아이콘만_있다` 도 고친다 |
| `wwwroot/app.css` | 색 다섯, 일정 토막 |
| `MapleDock.Web.csproj` | `Menu/scheduler.png` |
| `.github/workflows/web.yml` | paths 두 곳에 `Shared/BossArt.cs` |
| `web/MapleDock.Web.Tests/MapleDock.Web.Tests.csproj` | `Shared/BossArt.cs` 를 시험 자료로 복사 |
| `web/MapleDock.Web.Tests/WebTests.cs` | `그림과_서체와_스타일을_지문이_붙은_주소로_준다` 의 이름에 `"scheduler"` |
| `web/README.md`, `docs/design.md`, `docs/status.md` | 탭 목록, 데스크톱과 다른 곳, 웹이 쓰는 앱의 파일 |

## 11. 시험

자료는 시험 안에 지어내 적는다. `ScreenCaptures.cs` 의 `scheduler/character-state` 자료를 옮기면 데스크톱 그림과 바로 견줄 수 있다.

`SchedulerTests.cs`

1. 세 묶음과 순서, 결정석, 줄인 이름과 `title` 의 온 이름, 완료·등록 속성
2. 남은 보스: 한 난이도를 끝내면 다른 난이도도 빠진다. 일간과 주간은 따로 센다. 주간 열둘을 채우면 주간 보스는 시즌 보스만 남는다. `data-worth` 는 `data-remaining` 이 있는 칸에만 있다
3. 보스컷: 필요 전투력 두 줄, 결과만 있는 칸, "입장 N", "포스 -N", 표에 없는 보스, 결과의 색 클래스, `BossCutText` 의 문구가 모두 있음
4. 조회 시각이 한국 시각이다: `2026-12-24T15:30:00Z` 는 "12월 25일 00:30". 시각이 없거나 `9999-12-31T23:59:59Z` 이면 400
5. `stat` 이 없음(시각도 없음), `{}`, 방어율 무시가 빠짐: 200 이고 보스컷과 "해볼 만"이 없다. `{}` 만 `data-unreadable="stat"`
6. `scheduler` 가 `{}`, 없음, 풀리지 않음: 2장의 안내
7. 전체가 0 이면 결정석 글이 없고 `data-total="0"`
8. 이름·난이도·주기에 든 HTML 과 따옴표가 글자로 나온다. `조각에_스타일과_스크립트를_적지_않는다` 에도 더한다
9. 개요에 일정을 보내면 점검과 요약에 결정석이 든다. 고지에 "CC BY-NC-SA 3.0"이 있다
10. 항목 500개는 200, 501개는 413
11. `BossArt.cs` 를 글로 읽어 이름, 주소, 자리가 `faces.js` 와 같다. 앱이 보스를 더하면 여기서 깨진다

`scheduler.test.mjs`

12. `arrange`: 필터 일곱, 등록과 함께, 서버의 수가 둘 다 / 하나만 / 없을 때
13. `koreanDay`: UTC 14:59 와 15:00
14. `dueResponses`: 15분 안과 뒤, 자정을 넘김, 불러 본 지 15분 안(오늘 것이 있을 때, 없을 때, 탭을 열 때와 창으로 돌아올 때)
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

## 13. 확인한 것과 확인하지 못한 것

**돌려 본 것**

- 2장의 처리와 4장의 칸은 새 `main` 의 Core 에 붙여 빌드하고, 지어낸 응답으로 조각을 받아 보았다. 빌드 경고는 없었다.
- 5장과 `cutPng` 는 Node 로 돌렸다.
- 2절부터 7절까지와 9절은 만든 뒤 `SchedulerTests.cs`, `scheduler.test.mjs` 로 시험했다. 창 없는 Chrome 에서 `ScreenCaptures.cs` 와 같은 자료로 1200×800, 768, 360 을 보았고, 1200 에서 칸의 자리가 데스크톱 그림과 3px 안으로 맞았다.
- 가짜 넥슨을 두고 `character.js` 에 일정의 주소와 `stat-fetched-at` 만 임시로 넣어 써 보았다. 개요 뒤에 열면 일정 1건이고, 거르기는 호출 0건, 새로고침 뒤에 고른 것과 스크롤이 남으며, 스탯이 `{}` 로 오면 "해볼 만"에서 전체로 돌아가고, 문서에 스크롤이 생기지 않았다.
- 얼굴 받기, 메모리, 칸 높이, 320·360px 에서 가로로 넘치지 않는 것은 손으로 적은 같은 모양의 HTML 을 창 없는 Chrome(Mac)에 띄워 쟀다. 막대는 그때 `<progress>` 였다. "남은 보스" 버튼을 넣기 전이라 버튼 줄은 다시 본다.

**확인하지 못한 것**

- `character.js` 의 나머지(10장)와 창으로 돌아올 때 받는 것은 만들어 보지 않았다. `dueResponses` 는 시험만 했고 아직 아무도 부르지 않는다.
- 항목 500개는 그려지는지만 보았다. 512MiB 컨테이너에서 동시에 4건은 재지 않았다.
- 웹 조각을 실제 응답으로 그려 보지 않았다. 콘텐츠와 보스가 몇 개 오는지, 한 난이도를 끝냈을 때 다른 난이도도 완료로 오는지 모른다.
- Safari, Firefox, 휴대폰의 메모리와 시간. `DecompressionStream` 은 Safari 16.4, `popover` 는 17 부터로 알고 있다. 틀은 17.4 전의 Safari 에서도 돌게 `AbortSignal.any` 를 쓰지 않는다.
- 연결을 끊은 공지 그림을 다음에 캐시에서 쓰는지는 Chrome 에서만 보았다. 다른 브라우저는 다시 받을 수 있다.
- 체크한 상자의 모양은 데스크톱 그림에 없다. 테마대로 주황 바탕에 어두운 체크(`--on-maple`)로 짐작해 넣었다.
