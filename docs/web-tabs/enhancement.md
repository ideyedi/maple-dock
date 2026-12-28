# 웹 강화 통계

계정 전체의 스타포스, 큐브, 잠재능력 재설정 이력을 받아 기간별로 세어 보인다. 기준 화면은 `windows/MapleDock.App/Enhancement/EnhancementView.axaml`, 문구는 같은 폴더의 `EnhancementModel.cs`, 규칙은 `windows/MapleDock.Core` 의 `Models/EnhancementPage.cs`, `Sync/SnapshotLoader.cs`, `Storage/Enhancement.cs` 다.

만들었다. 아래에 적은 코드와 다르면 코드가 맞다.

만들면서 달라진 것:

- 하루치(세 건)를 `receiveEach` 로 함께 부르고, 다 온 뒤에 앞의 날로 간다([common.md](common.md) 9절). 그래서 멈출 때 버리는 것이 많아야 세 건이다. 한 종류가 풀리지 않아도 그날의 나머지는 받고 멈춘다.
- CSS 는 다른 탭처럼 펼쳐 적고 이름 앞에 `enhancement-` 를 붙였다. 17.2 전의 Safari 는 태그 이름으로 시작하는 중첩 규칙을 읽지 못한다. 제목과 요약의 줄은 심볼 탭의 `.tile-line` 을 쓴다.
- 받는 동안에는 누를 버튼이 없으므로 "위의 이력 받기를 누르면" 안내를 숨긴다. 끝나거나 멈추면 다시 보인다.
- 풀리지 않는 응답은 `nexon.js` 의 `unreadable()` 로 알린다.
- 첫 목록을 받지 못했을 때의 화면이 `list-failed` 로 나뉘어, 이 화면을 보고 있으면 그 까닭을 사이드바에 적는다.
- "가짜 넥슨을 둔 브라우저로 볼 것"은 `e2e.mjs` 가 본다. 90일을 끝까지 받는 것과 15초 제한은 빼고, 제한은 `nexon.test.mjs` 가 본다.
- 장비별 표를 더했다(2026-12-25). `enhancement-history.js` 의 `gearIn` 이 받아 둔 큐브와 재설정에서 센다. 새로 부르는 것은 없고 서버로 보내지도 않는다. 규칙과 까닭은 [design.md](../design.md) 의 "강화 이력"에 있다. 안내 글은 Core 의 `GearEnhancement.Note` 를 그대로 그린다.
- 소울 잠재능력 재설정을 더했다(2026-12-25). 고르는 칸을 켠 사람만 `history/soul-potential` 을 받고, 켠 것은 `choices.js` 에 둔다. 계획(`missing`)의 맨 뒤에 붙고 하루에 한 건이다. 이 주소의 CORS 와 실제 응답은 확인하지 못했다([next-features.md](../next-features.md) 의 "실제 응답으로 확인할 것").

2026-12-24 의 `main`(`4d781d4`)과 웹 틀(개요, 장비)을 보고 적었다. 아래 코드는 지어낸 응답으로 돌려 봤고, 어디까지 봤는지는 끝에 적었다. 추측은 추측이라고 적었다. 다른 탭과 함께 쓰는 것은 [common.md](common.md)에 있고 먼저 들어가 있다고 본다. 이 화면이 기대는 것은 15초 제한(2절), `.choices` 와 색 시험의 변수 이름(5절)이다. 앞에 폴더가 없는 파일은 `web/MapleDock.Web` 아래다.

- 캐릭터 탭이 아니라 사이드바 "도구"의 화면이다(데스크톱의 `MainModel.Pages`). `ocid` 를 쓰지 않는다
- 여는 것만으로는 넥슨을 부르지 않는다. `이력 받기` 를 눌러야 받는다
- 받은 것은 그 창의 메모리에만 둔다
- 서버 조각이 없다. 브라우저가 세어, 첫 화면에 감춰 둔 빈 표와 `<template>` 을 채운다. `Fragments.cs`, CSP, Core 참조는 바꾸지 않는다

## 먼저 알 것

**이력 API 도 브라우저에서 부를 수 있다.** 2026-12-24 에 `history/starforce`, `history/cube`, `history/potential` 로 키 없이 사전 요청(OPTIONS)과 GET 을 보내 봤다. 셋 다 캐릭터 API 와 같은 CORS 머리글을 주고 `x-nxopen-api-key` 를 허용한다. 실제 키로 이력을 받아 보지는 않았다.

사용자가 정할 것은 둘이다. 정하지 않아도 만들 수 있다.

- **받은 이력을 브라우저에 남길까.** 여기서는 남기지 않는 것으로 적었다. [history.md](history.md)에서 날짜별 기록을 IndexedDB 에 두기로 하면 이력도 같은 곳에 두기를 권한다. 90일이 하루 한도의 27%인데 새로고침 한 번에 사라진다. `received` 의 키가 `종류 날짜`, 값이 줄인 시도 목록이라 그대로 옮길 수 있다

## 부르는 API

`GET history/{starforce|cube|potential}?count=1000&date=YYYY-MM-DD`. 다음 장은 `date` 를 빼고 `?count=1000&cursor=…` 로 부른다. 날짜 범위로 부르는 방법은 없다(공개 문서에서 확인).

| 기간 | 처음 받을 때 | 보내는 데만 드는 시간 | 7일부터 넓혀 갈 때 |
|---|---|---|---|
| 7일 | 21건 | 4.6초 | |
| 30일 | 90건 | 20.5초 | 69건 더 |
| 90일 | 270건 | 61.9초 | 180건 더 |

- 차례는 최근 날부터 거꾸로, 하루 안에서는 스타포스, 큐브, 재설정이다. 앞의 응답이 온 뒤에 다음을 부른다. 데스크톱의 `EnhancementPlanAsync`, `LoadEnhancementsAsync` 와 같다
- 마지막 날은 `GameDate.LatestRecorded` 와 같다. 한국 시각 02:00 전이면 그저께, 뒤면 어제다. 오늘 것은 부르지 않는다
- 하루의 한 종류가 1,000건을 넘으면 장마다 한 건 는다. 그래서 문구가 "호출 N건 이상"이다
- 다음 장이 있는지는 `next_cursor` 로만 본다. 큐브와 재설정은 `count` 보다 적게 올 수 있다고 공개 문서에 적혀 있다
- `ouid` 는 부르지 않는다. 데스크톱은 저장한 이력을 계정별로 나누려고 부르지만, 웹은 키를 지우면 이력도 지운다. `history/soul-potential` 은 켠 사람만 하루에 한 건을 더 부른다
- 같은 키를 쓰는 데스크톱과 다른 탭이 하루 1,000건을 나눠 쓴다. 받는 동안 다른 탭을 열어도 간격은 `callNexon` 이 함께 지킨다

## 세는 규칙

데스크톱은 SQLite 의 SQL 로 세고 읽는 형식도 `internal` 이라 웹이 가져다 쓸 수 없다. 자바스크립트로 옮기고 `windows/MapleDock.Tests/EnhancementTests.cs` 와 같은 자료로 시험한다. 한쪽을 바꾸면 다른 쪽도 고친다.

| 규칙 | 기준 코드 |
|---|---|
| `count` 가 없으면 0건이 아니라 오류다. 목록이 아니거나 `id`, `date_create` 가 없어도 오류다. null 인 항목은 뺀다 | `EnhancementPage.Read`, `JsonReading` |
| 첫 장에 건수가 있는데 물어본 날의 것이 하나도 없으면 오류다. 다른 날이 섞여 오면 거기서 멈추고 물어본 날의 것만 센다 | `EnhancementPagesAsync` |
| 본 cursor 가 다시 오거나 50장을 넘으면 오류다 | 같음 |
| 같은 종류의 같은 `id` 는 한 번만, 뒤에 온 것으로 센다. 큐브와 재설정은 번호가 같아도 따로 센다 | 표의 기본 키와 `INSERT OR REPLACE` |
| 스타포스는 뒤의 별이 앞보다 많으면 성공, 결과 문구에 "파괴"가 있고 "방지"가 없으면 파괴다 | `StarforceTry`, `SUM(after > before)` |
| `upgrade_item` 이 있는 것(주문서, 특수 재화)은 스타포스 표, 캐릭터별, 날짜별에서 모두 빼고 횟수만 따로 적는다 | `scroll = ''` |
| 등급 상승은 앞뒤 옵션의 가장 높은 등급을 견준다. 결과 문구가 "실패"면 오른 것으로 보지 않는다(3회 재설정은 앞의 옵션이 같은 세 줄로 온다). 앞의 등급을 모르면 오른 것으로 보지 않는다 | `PotentialTry.Rose` |
| 장비별은 캐릭터, 장비 이름, 잠재능력의 종류로 묶는다. 시각이 가장 늦은 줄(같으면 응답에 먼저 적힌 줄)의 등급과 스택을 쓰고 스택이 0 이면 비운다. 장비 이름이 없으면 뺀다 | `GearEnhancementsAsync` |
| 종류는 `cube_type`, 없으면 `{potential_type} 재설정`, 둘 다 없으면 "알 수 없음" | `PotentialTry.Read` |
| 별은 높은 것부터, 종류와 캐릭터는 많은 것부터(같으면 이름) | `ORDER BY`, `EnhancementBreakdownAsync` |
| 캐릭터를 고르면 숫자 넷, 날짜별, 두 표가 그 캐릭터 것이고 "캐릭터별"은 계정 전체다 | `EnhancementBreakdownAsync` |
| 고르기 목록은 기간과 상관없이 받아 둔 모든 이력의 캐릭터다. 고른 캐릭터가 목록에서 없어지면 전체로 돌아간다 | `EnhancedCharactersAsync`, `LoadAsync` |

지금 목록에 없는 캐릭터도 이력에 이름이 있으면 그대로 나온다.

서버로 보내 세지 않는 까닭: 큐브 1,000건을 모든 필드를 채워 지어내면 1.4MB, 묶음 13,001개라 본문 상한(1MiB, 5,000개)을 넘는다(잰 값). 서버는 저장하지 않아 여러 장을 합치지도 못한다.

## 파일

새로 쓰는 것:

- `Components/EnhancementPage.razor`
- `wwwroot/enhancement-history.js`: 읽기와 세기. DOM 을 만지지 않는다
- `wwwroot/enhancement.js`: 받기와 채우기
- `web/MapleDock.Web.Tests/enhancement.test.mjs`

고치는 것:

| 파일 | 할 일 |
|---|---|
| `Components/Home.razor` | `#tools` 의 "도구" 아래, "키 지우기" 위에 버튼. `<main>` 안 `#character` 뒤에 `<EnhancementPage />` |
| `wwwroot/app.js` | 화면 하나 더하기, 키를 지울 때 비우기, `sync` |
| `wwwroot/picker.js` | `function update()` 를 내보낸다 |
| `wwwroot/nexon.js` | `isBackground`, `isTransient`([common.md](common.md) 9절). 성장이 먼저 넣었으면 그것을 쓴다 |
| `wwwroot/app.css` | 이 화면의 묶음, 도구 줄의 그림. `:root` 의 `--preset2: #4c96f0;` 와 `<progress>` 는 성장과 함께 쓴다([common.md](common.md) 9절) |
| `MapleDock.Web.csproj` | `DesktopAsset` 에 `Menu/enhancement.png`(`menu/enhancement.png`), `Empty/history.webp`(`empty/history.webp`. 성장과 함께 쓴다) |
| `web/MapleDock.Web.Tests/WebTests.cs` | 아래 "시험" |
| `web/MapleDock.Web.Tests/MapleDock.Web.Tests.csproj`, `.github/workflows/web.yml` 의 `paths` 두 곳 | 문구를 견줄 `Enhancement/EnhancementView.axaml` |
| [design.md](../design.md), [status.md](../status.md) | design.md 의 웹 절에서 "강화 통계"가 없다는 것과 "도구에는 키 지우기만 있다"를 아래 "데스크톱과 다른 점"으로 바꾼다. status.md 에는 가져다 쓰는 그림 둘과 옮겨 적은 규칙(위 표의 파일들, `EnhancementModel.cs` 의 문구)을 더한다 |

도구 줄의 버튼:

```razor
<button type="button" id="open-enhancement" class="row"><img src="@Assets["menu/enhancement.png"]" alt="" width="22" height="22" loading="lazy">강화 통계</button>
```

## `EnhancementPage.razor`

```razor
<section id="enhancement" aria-labelledby="enhancement-title" hidden>
    <header>
        <h2 id="enhancement-title" tabindex="-1">강화 통계</h2>
        <p class="muted">계정 전체의 스타포스, 큐브, 잠재능력 재설정</p>
    </header>
    <div class="scroll">
        <div class="controls">
            <div class="choices" role="group" aria-label="기간">
                <button type="button" class="choice" data-days="7" aria-pressed="true">7일</button>
                <button type="button" class="choice" data-days="30" aria-pressed="false">30일</button>
                <button type="button" class="choice" data-days="90" aria-pressed="false">90일</button>
            </div>
            <div class="select" data-part="character-box" hidden>
                <select data-part="character" aria-label="캐릭터"></select>
                <LineIcon Name="ChevronDownIcon" />
            </div>
            <div class="fetch">
                <div class="fetch" data-part="fetching" hidden>
                    <progress aria-label="이력 받기"></progress>
                    <span class="number" data-part="progress-text"></span>
                    <button type="button" data-part="stop">멈추기</button>
                </div>
                <span class="secondary number" data-part="status" role="status"></span>
                <button type="button" data-part="fetch">이력 받기</button>
            </div>
        </div>
        <p class="secondary" data-part="notice" role="alert"></p>
        <Guide Id="enhancement-missing" Title="받아 둔 강화 이력이 없습니다" Text="위의 이력 받기를 누르면 어제까지의 이력을 받아 옵니다." Image="@Assets["empty/history.webp"]" />
        <Guide Id="enhancement-none" Title="이 기간에는 강화하지 않았습니다" />
        @* 숫자와 줄은 enhancement.js 가 채운다. 줄의 모양은 template 에 있다. *@
        <div class="results" data-part="statistics" hidden>
            <dl class="panel tiles">
                <div data-tile="starforce"><dt class="secondary">스타포스 시도</dt><dd class="value number" data-text></dd><dd class="secondary number" data-text></dd></div>
                <div data-tile="destroyed"><dt class="secondary">파괴</dt><dd class="value number" data-text></dd><dd class="secondary number" data-text></dd></div>
                <div data-tile="potential"><dt class="secondary">큐브·재설정</dt><dd class="value number" data-text></dd><dd class="secondary number" data-text></dd></div>
                <div data-tile="days"><dt class="secondary">강화한 날</dt><dd class="value number" data-text></dd><dd class="secondary number" data-text></dd></div>
            </dl>
            <section class="panel" aria-labelledby="days-title">
                <div class="panel-head">
                    <h3 id="days-title">날짜별 횟수</h3>
                    <p class="legend secondary"><span>스타포스</span><span class="cube-part">큐브·재설정</span></p>
                </div>
                <ol class="days" data-rows="days"></ol>
                <p class="axis muted number"><span data-part="first-day"></span><span data-part="last-day"></span></p>
                <template data-row="days"><li><span class="visually-hidden" data-text></span><i class="cube-part"></i><i class="star-part"></i></li></template>
            </section>
            <div class="tables">
                <section class="panel">
                    <div class="panel-head">
                        <h3 id="starforce-title">스타포스</h3>
                        <p class="secondary number" data-part="starforce-summary"></p>
                    </div>
                    <table class="starforce-table" aria-labelledby="starforce-title">
                        <thead><tr><th scope="col">단계</th><th scope="col">시도</th><th scope="col">성공</th><th scope="col">성공률</th><th scope="col">파괴</th></tr></thead>
                        <tbody class="number" data-rows="starforce"></tbody>
                    </table>
                    <template data-row="starforce"><tr><th scope="row" data-text></th><td data-text></td><td data-text></td><td><span data-text></span><span class="rate-bar"><span></span></span></td><td data-text></td></tr></template>
                    <p class="scroll-notice secondary" data-part="scroll-notice"></p>
                </section>
                <section class="panel">
                    <div class="panel-head">
                        <h3 id="potential-title">큐브와 잠재능력 재설정</h3>
                        <p class="secondary number" data-part="potential-summary"></p>
                    </div>
                    <table class="potential-table" aria-labelledby="potential-title">
                        <thead><tr><th scope="col">종류</th><th scope="col">사용</th><th scope="col">등급 상승</th><th scope="col">상승률</th></tr></thead>
                        <tbody class="number" data-rows="potential"></tbody>
                    </table>
                    <template data-row="potential"><tr><th scope="row" data-text></th><td data-text></td><td data-text></td><td><span data-text></span><span class="rate-bar"><span></span></span></td></tr></template>
                </section>
            </div>
            <section class="panel" data-part="characters" hidden>
                <h3 id="owners-title">캐릭터별</h3>
                <table class="owner-table" aria-labelledby="owners-title">
                    <thead><tr><th scope="col">캐릭터</th><th scope="col">스타포스 시도</th><th scope="col">파괴</th><th scope="col">큐브·재설정</th></tr></thead>
                    <tbody class="number" data-rows="characters"></tbody>
                </table>
                <template data-row="characters"><tr><th scope="row" data-text></th><td data-text></td><td data-text></td><td data-text></td></tr></template>
            </section>
            <p class="muted">강화 이력에 남은 것만 셉니다. 보상이나 이벤트로 오른 별과 잠재능력 등급은 이력이 없어, 기록 탭의 장비 변화와 다를 수 있습니다.</p>
        </div>
    </div>
</section>
```

## `enhancement-history.js`

```js
// 강화 이력을 읽고 세는 규칙. 데스크톱의 EnhancementPage.cs, SnapshotLoader.EnhancementPagesAsync, Storage/Enhancement.cs 와 같다.
// 데스크톱은 SQLite 로 세어 그 코드를 함께 쓸 수 없다.

import { Failure } from "./nexon.js";

const KINDS = ["starforce", "cube", "potential"];
const GRADES = ["레어", "에픽", "유니크", "레전드리"];
/** 한 장이 1,000건이라 하루에 이만큼 쓸 수 없다. 넘으면 cursor 가 끝나지 않는 것이다. */
const MAX_PAGES = 50;
const HOUR = 3_600_000;

/** 지금 조회할 수 있는 가장 최근 날(한국 날짜)까지 count 일. 전날 기록은 다음 날 02:00 부터 나온다. */
export function recentDays(count, now = Date.now()) {
    const last = now + (9 - 2 - 24) * HOUR;
    return Array.from({ length: count }, (_, index) => new Date(last - (count - 1 - index) * 24 * HOUR).toISOString().slice(0, 10));
}

export const keyOf = (kind, day) => `${kind} ${day}`;

/** 아직 받지 않은 것. 최근 날부터, 하루 안에서는 스타포스, 큐브, 재설정 순서다. */
export const missing = (received, days) =>
    days.toReversed().flatMap(day => KINDS.map(kind => ({ kind, day }))).filter(({ kind, day }) => !received.has(keyOf(kind, day)));

/** 하루의 한 종류를 끝까지 받는다. call 은 주소를 받아 응답 글자를 돌려준다. */
export async function receiveDay(kind, day, call) {
    const tries = new Map();
    const seen = new Set();
    let cursor;
    do {
        // 다음 장은 cursor 로만 부른다.
        const query = new URLSearchParams({ count: 1000, ...(cursor ? { cursor } : { date: day }) });
        const page = readPage(kind, await call(`history/${kind}?${query}`));
        const ofDay = page.tries.filter(item => item.day === day);
        // 건수는 있는데 그날의 것이 하나도 없으면 날짜 형식이 예상과 다른 것이다. 0건으로 세면 안 된다.
        if (!cursor && page.count > 0 && ofDay.length === 0) throw unreadable();
        for (const item of ofDay) tries.set(item.id, item);
        // 다음 장이 앞의 날로 이어지는지 문서에 없어, 다른 날이 나오면 거기서 멈춘다.
        if (page.tries.length === 0 || ofDay.length < page.tries.length) break;
        cursor = page.cursor;
        if (cursor && (seen.has(cursor) || seen.size === MAX_PAGES - 1)) throw unreadable();
        seen.add(cursor);
    } while (cursor);
    return [...tries.values()];
}

function readPage(kind, text) {
    try {
        const page = JSON.parse(text);
        const read = kind === "starforce" ? starforceTry : potentialTry;
        return {
            // 이력이 없는 날도 건수는 0 으로 온다. 없으면 강화 이력이 아닌 응답이다.
            count: integer(page.count),
            cursor: page.next_cursor,
            tries: (page[`${kind}_history`] ?? []).filter(item => item !== null).map(read),
        };
    } catch {
        throw unreadable();
    }
}

const unreadable = () => new Failure("응답을 해석하지 못했습니다.");

/** 같은 뜻의 수가 숫자로도, 숫자 글자로도 온다. */
function integer(value) {
    const number = typeof value === "string" && value !== "" ? Number(value) : value;
    if (!Number.isInteger(number)) throw new TypeError();
    return number;
}

const common = item => ({ id: item.id.toString(), day: item.date_create.slice(0, 10), character: item.character_name ?? "" });

const starforceTry = item => {
    const before = integer(item.before_starforce_count || 0);
    return {
        ...common(item),
        star: before,
        isSuccess: integer(item.after_starforce_count || 0) > before,
        isDestroyed: /파괴/.test(item.item_upgrade_result) && !/방지/.test(item.item_upgrade_result),
        // 주문서나 특수 재화로 올린 것은 확률이 달라 보통 강화와 섞지 않는다.
        isScroll: Boolean(item.upgrade_item),
    };
};

const potentialTry = item => ({
    ...common(item),
    source: item.cube_type || (item.potential_type ? `${item.potential_type} 재설정` : "알 수 없음"),
    // 3회 재설정은 앞의 옵션이 같은 세 줄로 와서, 등급만 견주면 한 번 오른 것을 여러 번으로 셀 수 있다.
    // 오르지 않은 줄의 결과는 "실패"다(실제 응답). 다른 문구는 확인하지 못해 앞뒤 옵션의 등급을 견준다.
    isGradeUp: item.item_upgrade_result !== "실패"
        && (rose(item.before_potential_option, item.after_potential_option)
            || rose(item.before_additional_potential_option, item.after_additional_potential_option)),
});

const rose = (before, after) => rank(before) > 0 && rank(after) > rank(before);
/** 가장 높은 등급의 순서. 등급이 없으면 0. */
const rank = options => Math.max(0, ...(options ?? []).map(option => GRADES.indexOf(option?.grade) + 1));

/** 받아 둔 이력에 나오는 캐릭터. 기간과 상관없다. */
export const namesIn = received => [...new Set([...received.values()].flat().map(item => item.character))].sort(inOrder);

/** character 가 없으면 계정 전체. 캐릭터별 횟수(characters)는 캐릭터를 골라도 계정 전체다. */
export function count(received, days, character) {
    const stars = new Map(), sources = new Map(), characters = new Map(), perDay = new Map();
    let scrollTries = 0;
    for (const day of days) {
        for (const kind of KINDS) {
            for (const item of received.get(keyOf(kind, day)) ?? []) {
                const isStarforce = kind === "starforce";
                const isChosen = character === undefined || item.character === character;
                if (item.isScroll) {
                    if (isChosen) scrollTries++;
                    continue;
                }
                const owner = entry(characters, item.character, { name: item.character, starforce: 0, destroyed: 0, potential: 0 });
                owner[isStarforce ? "starforce" : "potential"]++;
                if (item.isDestroyed) owner.destroyed++;
                if (!isChosen) continue;

                entry(perDay, day, { starforce: 0, potential: 0 })[isStarforce ? "starforce" : "potential"]++;
                const row = isStarforce
                    ? entry(stars, item.star, { star: item.star, tries: 0, successes: 0, destroyed: 0 })
                    : entry(sources, item.source, { source: item.source, tries: 0, successes: 0 });
                row.tries++;
                if (item.isSuccess || item.isGradeUp) row.successes++;
                if (item.isDestroyed) row.destroyed++;
            }
        }
    }
    const total = item => item.starforce + item.potential;
    return {
        stars: [...stars.values()].sort((a, b) => b.star - a.star),
        sources: [...sources.values()].sort((a, b) => b.tries - a.tries || inOrder(a.source, b.source)),
        characters: [...characters.values()].sort((a, b) => total(b) - total(a) || inOrder(a.name, b.name)),
        perDay,
        scrollTries,
    };
}

function entry(map, key, first) {
    if (!map.has(key)) map.set(key, first);
    return map.get(key);
}

const inOrder = (a, b) => a < b ? -1 : a > b ? 1 : 0;

/** 12.3%. 정수로 셈해 반올림이 데스크톱과 어긋나지 않게 한다. */
export const percent = (part, total) => `${(Math.round(part * 1000 / Math.max(total, 1)) / 10).toFixed(1)}%`;

/** 2026-12-07 은 26.12.7 */
export const shortDay = day => day.slice(2).split("-").map(Number).join(".");
```

## `enhancement.js`

막대의 길이는 `style` 속성 대신 CSSOM 으로 넣는다. `banner.js` 와 같은 방법이고 지금의 CSP 로 된다(확인).

```js
import { count, keyOf, missing, namesIn, percent, receiveDay, recentDays, shortDay } from "./enhancement-history.js";
import { callNexon, messageOf } from "./nexon.js";

const RATE_WIDTH = 56;
const BAR_HEIGHT = 56;

const screen = document.getElementById("enhancement");
const part = name => screen.querySelector(`[data-part=${name}]`);
const periods = [...screen.querySelectorAll("[data-days]")];
const picker = part("character");
const fetchButton = part("fetch");
const stopButton = part("stop");
const progress = screen.querySelector("progress");

/** 받은 하루하루의 시도. 이 창에만 두고, 새로고침하거나 키를 지우면 사라진다. */
let received = new Map();
let period = 7;
let character;
let notice = "";
/** 받는 중이면 멈추는 데 쓰는 것. */
let fetching;
let onRejectedKey;

export function open(handlers) {
    ({ onRejectedKey } = handlers);
    update();
    screen.querySelector("h2").focus({ preventScroll: true });
}

/** 키를 지웠다. 다음 키는 다른 계정일 수 있다. */
export function clear() {
    fetching?.abort();
    fetching = undefined;
    received = new Map();
    character = undefined;
    notice = "";
    for (const list of screen.querySelectorAll("[data-rows]")) list.replaceChildren();
    update();
}

/** 다른 화면으로 옮겨 가도 이어서 받는다. */
async function receive() {
    const mine = fetching = new AbortController();
    const into = received;
    const plan = missing(into, recentDays(period));
    notice = "";
    progress.max = plan.length;
    showProgress(0);
    update();
    try {
        for (const [index, { kind, day }] of plan.entries()) {
            into.set(keyOf(kind, day), await receiveDay(kind, day, path => callNexon(path, mine.signal, { isBackground: true })));
            showProgress(index + 1);
        }
    } catch (error) {
        if (fetching !== mine) return;
        if (error.isKeyRejected) {
            onRejectedKey(error.message);
            return;
        }
        notice = mine.signal.aborted ? "멈췄습니다. 다시 누르면 남은 날부터 이어집니다." : `${messageOf(error)} 받은 날까지는 남아 있습니다.`;
    }
    // 그사이 키를 지웠다.
    if (fetching !== mine) return;
    fetching = undefined;
    update();
}

function showProgress(finished) {
    progress.value = finished;
    part("progress-text").textContent = `${finished} / ${progress.max}건`;
}

function update() {
    const days = recentDays(period);
    const left = missing(received, days).length;
    const names = namesIn(received);
    if (!names.includes(character)) character = undefined;
    const stats = count(received, days, character);

    for (const button of periods) button.ariaPressed = Number(button.dataset.days) === period;
    picker.replaceChildren(new Option("모든 캐릭터"), ...names.map(name => new Option(name, name, false, name === character)));
    part("character-box").hidden = names.length < 2;
    updateFetch(left);
    part("notice").textContent = notice;

    const isEmpty = stats.stars.length + stats.sources.length + stats.scrollTries === 0;
    screen.querySelector("#enhancement-none").hidden = !(isEmpty && left === 0);
    screen.querySelector("#enhancement-missing").hidden = !(isEmpty && left > 0);
    part("statistics").hidden = isEmpty;
    if (!isEmpty) showStatistics(stats, days);
}

function updateFetch(left) {
    const hadFocus = [fetchButton, stopButton].includes(document.activeElement);
    part("fetching").hidden = !fetching;
    fetchButton.hidden = Boolean(fetching) || left === 0;
    part("status").textContent = fetching ? "" : left === 0 ? "이 기간의 이력이 모두 있습니다." : `호출 ${left}건 이상`;
    // 누른 버튼이 사라지면 초점을 잃는다.
    if (hadFocus) (fetching ? stopButton : fetchButton.hidden ? periods.find(button => button.ariaPressed === "true") : fetchButton).focus();
}

function showStatistics({ stars, sources, characters, perDay, scrollTries }, days) {
    const sum = (rows, name) => rows.reduce((total, row) => total + row[name], 0);
    const grouped = number => number.toLocaleString("en-US");
    const [tries, successes, destroyed] = ["tries", "successes", "destroyed"].map(name => sum(stars, name));
    const [cubes, gradeUps] = ["tries", "successes"].map(name => sum(sources, name));
    const tiles = {
        starforce: [tries, tries > 0 ? `성공 ${grouped(successes)}회 · ${percent(successes, tries)}` : "-"],
        destroyed: [destroyed, tries > 0 ? `시도의 ${percent(destroyed, tries)}` : "-"],
        potential: [cubes, cubes > 0 ? `등급 상승 ${grouped(gradeUps)}회 · ${percent(gradeUps, cubes)}` : "-"],
        days: [perDay.size, `${period}일 중`],
    };
    for (const [name, [value, caption]] of Object.entries(tiles)) write(screen.querySelector(`[data-tile=${name}]`), [grouped(value), caption]);

    const most = Math.max(1, ...[...perDay.values()].map(day => day.starforce + day.potential));
    fill("days", days, (bar, day) => {
        const { starforce, potential } = perDay.get(day) ?? { starforce: 0, potential: 0 };
        const isBusy = starforce + potential > 0;
        const tip = `${shortDay(day)} · ${isBusy ? `스타포스 ${grouped(starforce)}회 · 큐브·재설정 ${grouped(potential)}회` : "강화 없음"}`;
        bar.title = tip;
        // 화면 읽기에는 강화한 날만 들려준다.
        if (isBusy) write(bar, [tip]);
        else bar.ariaHidden = "true";
        bar.querySelector(".cube-part").style.height = `${BAR_HEIGHT * potential / most}px`;
        bar.querySelector(".star-part").style.height = `${BAR_HEIGHT * starforce / most}px`;
    });
    part("first-day").textContent = shortDay(days[0]);
    part("last-day").textContent = shortDay(days.at(-1));

    part("starforce-summary").textContent = `${tries}회 시도, 파괴 ${destroyed}회`;
    fill("starforce", stars, (row, { star, tries, successes, destroyed }) => {
        write(row, [`${star} → ${star + 1}성`, tries, successes, percent(successes, tries), destroyed]);
        showRate(row, successes, tries);
        dimZero(row.lastElementChild, destroyed);
    });
    part("scroll-notice").textContent = scrollTries > 0 ? `주문서나 특수 재화를 쓴 ${scrollTries}회는 표에서 뺐습니다.` : "";

    part("potential-summary").textContent = `${cubes}회`;
    fill("potential", sources, (row, { source, tries, successes }) => {
        write(row, [source, tries, successes, percent(successes, tries)]);
        showRate(row, successes, tries);
    });

    part("characters").hidden = characters.length < 2;
    fill("characters", characters, (row, { name, starforce, destroyed, potential }) => {
        write(row, [name, starforce, destroyed, potential]);
        row.firstElementChild.title = name;
        dimZero(row.children[2], destroyed);
    });
}

/** 서버가 그려 둔 줄을 베껴 채운다. */
function fill(name, items, show) {
    const list = screen.querySelector(`[data-rows=${name}]`);
    const sample = screen.querySelector(`[data-row=${name}]`).content.firstElementChild;
    list.replaceChildren(...items.map(item => {
        const row = sample.cloneNode(true);
        show(row, item);
        return row;
    }));
}

const write = (box, texts) => box.querySelectorAll("[data-text]").forEach((slot, index) => slot.textContent = texts[index]);
const showRate = (row, part, total) => row.querySelector(".rate-bar span").style.width = `${RATE_WIDTH * part / total}px`;
const dimZero = (cell, number) => cell.classList.toggle("secondary", number === 0);

screen.addEventListener("click", ({ target }) => {
    if (target === fetchButton) receive();
    else if (target === stopButton) fetching?.abort();
    else if (target.dataset.days) {
        period = Number(target.dataset.days);
        notice = "";
        update();
    }
});
picker.addEventListener("change", () => {
    character = picker.selectedIndex === 0 ? undefined : picker.value;
    notice = "";
    update();
});
```

## `nexon.js`

지금의 `callNexon` 은 호출량 초과만 한 번 다시 부른다. 그 동작은 그대로 두고 뒤에서 하는 호출의 규칙을 더한다. 이렇게 고친 파일로 지금의 `nexon.test.mjs` 가 모두 통과한다(확인).

```js
/** 뒤에서 많이 부르는 호출이 잠깐의 오류 한 번에 멈추지 않게, 기다렸다 다시 부르는 시간. */
const RETRY_WAITS = [2000, 10_000];

/**
 * 호출량 초과로 거절됐을 때만 한 번 다시 부른다. 하루 한도면 또 거절돼 그대로 알린다.
 * 뒤에서 하는 호출(isBackground)은 잠깐의 오류에도 기다렸다 두 번까지 다시 부른다. 데스크톱의 OpenApiClient 와 같은 규칙이다.
 */
export async function callNexon(path, signal, { isBackground = false } = {}) {
    // 앞에서 하는 호출은 callOnce 가 다음 차례를 미뤄 두었으므로 여기서 더 기다리지 않는다.
    for (const wait of isBackground ? RETRY_WAITS : [0]) {
        try {
            return await callOnce(path, signal);
        } catch (error) {
            // 취소된 호출도 네트워크 오류로 올 수 있다.
            if (signal.aborted || !(isBackground ? error.isTransient : error.isOverLimit)) throw error;
        }
        if (wait > 0) await pause(wait, signal);
    }
    return callOnce(path, signal);
}

async function pause(milliseconds, signal) {
    await new Promise(resolve => {
        setTimeout(resolve, milliseconds);
        signal.addEventListener("abort", resolve, { once: true });
    });
    signal.throwIfAborted();
}
```

`Failure` 에 `isTransient`(없으면 `false`)를 더하고 `callOnce` 의 두 곳에서 켠다. 네트워크 오류는 `isTransient: true`, 나머지는 이렇다.

```js
// 점검처럼 까닭을 아는 오류는 조금 기다려 풀리지 않는다.
const isTransient = isOverLimit || (response.status >= 500 && !NEXON_ERRORS[code]);
```

성장이 하루 횟수를 넣으면([history.md](history.md)) 이 화면도 970건에서 함께 멈춘다. 데스크톱의 문구는 "새로고침에 쓸 몫을 남기고 오늘의 호출을 다 썼습니다. 내일 남은 날부터 이어서 받을 수 있습니다."이고 뒤에 " 받은 날까지는 남아 있습니다."를 붙이지 않는다. 이력을 브라우저에 남기지 않으면 뒷문장은 맞지 않으므로 뺀다.

## `app.js`

만들 때의 것이다. 지금은 `enhancement.js` 를 처음 열 때 `import()` 로 받는다.

```js
import * as enhancement from "./enhancement.js";
// screens 에 "enhancement" 를 더한다.

const isAtEnhancement = () => document.body.dataset.screen === "enhancement";

// show(id) 의 끝
if (isAtEnhancement()) element("open-enhancement").setAttribute("aria-current", "true");
else element("open-enhancement").removeAttribute("aria-current");

element("open-enhancement").addEventListener("click", () => {
    show("enhancement");
    // 월드 줄의 선택 표시를 지운다.
    picker.update();
    enhancement.open({ onRejectedKey: forgetKey });
});

// forgetKey() 에서 picker.clear() 다음
enhancement.clear();
```

`sync` 는 이 화면을 보고 있으면 다른 화면으로 옮기지 않는다. 목록을 받지 못했거나 캐릭터가 없는 계정에서도 도구 줄은 보이므로 이 화면은 쓸 수 있다.

```js
if (isFirst && !isAtEnhancement()) show("loading");

if (picker.isEmpty()) {
    character.close();
    if (!isAtEnhancement()) show("no-characters");
} else if (isFirst && !isAtEnhancement()) {
    // 즐겨찾기를 열거나 고르기를 연다. 지금과 같다.
}

// catch
if (isFirst && !isAtEnhancement()) show(error.isOffline ? "offline" : "no-characters");
```

## CSS

`app.css` 의 `#enhancement` 묶음이다. id 가 앞에 붙어 다른 규칙을 이기므로 700px 의 것도 묶음 안에 두었다.

**밖의 전역 이름은 묶음 안으로 들어온다.** 처음에 장비 탭의 `.statistics`, `.starforce` 와 같은 이름을 썼더니 카드마다 선이 생기고 강화하지 않은 날에도 막대가 섰다. 그래서 `results`, `star-part`, `cube-part` 로 적었다. 심볼 탭의 `.tiles` 도 전역이다. 겹치는 속성은 여기 것이 이기지만 합친 뒤 그림으로 다시 본다.

```css
/* 강화 통계. 다른 화면과 이름이 겹치지 않게 안에 넣어 적는다. */
#enhancement {
    display: flex;
    flex-direction: column;
    container-type: inline-size;

    > header { flex: none; display: flex; flex-wrap: wrap; align-items: center; gap: 4px 12px; padding: 16px 16px 0; }
    > header h2 { font-size: 22px; }
    .scroll { display: grid; align-content: start; grid-template-columns: minmax(0, 1fr); gap: 12px; margin-top: 0; padding: 16px; }
    .guide { margin: 24px auto; }
    [data-part]:empty:not([role=status]) { display: none; }

    .controls, .fetch { display: flex; flex-wrap: wrap; align-items: center; gap: 8px 12px; }
    .fetch { column-gap: 10px; }
    .select { position: relative; min-width: 0; }
    select { appearance: none; min-width: 140px; max-width: min(100%, 240px); height: 32px; padding: 0 32px 0 10px; border: 1px solid var(--line); border-radius: 8px; background: var(--raised); color: inherit; font: inherit; text-overflow: ellipsis; }
    .select .line-icon { position: absolute; top: 8px; right: 8px; color: var(--secondary); pointer-events: none; }

    .results, .tables { display: grid; grid-template-columns: minmax(0, 1fr); align-items: start; gap: 12px; }
    .tiles { display: flex; flex-wrap: wrap; gap: 14px 32px; }
    .tiles > div { display: grid; gap: 2px; min-width: 150px; font-size: 12px; }
    .value { font-size: 24px; font-weight: 600; }

    .panel-head { display: flex; align-items: baseline; justify-content: space-between; gap: 14px; }
    .legend { display: flex; gap: 14px; font-size: 12px; }
    .legend span::before { content: ""; display: inline-block; width: 8px; height: 8px; margin-right: 6px; border-radius: 2px; background: var(--maple); }
    .legend .cube-part::before, .days .cube-part { background: var(--preset2); }
    .days { display: grid; grid-auto-flow: column; grid-auto-columns: minmax(0, 1fr); box-sizing: content-box; height: 56px; margin-top: 10px; padding-bottom: 5px; border-bottom: 1px solid var(--line); }
    .days li { display: flex; flex-direction: column; justify-content: end; }
    .days .star-part { background: var(--maple); }
    /* 칸이 아주 좁으면(휴대폰의 90일) 사이를 줄여 막대를 남긴다. */
    .days i { width: calc(100% - 2 * min(1px, 15%)); max-width: 28px; margin: 0 auto; }
    .axis { display: flex; justify-content: space-between; margin-top: 14px; }

    table { width: 100%; margin-top: 14px; border-spacing: 0; table-layout: fixed; }
    th, td { padding: 0 0 8px; font-weight: 400; vertical-align: baseline; }
    th { text-align: left; word-break: keep-all; }
    :is(th, td):not(:first-child) { padding-left: 8px; text-align: right; }
    thead th { padding-bottom: 14px; border-bottom: 1px solid var(--line); color: var(--secondary); font-size: 12px; }
    tbody tr:first-child > * { padding-top: 14px; }
    tbody tr:last-child > * { padding-bottom: 0; }
    /* 데스크톱의 칸 폭에 칸 사이 8 을 더한 값이다. */
    .starforce-table th:nth-child(n + 2) { width: 52px; }
    .starforce-table th:nth-child(4) { width: 68px; }
    .potential-table th:nth-child(2) { width: 68px; }
    .potential-table th:nth-child(3) { width: 80px; }
    .potential-table th:nth-child(4) { width: 76px; }
    .owner-table th:nth-child(2) { width: 86px; }
    .owner-table th:nth-child(3) { width: 48px; }
    .owner-table th:nth-child(4) { width: 74px; }
    .owner-table tbody th { overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
    .rate-bar, .rate-bar span { display: block; height: 3px; border-radius: 1.5px; }
    .rate-bar { width: 56px; margin: 3px 0 0 auto; background: var(--line); }
    .rate-bar span { background: var(--maple); }
    .scroll-notice { margin-top: 14px; font-size: 12px; }

    @container (min-width: 820px) {
        .tables { grid-template-columns: repeat(2, minmax(0, 1fr)); }
    }
    @media (max-width: 700px) {
        .tiles { column-gap: 16px; }
        .tiles > div { min-width: calc(50% - 8px); }
        /* 이보다 작으면 iOS 가 누를 때 화면을 확대한다. */
        select { font-size: 16px; }
    }
}
```

묶음 밖에 적는 것:

```css
/* 도구 줄의 그림(22)이 자물쇠(16)와 가운데를 맞춘다. */
#tools .row img { margin: 0 -3px; }

/* 받는 중의 진행. 성장 탭과 함께 쓴다. */
progress { appearance: none; width: 160px; height: 8px; border: 0; border-radius: 4px; background: var(--line); overflow: hidden; }
progress::-webkit-progress-bar { background: transparent; }
progress::-webkit-progress-value { background: var(--maple); }
progress::-moz-progress-bar { background: var(--maple); }
```

axaml 만 봐서는 알기 어려운 것:

- 막대와 아래 선 사이는 5 다(데스크톱 그림에서 잰 값). 큐브를 스타포스 위에 쌓고, 가장 많은 날의 합이 56 이다
- 표 둘은 이 화면의 폭(사이드바를 뺀 것)이 820 이상일 때 나란히 놓인다(`EnhancementView.axaml.cs`)
- 숫자 넷과 막대의 설명에는 세 자리마다 쉼표가 있고, 표와 표의 요약에는 없다

## 상태와 조작

| 조작 | 바뀌는 것 | 넥슨 호출 |
|---|---|---|
| 화면 열기 | 받아 둔 것을 다시 센다. 날이 바뀌었으면 새 날이 "호출 N건 이상"에 더해진다. 제목에 초점 | 0 |
| 창으로 돌아오기 | 받을 수 있는 마지막 날이 바뀌었을 때만(02:00) 다시 센다. 멈추거나 실패한 안내는 거두고, 펼친 장비와 초점은 지킨다. 받는 중이면 끝난 뒤에 센다 | 0 |
| 7일, 30일, 90일 | 바로 다시 센다. 받는 중에도 되고, 받던 것은 그대로 이어진다 | 0 |
| 캐릭터 고르기 | 바로 다시 센다. 둘 이상일 때만 보인다 | 0 |
| 이력 받기 | 고른 기간에서 없는 것만 받는다. 막대, `4 / 21건`, `멈추기` 로 바뀐다. 숫자는 끝나거나 멈춘 뒤에 바뀐다(데스크톱과 같다) | 없는 것마다 1건 이상 |
| 멈추기 | 바로 멈추고 받은 데까지 센다. 다시 누르면 남은 것부터 받는다 | 0 |
| 다른 화면으로 | 이어서 받는다 | |
| 키 지우기, 거절된 키 | 받는 중이면 멈추고 이력을 비운다. 늦게 온 응답은 버린다. 거절되면 까닭과 함께 키 화면으로 간다 | 0 |

한 종류의 장을 모두 받아야 그날 것으로 친다. 중간에 끊긴 종류는 버리고 다음에 처음부터 받는다.

오류는 한 건이라도 나면 전체를 멈춘다. 네트워크 오류, 호출량 초과, 까닭을 모르는 5xx 는 2초, 10초 뒤 두 번 더 부른 다음에 멈춘다.

## 비었을 때와 실패했을 때

| 경우 | 보이는 것 |
|---|---|
| 받은 것이 없음 | 책 그림과 "받아 둔 강화 이력이 없습니다", 윗줄에 "호출 21건 이상"과 `이력 받기` |
| 다 받았는데 강화가 없음 | "이 기간에는 강화하지 않았습니다", 윗줄에 "이 기간의 이력이 모두 있습니다." |
| 받은 데에는 강화가 없는데 남은 날이 있음 | "받은 N일에는 강화하지 않았습니다" |
| 받지 않은 날이 있음 | "강화한 날"의 설명이 "90일 중 30일 받음", 막대 바닥에 회색 띠, 범례에 "받지 않은 날 N일". 다 받았으면 "90일 중" |
| 받다가 멈춤 | 받은 데까지 센 화면과 "멈췄습니다. 다시 누르면 남은 날부터 이어집니다." |
| 받다가 실패 | 받은 데까지 센 화면과 "{오류 문구} 받은 날까지는 남아 있습니다." 뒷문장은 고른 기간에 받은 날이 하루라도 있을 때만 붙인다. 전체 화면 안내로 바꾸지 않는다 |
| 주문서로 올린 것뿐 | 숫자 넷과 빈 표, "주문서나 특수 재화를 쓴 N회는 표에서 뺐습니다." |
| 스타포스나 큐브 한쪽만 없음 | 그 칸의 설명은 `-`, 표는 머리만 |

## 360px

가로로 밀리는 것은 없었다(확인).

- 윗줄은 기간, 고르기, 상태 차례로 줄을 바꾼다
- 숫자 넷은 두 칸씩 두 줄이다. 데스크톱의 최소 폭 150 으로는 한 줄에 하나만 들어간다
- 표의 칸 폭은 데스크톱 그대로 들어간다. 큐브 이름은 낱말에서 줄을 바꾸고 캐릭터 이름은 말줄임한다
- 90일의 막대는 칸이 3.3 이라 사이를 15%로 줄여 2.3 을 남긴다
- 도구 줄은 페이지 맨 아래에 있다. 불편하면 도구 줄 전체를 옮기고, 이 화면만 따로 길을 만들지 않는다

## 접근성

- 기간은 `role="group"` 과 `aria-pressed`, 고르기는 `<select>`, 진행은 이름이 있는 `<progress>` 다. 세 표는 `scope` 를 달고 제목으로 이름을 준다
- 날짜별 막대는 목록이고 강화한 날만 "26.12.23 · 스타포스 16회 · 큐브·재설정 0회"로 읽힌다. 마우스로는 `title` 로 빈 날도 보인다
- 멈춤과 실패는 `role="alert"`, 남은 건수와 끝남은 `role="status"` 다. 진행 수는 한 건마다 바뀌므로 읽는 영역에 넣지 않는다. `role="status"` 인 곳은 비어도 감추지 않는다. 감췄다가 보이면 읽지 않는 프로그램이 있을 수 있다(추측)
- `이력 받기` 를 누르면 초점이 `멈추기` 로, 끝나면 `이력 받기` 나 고른 기간으로 간다. 그사이 다른 곳을 눌렀으면 옮기지 않는다

## 시험

`enhancement.test.mjs`. 돌려 본 그대로다.

```js
// 강화 이력을 세는 규칙. 자료와 기대값은 데스크톱의 EnhancementTests.cs 와 같다. 한쪽을 바꾸면 다른 쪽도 고친다.
import assert from "node:assert/strict";
import { test } from "node:test";
import { count, keyOf, missing, namesIn, percent, receiveDay, recentDays, shortDay } from "../MapleDock.Web/wwwroot/enhancement-history.js";

const DAY = "2026-12-21";

const star = (id, before, after, { result = "성공", date = DAY, scroll = "", character = "가" } = {}) => ({
    id, item_upgrade_result: result, before_starforce_count: before, after_starforce_count: after,
    upgrade_item: scroll, character_name: character, date_create: `${date}T17:28:31.000+09:00`,
});
const cube = (id, name, before, after) => ({
    id, cube_type: name, character_name: "나", date_create: `${DAY}T01:00:00.000+09:00`,
    before_potential_option: [{ value: "a", grade: before }], after_potential_option: [{ value: "b", grade: after }],
});
const page = (kind, items, next = null) => JSON.stringify({ count: items.length, next_cursor: next, [`${kind}_history`]: items });
const cursorOf = path => new URLSearchParams(path.split("?")[1]).get("cursor");
const stepOf = path => Number(cursorOf(path)?.slice(1) ?? 0);

/** 하루를 모두 받는다. reply 는 종류와 cursor 로 응답을 만든다. */
async function load(reply) {
    const received = new Map(), calls = [];
    for (const { kind, day } of missing(received, [DAY])) {
        received.set(keyOf(kind, day), await receiveDay(kind, day, async path => {
            calls.push(path);
            return reply(kind, cursorOf(path));
        }));
    }
    return { received, calls };
}

test("단계와 종류별로 세고 받은 것은 계획에서 빠진다", async () => {
    const { received, calls } = await load(kind => page(kind, {
        starforce: [star("1", 17, 18), star("2", 17, 17, { result: "실패" }), star("3", 18, 12, { result: "파괴" }), star("4", 0, 17, { scroll: "17성 강화권" })],
        cube: [cube("5", "블랙 큐브", "유니크", "레전드리"), cube("6", "블랙 큐브", "유니크", "유니크")],
        potential: [],
    }[kind]));
    const all = count(received, [DAY]);
    assert.deepEqual(all.stars, [{ star: 18, tries: 1, successes: 0, destroyed: 1 }, { star: 17, tries: 2, successes: 1, destroyed: 0 }]);
    assert.equal(all.scrollTries, 1);
    assert.deepEqual(all.sources, [{ source: "블랙 큐브", tries: 2, successes: 1 }]);
    assert.deepEqual([...all.perDay], [[DAY, { starforce: 3, potential: 2 }]]);
    assert.deepEqual(namesIn(received), ["가", "나"]);

    // 캐릭터를 골라도 캐릭터별 표는 계정 전체다.
    const one = count(received, [DAY], "나");
    assert.deepEqual(one.stars, []);
    assert.equal(one.scrollTries, 0);
    assert.deepEqual(one.characters, [{ name: "가", starforce: 3, destroyed: 1, potential: 0 }, { name: "나", starforce: 0, destroyed: 0, potential: 2 }]);
    assert.deepEqual([...one.perDay], [[DAY, { starforce: 0, potential: 2 }]]);

    assert.equal(calls.length, 3);
    assert.equal(missing(received, [DAY]).length, 0);
});

for (const crossesDays of [false, true]) {
    test(`다음 장까지 받고 다른 날은 세지 않는다(앞의 날로 이어짐: ${crossesDays})`, async () => {
        const { received, calls } = await load((kind, cursor) => {
            if (kind !== "starforce") return page(kind, []);
            if (!cursor) return page(kind, [star("1", 10, 11)], "c1");
            return crossesDays ? page(kind, [star("2", 10, 11), star("3", 10, 11, { date: "2026-12-20" })], "c2") : page(kind, [star("2", 10, 11)]);
        });
        assert.deepEqual(calls.slice(0, 2), ["history/starforce?count=1000&date=2026-12-21", "history/starforce?count=1000&cursor=c1"]);
        assert.equal(calls.length, 4);
        assert.equal(count(received, ["2026-12-20", DAY]).stars[0].tries, 2);
    });
}

test("큐브와 재설정의 번호가 같아도 따로 센다", async () => {
    const { received } = await load(kind => page(kind, kind === "starforce" ? [] : [cube("1", kind, "에픽", "에픽")]));
    assert.deepEqual(count(received, [DAY]).sources.map(row => row.source), ["cube", "potential"]);
});

test("재설정은 잠재능력의 종류로 이름을 짓는다", async () => {
    const { cube_type, ...reset } = cube("1", "", "에픽", "에픽");
    const [named, unknown] = await receiveDay("potential", DAY, async () => page("potential", [{ ...reset, potential_type: "잠재능력" }, { ...reset, id: "2" }]));
    assert.deepEqual([named.source, unknown.source], ["잠재능력 재설정", "알 수 없음"]);
});

test("읽을 수 없는 응답은 0건으로 세지 않는다", async () => {
    for (const body of [
        "{}", '{"count":null}', '{"message":"점검"}', "[]", "null", "x",
        '{"count":0,"starforce_history":{}}', '{"count":1,"starforce_history":[{}]}',
        // 물어본 날의 것이 하나도 없다.
        page("starforce", [star("1", 1, 2, { date: "2026-12-20" })]),
    ]) await assert.rejects(receiveDay("starforce", DAY, async () => body), { message: "응답을 해석하지 못했습니다." }, body);
});

for (const [period, calls] of [[1, 2], [3, 4], [1000, 50]]) {
    test(`cursor 가 끝나지 않으면 ${calls}건에서 멈춘다`, async () => {
        let called = 0;
        await assert.rejects(receiveDay("starforce", DAY, async path => {
            called++;
            return page("starforce", [star(`${stepOf(path)}`, 10, 11)], `c${stepOf(path) % period + 1}`);
        }));
        assert.equal(called, calls);
    });
}

test("장수가 많아도 끝나면 모두 센다", async () => {
    const tries = await receiveDay("starforce", DAY, async path =>
        page("starforce", [star(`${stepOf(path)}`, 10, 11)], stepOf(path) < 48 ? `c${stepOf(path) + 1}` : null));
    assert.equal(tries.length, 49);
});

test("전날 이력은 02:00 부터 부르고, 최근 날의 스타포스부터 받는다", () => {
    const at = (time, days = 1) => recentDays(days, Date.parse(`${time}+09:00`));
    assert.deepEqual(at("2026-12-24T01:59:59"), ["2026-12-22"]);
    assert.deepEqual(at("2026-12-24T02:00:00"), ["2026-12-23"]);
    assert.deepEqual(at("2027-01-01T12:00:00", 3), ["2026-12-29", "2026-12-30", "2026-12-31"]);
    const plan = missing(new Map(), at("2026-12-24T12:00:00", 7));
    assert.equal(plan.length, 21);
    assert.deepEqual(plan.slice(0, 3), ["starforce", "cube", "potential"].map(kind => ({ kind, day: "2026-12-23" })));
});

test("비율과 날짜를 데스크톱처럼 적는다", () => {
    assert.deepEqual([percent(287, 2000), percent(2, 3), percent(0, 0)], ["14.4%", "66.7%", "0.0%"]);
    assert.equal(shortDay("2026-01-05"), "26.1.5");
});
```

`nexon.test.mjs` 에 더할 것:

- `isBackground` 면 429, 400 의 `OPENAPI00007`, 모르는 5xx, 끊김에 모두 3건을 부르고 멈춘다. 응답이 100ms 걸릴 때 보내는 때는 0, 2,100, 12,200ms 다
- 503 의 `OPENAPI00011`, 400 의 `OPENAPI00009`, 429 의 `OPENAPI00005` 는 1건이다
- 기다리는 사이에 멈추면 더 보내지 않고 `AbortError` 로 끝난다

`WebTests.cs`:

- `그림과_서체와_스타일을_지문이_붙은_주소로_준다` 의 이름 목록에 `enhancement`(`equipment` 앞), `history`(`equipment` 뒤)를 더한다. 첫 화면의 그림을 모두 세므로 빠뜨리면 실패한다
- 첫 화면에 `#enhancement` 가 감춰진 채 있고 `style=` 이 없다
- `EnhancementView.axaml` 에 한글로 적힌 `Text`, `Content` 가 모두 첫 화면에 있다. 21가지 가운데 맨 아래 안내만 다르므로 그것은 첫 문장만 견준다(지금 맞는 것을 확인했다). `EnhancementModel.cs` 에서 만드는 문구는 `enhancement.js` 에 옮겨 적은 것이라 이 시험이 견주지 못한다
- 이미 있는 `처음부터_쓰는_모듈만_미리_받는다`, `색이_데스크톱과_같다` 가 통과한다

가짜 넥슨을 둔 브라우저로 볼 것(`web/MapleDock.Web.Tests/e2e.mjs` 에 더한다):

- 열기만 하면 0건, 받으면 21건. 30일로 바꾸면 "호출 69건 이상". 멈추고 이어 받아 90일까지 가면 모두 270건이고, 받는 중에 멈출 때마다 버린 한 건이 는다
- `windows/MapleDock.Tests/App/ScreenCaptures.cs` 의 `SeedEnhancements` 와 같은 자료로 숫자 넷이 47, 1, 25, 5 이고 표가 데스크톱 그림과 같다. 1200, 1040, 768, 360 폭
- 오류마다 받은 날이 남고, 응답이 오지 않는 호출은 15초 뒤 다시 부른다
- 받는 중에 키를 지우면 호출이 멈추고, 다음 키에서 앞의 이력이 보이지 않는다
- 받는 중에 캐릭터를 열어도 둘 다 된다. 이 화면에서 `불러오기` 를 눌러도 화면이 바뀌지 않는다
- 우리 서버로 가는 요청에 이력이 없다. 캐릭터와 큐브 이름에 든 HTML 이 글자로 보인다
- 강화하지 않은 날의 막대 높이가 0 이다

## 데스크톱과 다른 점

| 데스크톱 | 웹 | 까닭 |
|---|---|---|
| 받은 이력이 기기에 남는다 | 새로고침하거나 창을 닫으면 사라진다 | 받은 자료를 저장하지 않는다 |
| "… 받은 날까지는 저장했습니다." | "… 받은 날까지는 남아 있습니다." | 같음 |
| 받지 않은 날도 "N일 중", "강화 없음" | 받은 날과 가른다(2026-12-28). 받은 날은 스타포스, 큐브, 재설정을 모두 받은 날이고 소울 잠재능력은 따로 센다. 막대의 글은 "받지 않음", "일부만 받음", "강화 없음", "소울 잠재능력은 받지 않음" | 웹은 새로고침하면 이력이 사라져 일부만 받은 때가 많고, 받지 않은 날이 강화하지 않은 날로 읽혔다 |
| 오늘 쓴 횟수를 설정에 보인다 | 오늘의 몫을 넘을 때만 "호출 N건 이상" 뒤에 며칠까지 되는지 적는다 | 웹에는 설정이 없다 |
| 거절된 키를 이 화면에 알린다 | 키 화면으로 간다 | 웹의 모든 화면이 그렇다 |
| 숫자 넷이 좁으면 한 줄에 하나 | 700px 아래에서 둘씩 | 데스크톱에 없는 폭 |

- 손가락으로는 하루치 수를 볼 수 없다. 90일이면 칸이 3px 라 누를 수 없어 기간의 합과 표로 본다

## 확인하지 못한 것

돌려 본 것: 위의 시험을 Node 24 로 돌렸다. 화면은 이 문서의 코드를 지금의 `app.css` 위에 얹고, Razor 를 글자만 바꿔 HTML 로 만들어 `style-src 'self'` 아래 창 없는 Chrome 으로 봤다. 가짜 넥슨에서 7일 21건, 30일을 받다가 멈추고 90일까지 이어 받아 모두 271건(버린 한 건 포함), 오류 다섯 가지, 키 지우기, 360px 를 봤다. `app.js` 와 `picker.js` 의 변경은 지금의 `nexon.js` 가 나오기 전에 한 번 붙여 봤다.

- 화면 읽기 프로그램, Safari 와 Firefox, 90일 270건을 실제 키로 이어 받는 것
- 실제 응답의 크기, cursor 가 날을 넘는지, 파괴의 실제 문구. 앞의 둘은 어느 쪽이든 견디게 했고, 문구에 "파괴"가 없으면 파괴가 0 으로 나온다. 데스크톱도 같다
- 날짜마다 주소가 달라 요청마다 프리플라이트(`OPTIONS`)가 하나 더 나갈 것이다(추측). 그만큼 느려지고, 호출량에 드는지는 모른다
- 창을 뒤로 보내면 브라우저가 타이머를 늦춰 더 걸린다. 휴대폰 화면이 꺼지면 네트워크 오류로 멈출 수 있다(추측). 다시 누르면 이어진다
- 비율은 정수로 셈해 반올림을 데스크톱과 맞췄다. .NET 의 결과와 모든 값을 견주지는 않았다
