# 웹 스킬 탭

데스크톱의 스킬 탭을 웹에 옮기는 구현 문서다. 2026-12-24 의 `main` 에 있는 데스크톱과, 장비 탭까지 만든 `web/` 를 보고 썼다. 만들었다. 아래에 적은 코드와 다르면 코드가 맞다.

만들면서 달라진 것:

- 넥슨은 한꺼번에 부르고(보내는 때는 `callNexon` 이 정한다) 온 것을 정한 차례로 그린다. 앞의 응답을 기다리면 그만큼 늦어진다.
- 두 칸에 `scroll` 클래스를 함께 단다. 휴대폰의 규칙과 보던 자리를 남기는 것이 이 이름으로 찾는다.
- 가로로 든 휴대폰(높이 500px 까지)에서는 설명 칸을 목록 옆에 붙여 둔다. 아래에 붙이면 목록을 거의 가린다.
- 고른 칸의 테두리는 배율이 낮으면 2px 로 보인다. 데스크톱의 캡처와 같다.
- "브라우저로 볼 것"은 가짜 넥슨을 둔 Chrome 으로 한 번 다 봤다. `e2e.mjs` 에는 아직 넣지 않았다.

기준이 되는 데스크톱 코드: `windows/MapleDock.App/Skills/`(`SkillsView.axaml`, `SkillsModel.cs`), `windows/MapleDock.App/Characters/CharacterModel.cs` 의 `ReadSkills`·`BuildPage`·`SkillsReceived`·`FetchAsync`, `windows/MapleDock.Core/Sync/SnapshotLoader.cs`, `windows/MapleDock.Core/Models/CharacterSkills.cs`.

여기 적은 코드 가운데 C# 과 Razor 는 `web/` 의 사본에 넣어 빌드하고 조각의 응답까지 봤다. `skills.js` 와 CSS 는 지어낸 HTML 에 붙여 창 없는 Chrome 에서 CSP 를 켜고 돌렸다. `character.js` 와 잇는 부분은 돌려 보지 않았다. 추측은 추측이라고 적었다. 다른 탭과 함께 쓰는 것은 [common.md](common.md)에 있고 먼저 들어가 있다고 본다.

## 흐름

1. 탭을 열면 껍데기(얇은 배너, 검색칸, 빈 자리 12개, 경험치 바)를 우리 서버에서 한 번 받는다.
2. 넥슨을 차례로 하나씩 12건 부른다. 한 건이 올 때마다 그 응답만 서버에 보내 한 묶음의 HTML 을 받고 제자리에 끼운다.
3. 묶음 고르기, 검색, 스킬 고르기는 받아 둔 HTML 안에서만 한다. 서버도 넥슨도 부르지 않는다.
4. 스킬 응답의 원문은 그린 뒤 버린다. 새로고침은 새로 받은 것으로 묶음을 통째로 바꾸므로 원문을 다시 쓸 일이 없다. 점검과 요약은 스킬을 쓰지 않으므로 개요를 다시 그릴 필요도 없다.

## 부르는 API

| 차례 | 이름(자리) | 주소 |
|---|---|---|
| 0 | `basic` | `character/basic?ocid=`. 아직 없을 때만. 개요를 거쳤으면 이미 있다 |
| 1~11 | `skill-6` `skill-5` `skill-hyperactive` `skill-hyperpassive` `skill-4` `skill-3` `skill-2.5` `skill-2` `skill-1.5` `skill-1` `skill-0` | `character/skill?ocid=…&character_skill_grade=<skill- 뒤>` |
| 12 | `link-skill` | `character/link-skill?ocid=…` |

- 차례는 `SnapshotLoader.AllSkillGradeKeys` 뒤에 링크다. 자바스크립트에 목록을 또 적지 않고, 서버가 껍데기에 그린 자리의 `data-resource` 를 읽는다.
- **부르는 것은 제한기에 맡기고, 온 것은 정한 차례로 하나씩 그린다.** 공용의 `receiveEach` 가 그렇게 한다. 0.2초 간격으로 보내던 때 이 탭이 429 로 끊긴 적이 있어([design.md](../design.md) "구조") 제한기는 1150ms 에 다섯 건을 넘기지 않는다. 멈춰야 하는 오류가 나면 아직 보내지 않은 호출은 나가지 않는다.
- **받은 지 15분이 안 된 것은 다시 부르지 않는다.** 공용의 규칙이다. 자리마다 받은 시각을 두고, 저절로 받을 때나 새로고침할 때나 같은 식으로 고른다. 일부만 실패한 뒤의 새로고침은 빠진 것만 부른다.
- 처음 열 때 12건, 모두 15분이 지난 뒤의 새로고침도 12건이다. 개요 2건까지 더하면 캐릭터 하나에 14건이다(하루 한도 1,000건).
- 처음 세 건은 바로, 마지막은 2,530ms 에 나가 다 받는 데 2.6초 남짓이다. 넥슨은 한 건에 55~105ms 에 답했다(개요의 호출로 잼).

## 서버 조각

모두 `POST`, `application/json` 이고 `Fragments.cs` 의 `RenderAsync`(415·413·400, `no-store`)를 그대로 지난다.

| 경로 | 본문 | 응답 |
|---|---|---|
| `/fragments/skills` | `{"basic": <넥슨 응답>}` | 껍데기 `SkillsPage` |
| `/fragments/skill-6` … `/fragments/skill-0` (11개) | 그 차수의 넥슨 응답 그대로 | 묶음 하나 `SkillGroup`. 보일 스킬이 없으면 200 에 빈 본문 |
| `/fragments/link-skill` | `link-skill` 응답 그대로 | 위와 같음 |

- 경로는 `AllSkillGradeKeys` 를 돌며 하나씩 등록한다. `CharacterResource.Skills(string)` 은 아무 글자나 받으므로 경로 변수로 두지 않는다. 모르는 차수는 405 다(정적 파일이 GET 으로만 받는 자리에 걸린다. 다른 없는 조각도 같다).
- 한 묶음의 스킬이 `MaxItems`(300)를 넘으면 413 이다.
- 응답마다 따로 보내므로 하나가 풀리지 않아도(400) 나머지에 번지지 않는다.
- 공개 명세로는 스킬과 링크 응답에 `ocid` 와 `account_id` 가 없다.

## 그대로 쓰는 것과 새로 쓰는 것

그대로 쓴다:

- Core: `SnapshotLoader.AllSkillGradeKeys`, `CharacterResource.Skills`·`LinkSkills`·`Basic`, `Endpoint.Character(…).Decode`, `Skill`·`CharacterSkills`·`LinkSkills`
- 웹: `CharacterBanner`(얇은 것), `ExperienceBar`, `Guide`, `NexonImage.Address`, `render()`, `callNexon()`, `.choice`
- 그림: `windows/MapleDock.App/Assets/Menu/skills.png`

`SkillsModel.cs` 는 Avalonia 의 붓과 CommunityToolkit 에 기대어 연결하지 못한다. 웹에 다시 적는 규칙은 이것이 전부다.

| 규칙 | 데스크톱 자리 |
|---|---|
| 묶음 이름: `hyperactive` 하이퍼 액티브, `hyperpassive` 하이퍼 패시브, 나머지는 `{키}차 스킬`, 링크는 `링크 스킬` | `TitleForGradeKey`, `ReadSkills` |
| 짧은 이름: `하이퍼A`, `하이퍼P`, 그 밖은 끝의 " 스킬"을 뗀다 | `ShortTitleForTitle` |
| 차수 스킬은 레벨이 0보다 큰 것만. 링크 스킬에는 이 조건이 없다 | `ReadSkills` |
| 링크는 내 것(`Own`)이 먼저, 그다음 받은 것 | `ReadSkills` |
| 스킬이 없는 묶음은 버튼도 묶음도 없다 | `ReadSkills` |
| 검색과 고르기 | `SkillsModel.Rebuild`, `Matches`, `Update` |

새 파일은 넷이다: `web/MapleDock.Web/` 의 `SkillFragments.cs`, `Components/SkillsPage.razor`, `Components/SkillGroup.razor`, `wwwroot/skills.js`.

### SkillFragments.cs

`MapSkillFragments(this IEndpointRouteBuilder app)` 에 조각 13개를 등록하고, 묶음 이름과 짧은 이름, 자리 이름의 목록을 둔다.

```csharp
/// <summary>자리의 이름이자 조각의 이름. 넥슨을 부르는 순서다.</summary>
public static IEnumerable<string> Resources => [.. SnapshotLoader.AllSkillGradeKeys.Select(grade => $"skill-{grade}"), "link-skill"];

foreach (var grade in SnapshotLoader.AllSkillGradeKeys)
{
    app.MapPost($"/fragments/skill-{grade}", (HttpRequest request) => Fragments.RenderAsync(request, body =>
        Group(Title(grade), Endpoint.Character(CharacterResource.Skills(grade), "").Decode(body).Skills.Where(skill => skill.Level > 0))));
}
app.MapPost("/fragments/link-skill", (HttpRequest request) => Fragments.RenderAsync(request, body =>
{
    var links = Endpoint.Character(CharacterResource.LinkSkills, "").Decode(body);
    return Group("링크 스킬", [.. new[] { links.Own }.OfType<Skill>(), .. links.Received]);
}));
```

`Group` 은 스킬 수를 세어 넘으면 413 을, 아니면 `new RazorComponentResult<SkillGroup>(new { Title, Skills })` 를 돌려준다. 껍데기는 `CharacterResponses.Read` 로 읽은 `basic` 을 `SkillsPage` 에 넘긴다. `Program.cs` 의 `pages` 묶음에 지문 정보가 붙어 있으므로 `MapFragments` 안에서 부른다. 따로 등록하면 배너의 `@Assets` 가 지문 붙은 주소를 찾지 못한다.

### SkillsPage.razor (껍데기)

`skills.js` 와 CSS 가 이 이름들로 찾는다. 파라미터는 `CharacterBasic Basic` 하나다.

```razor
<div class="page-content" data-page="skills">
    <CharacterBanner Basic="Basic" />
    <Guide Id="skills-loading" Title="스킬을 불러오는 중" />
    <Guide Id="skills-missing" Title="아직 불러온 스킬이 없습니다" />
    <Guide Id="skills-none" Title="배운 스킬이 없습니다" />
    <div class="skills" hidden>
        <div class="skill-tools">
            <div class="skill-search">
                <input type="text" placeholder="스킬 이름·효과 검색" aria-label="스킬 이름·효과 검색" autocomplete="off" spellcheck="false" enterkeyhint="search">
                <button type="button" data-action="clear-query" hidden>지우기</button>
            </div>
            <div class="choices" role="group" aria-label="스킬 종류">
                <button type="button" class="choice" data-group="" aria-pressed="true">전체</button>
                @foreach (var resource in SkillFragments.Resources) { <div data-resource="@resource"></div> }
            </div>
        </div>
        <p class="skills-empty secondary" role="status" hidden>조건에 맞는 스킬이 없습니다</p>
        <div class="skill-panes">
            <div class="skill-list">
                @foreach (var resource in SkillFragments.Resources) { <div data-resource="@resource"></div> }
            </div>
            <div class="skill-detail" role="region" aria-label="스킬 설명" tabindex="0"><div class="panel"></div></div>
        </div>
    </div>
    <ExperienceBar Basic="Basic" />
</div>
```

자리 `div` 는 `display: contents` 다. 늦게 온 묶음도, 새로고침에서 다시 받은 묶음도 자리만 채우면 순서가 맞는다.

### SkillGroup.razor (묶음 하나)

`Skills.Count` 가 0 이면 아무것도 그리지 않는다. `icon` 은 `NexonImage.Address(skill.Icon)` 이고, 없으면 `img` 를 두지 않는다.

```razor
<button type="button" class="choice" data-group="@Title" aria-pressed="false">@SkillFragments.ShortTitle(Title)</button>
<section class="skill-group">
    <h3>@Title<span class="skill-count muted number">@(Skills.Count)개</span></h3>
    <ul>
        @* 스킬마다 *@
        <li>
            <button type="button" class="skill" aria-pressed="false" aria-label="@($"{skill.Name}, 레벨 {skill.Level}")" title="@skill.Name">
                <span class="skill-picture">
                    <img src="@icon" alt="" width="32" height="32" loading="lazy">
                    <span class="skill-level secondary number">@skill.Level</span>
                </span>
                <span class="skill-name">@skill.Name</span>
            </button>
            <template>
                <div class="skill-head">
                    <div class="skill-frame"><img src="@icon" alt="" width="48" height="48"></div>
                    <div><h3>@skill.Name</h3><p class="secondary number">Lv. @skill.Level</p></div>
                </div>
                @if (skill.Effect is { Length: > 0 }) { <p class="skill-effect">@skill.Effect</p> }
                @if (skill.Summary is { Length: > 0 }) { <p class="skill-summary">@skill.Summary</p> }
            </template>
        </li>
    </ul>
</section>
```

- 효과(지금 레벨)가 위, 설명이 아래다.
- 설명을 `<template>` 에 두면 고르기 전에는 그림을 받지도 자리를 셈하지도 않는다.
- 효과와 설명의 `<p>` 안에서 글자 앞뒤에 줄바꿈을 두지 않는다. `white-space: pre-wrap` 이라 빈 줄로 보인다.

### skills.js

불러올 때 `document` 를 만지지 않는다. `node --test` 가 이 파일을 불러 `arrange` 를 시험한다.

```js
// 스킬 탭. 받은 묶음을 제자리에 끼우고, 검색과 고르기는 서버를 부르지 않고 한다.

import { isRecent, receiveEach } from "./nexon.js";

/** 데스크톱의 SkillsModel.Rebuild 와 같은 규칙이다. group 이 비면 전체, 없어진 묶음이어도 전체다. */
export function arrange(groups, { group, query, selected }) {
    const chosen = groups.some(item => item.title === group) ? group : "";
    const text = query.trim().toLowerCase();
    const matches = skill => [skill.name, skill.effect, skill.summary].some(value => value.toLowerCase().includes(text));
    const shown = groups
        .filter(item => chosen === "" || item.title === chosen)
        .map(item => ({ title: item.title, skills: item.skills.filter(matches) }))
        .filter(item => item.skills.length > 0);
    const skills = shown.flatMap(item => item.skills);
    return { chosen, shown, selected: skills.includes(selected) ? selected : skills[0] };
}

/** page 는 서버가 그린 껍데기다. */
export function openSkills(page) {
    const all = selector => [...page.querySelectorAll(selector)];
    const chipSlots = all(".choices [data-resource]");
    const listSlots = all(".skill-list [data-resource]");
    const resources = listSlots.map(slot => slot.dataset.resource);
    const input = page.querySelector("input");
    const detail = page.querySelector(".skill-detail");
    const times = new Map();
    /** 자리마다 온 묶음. 스킬이 없는 자리는 비어 있다. */
    const groups = new Map();
    let group = "";
    let selected;

    function put(name, content) {
        const at = resources.indexOf(name);
        // 바꿔 끼우면 초점이 사라지므로 먼저 본다.
        const focused = [chipSlots[at], listSlots[at]].find(slot => slot.contains(document.activeElement));
        chipSlots[at].replaceChildren(...content.querySelectorAll(".choice"));
        listSlots[at].replaceChildren(...content.querySelectorAll(".skill-group"));
        const section = listSlots[at].firstElementChild;
        if (!section) {
            groups.delete(name);
            return;
        }
        const skills = [...section.querySelectorAll("li")].map(item => {
            const { content: text } = item.querySelector("template");
            const read = selector => text.querySelector(selector)?.textContent ?? "";
            return { name: read("h3"), effect: read(".skill-effect"), summary: read(".skill-summary"), item, text };
        });
        // 레벨이 오르면 값이 달라지므로 이름으로 찾는다.
        if (groups.get(name)?.skills.includes(selected)) selected = skills.find(skill => skill.name === selected.name);
        groups.set(name, { title: chipSlots[at].firstElementChild.dataset.group, section, skills });
        if (focused === chipSlots[at]) focused.firstElementChild.focus({ preventScroll: true });
        else if (focused) selected?.item.firstElementChild.focus({ preventScroll: true });
    }

    /** isFetching 은 새로고침 버튼이 꺼져 있는 동안이다. 다른 탭의 받기를 기다릴 때도 들어간다. */
    function update(isFetching) { /* 아래 "update 가 하는 일" */ }

    /**
     * 받은 지 오래된 것만 받아 차례로 그린다. call 은 넥슨 응답을, draw 는 그 묶음의 HTML 을 준다.
     * 하나도 부르지 않았으면 false. 끝난 뒤의 update 는 부른 쪽이 한다.
     */
    async function receive(call, draw, onChange) {
        // 이미 다 있으면 끝난 뒤에 한 번만 바꾼다.
        const isRefresh = resources.every(name => times.has(name));
        const wanted = resources.filter(name => !isRecent(times.get(name)));
        const held = [];
        const { failure } = await receiveEach(wanted, call, async (name, body) => {
            const content = await draw(name, body);
            if (isRefresh) held.push([name, content]);
            else put(name, content);
            times.set(name, Date.now());
            onChange();
        });
        // 도중에 멈춰도 그때까지 받은 것은 보인다.
        for (const [name, content] of held) put(name, content);
        if (failure) throw failure;
        return wanted.length > 0;
    }

    return {
        receive,
        update,
        isComplete: () => resources.every(name => times.has(name)),
        /** 가장 오래된 것을 받은 시각. 없으면 undefined. */
        fetchedAt: () => times.size ? new Date(Math.min(...times.values())) : undefined,
    };
}
```

`receive` 의 반복문은 돌려 본 뒤에 공용의 `receiveEach` 로 바꿔 적었다. `call` 은 이름과 `stopping` 을 받는다. 조각의 400·413 도 `isLimited` 라 같은 길로 간다.

`update(isFetching)` 가 하는 일. `character.js` 의 `update()` 가 부르고, 아래 이벤트에서는 마지막에 받은 값을 그대로 쓴다.

1. `resources` 순서로 늘어놓은 `groups` 로 `arrange` 를 부르고 `group = chosen` 으로 둔다. 보일 스킬은 돌아온 `selected` 다. **한글을 조합하는 중이 아닐 때만** 그것을 변수 `selected` 에도 넣는다.
2. 묶음이 하나라도 있으면 `.skills` 만 보인다. 없으면 `.skills` 를 숨기고, 받는 중이면 `skills-loading`, 다 받았으면 `skills-none`, 그 밖에는 `skills-missing` 을 보인다.
3. 버튼의 `aria-pressed`, 묶음과 `li` 의 `hidden` 을 맞춘다. 묶음의 수는 걸러진 수로 고친다(`${n}개`).
4. 보일 스킬의 칸에 `aria-pressed` 를 준다. 보일 스킬이 바뀌었을 때만 `.panel` 에 `text.cloneNode(true)` 를 넣고 설명 칸의 `scrollTop` 을 0 으로 한다.
5. 보일 스킬이 없으면 `.skill-panes` 를 숨기고 `.skills-empty` 를 보인다. "지우기"는 `input.value` 가 비지 않았을 때(공백만 있어도) 보인다.

이벤트는 `page` 에 건다. 껍데기와 함께 사라진다.

- `input`, `compositionend` → `update`
- `click` → `.choice` 는 묶음, `.skill` 은 스킬, `[data-action=clear-query]` 는 값을 비우고 입력칸에 초점

조합을 가리는 까닭: 브라우저는 조합 중인 글자도 `input.value` 에 넣는다. "시험"을 치면 그사이 "ㅅ", "싷" 으로도 걸러져, 맞는 스킬을 골라 두었는데도 첫 스킬로 옮겨 갔다(Chrome 에서 확인). `event.isComposing` 으로 가리고, `compositionend` 에는 `input` 이 뒤따르지 않으므로 따로 듣는다.

## 상태와 조작

- **묶음 버튼:** 하나만 고른다. 처음은 전체. 새로고침 뒤 그 묶음이 없어졌으면 전체로 돌아간다.
- **검색:** 앞뒤 공백을 떼고 이름·효과·설명 중 하나에 들어 있으면 남긴다(대소문자 무시). 글자마다 바로 바뀌고 묶음 버튼과 함께 걸린다.
- **스킬 고르기:** 처음은 첫 묶음의 첫 스킬. 고른 것이 걸러지면 남은 것 중 첫 스킬로 옮겨 가고, 검색어를 지워도 되돌아가지 않는다.
- 탭을 오가면 고른 것·검색어·목록의 스크롤이 남는다. 캐릭터를 바꾸면 처음 상태다. `localStorage` 에는 아무것도 두지 않는다.

받는 동안:

| 때 | 보이는 것 |
|---|---|
| 껍데기가 오기 전 | 공용 안내 "스킬을 불러오는 중" |
| 껍데기만 옴 | 얇은 배너, "스킬을 불러오는 중", 경험치 바 |
| 첫 묶음이 옴 | 검색칸, 온 묶음과 그 버튼, 첫 스킬의 설명. 이때부터 모두 쓸 수 있다 |
| 나머지가 오는 동안 | 묶음과 버튼이 늘어난다. 고른 것·검색어·스크롤은 그대로다. 받는 중이라는 표시는 배너의 "· 불러오는 중"과 꺼진 새로고침 버튼뿐이다 |
| 끝남 | 배너에 "· M월 d일 HH:mm 조회". 12건 중 가장 오래된 시각이다 |

- 다 받아 둔 것을 새로고침하면 끝난 뒤에 한 번만 바꾼다.
- 사용자가 새로고침을 눌렀는데 모두 15분 안이면 넥슨을 부르지 않고 5초 동안 알린다: "받은 지 15분이 안 돼 다시 부르지 않았습니다. 서버 값도 평균 15분마다 바뀝니다."
- 받는 동안 다른 탭으로 가도 끝까지 받고, 다른 탭의 받기는 그 뒤에 시작한다(`turn`). 다른 캐릭터로 가거나 키를 지우면 `closing` 으로 멎는다.

## 비었을 때와 일부 실패

| 경우 | 동작 |
|---|---|
| 접속하지 않은 캐릭터 등 `{}` 나 null 목록 | 오류가 아니라 빈 묶음이다. 12건이 모두 비면 "배운 스킬이 없습니다" |
| `basic` 이 실패하거나 풀리지 않음 | 껍데기를 그릴 수 없다. 스킬을 부르지 않고 공용 안내와 알림 띠를 보인다 |
| 그 차수만의 오류: `OPENAPI00004`, `OPENAPI00009`, 풀리지 않는 응답(조각의 400) | 나머지를 마저 받고 끝난 뒤 첫 오류를 알림 띠에 보인다 |
| 그 밖: `OPENAPI00003`, 점검, 5xx, 네트워크, 문서에 없는 코드, 우리 서버의 5xx | 거기서 멈춘다. 받은 묶음은 보이고 알림 띠를 띄운다 |
| 429 | 1초 뒤 한 번만 다시 부른다. 또 거절되면 위와 같이 멈춘다 |
| 받은 묶음이 없는 채 멈춤 | 배너 아래 "아직 불러온 스킬이 없습니다"와 알림 띠. 그림이 있는 "연결하지 못했습니다"는 껍데기도 없을 때만 나온다(데스크톱의 `HasNothing`) |
| 키가 거절됨 | 지금처럼 키 화면으로 간다 |
| 일부가 빠진 채 탭을 다시 엶 | 빠진 것과 15분 지난 것만 저절로 다시 받는다 |
| 그림 주소가 없거나 넥슨이 아님 | 그림 자리만 비운다 |

## 화면

치수와 색은 `SkillsView.axaml` 과 `app.css` 에 있다. axaml 만 봐서는 알기 어려운 것:

- 고른 칸의 모양은 `SkillsModel.cs` 에 있다: 바탕 `--raised`, 테두리 1.5 `--primary`, 이름 `--primary`.
- **효과와 설명은 같은 색(`--primary`)으로 보인다.** axaml 은 설명에 `secondary` 를 달았지만 데스크톱의 화면 그림(`ScreenCaptures`)에서 재면 둘이 같다. 스타일이 `TextBlock.secondary` 로만 적혀 있어 `SelectableTextBlock` 에는 듣지 않는 것으로 보인다(추측). 웹은 보이는 대로 맞춘다.
- 데스크톱은 화면 폭 760 미만에서 두 칸을 위아래 절반으로 나눈다(`SkillsView.axaml.cs`). 컨테이너 쿼리는 좌우 여백 32 를 뺀 폭을 재므로 웹에서는 728 이 경계다.
- 한 줄 5칸은 412 이고 목록은 428 이라 스크롤바에 줄 자리가 16 이다. 그래서 데스크톱의 오른쪽 여백 12 는 두지 않는다. 스크롤바가 더 굵으면 4칸이 된다. 윈도우의 Chrome 에서는 보지 못했다.

`app.css` 에 한 덩어리로 넣는다. 색은 모두 변수로 쓴다. 시험이 `:root` 밖의 색을 막는다.

```css
/* 스킬 */
.skill-tools .choices { column-gap: 2px; }
.skills { flex: 1; min-height: 0; display: flex; flex-direction: column; gap: 12px; padding: 0 16px; container-type: inline-size; }
.skill-tools { display: flex; flex-wrap: wrap; align-items: center; gap: 8px 12px; }
.skill-search { display: flex; align-items: center; gap: 4px; width: 240px; }
.skill-search input { flex: 1; width: 0; }
.skill-search button { padding: 4px 8px; font-size: 11px; }
.skills [data-resource] { display: contents; }
.skills-empty { flex: 1; display: grid; place-items: center; }
.skill-panes { flex: 1; min-height: 0; display: grid; grid-template: minmax(0, 1fr) / 428px minmax(0, 1fr); gap: 16px; }
.skill-list, .skill-detail { min-height: 0; overflow-y: auto; padding: 4px 0 16px; scrollbar-width: thin; }
.skill-list { display: grid; align-content: start; gap: 24px; }
.skill-group { display: grid; gap: 10px; }
.skill-group > h3 { display: flex; align-items: center; gap: 6px; }
.skill-count { font-weight: 400; }
.skill-group ul { display: flex; flex-wrap: wrap; gap: 8px; }
.skill { display: grid; grid-template: 34px minmax(0, 1fr) / minmax(0, 1fr); align-items: stretch; gap: 4px; width: 76px; height: 70px; padding: 6px 4px; border-color: var(--line); background: var(--surface); }
/* 1.5px 테두리. 배율이 1 인 화면에서 1px 로 깎이지 않게 나눠 그린다. */
.skill[aria-pressed=true] { border-color: var(--primary); background: var(--raised); box-shadow: inset 0 0 0 .5px var(--primary); }
.skill:focus-visible { outline-offset: -2px; }
.skill-picture { position: relative; display: grid; place-items: center; }
.skill-picture img, .skill-frame img { object-fit: contain; image-rendering: pixelated; }
.skill-level { position: absolute; right: 0; bottom: 0; padding: 1px 3px; border-radius: 4px; background: var(--background); font-size: 10px; font-weight: 600; }
.skill-name { overflow: hidden; color: var(--secondary); font-size: 11px; text-align: center; text-overflow: ellipsis; white-space: nowrap; }
.skill[aria-pressed=true] .skill-name { color: var(--primary); }
.skill-detail { display: grid; }
.skill-head { display: flex; align-items: center; gap: 16px; }
.skill-head > :last-child { display: grid; gap: 4px; min-width: 0; }
.skill-head h3 { font-size: 19px; }
.skill-frame { flex: none; display: grid; place-items: center; width: 64px; height: 64px; border: 1px solid var(--line); border-radius: 8px; background: var(--background); }
.skill-effect, .skill-summary { margin-top: 16px; padding-top: 12px; border-top: 1px solid var(--line); white-space: pre-wrap; }

@container (max-width: 727.98px) {
    .skill-panes { grid-template: repeat(2, minmax(0, 1fr)) / minmax(0, 1fr); gap: 0; }
}
@media (max-width: 700px) {
    .skill-search { width: 100%; }
    .skill-panes { display: block; }
    .skill-list { overflow: visible; }
    .skill { scroll-margin-bottom: calc(40vh + 44px); }
    .skill-detail { position: sticky; bottom: 36px; max-height: 40vh; padding: 0 0 8px; background: var(--background); }
}
```

- 배너 아래 16 은 `.banner.thin` 의 아래 여백이 준다. 그 여백을 없애면 `.skills` 의 위 여백을 16 으로 한다. 돌려 볼 때는 `.skills` 쪽에 16 을 두었다.
- `.skill` 의 `align-items: stretch` 는 공용 `button` 의 `center` 를 되돌린다. 없으면 그림이 없는 칸에서 레벨이 칸 가운데로 올라간다.
- `scrollbar-width` 는 물려받지 않아 두 칸에 따로 적는다. 스크롤 상자가 왼쪽을 자르므로 칸의 초점 테두리는 안쪽에 그린다.

### 360px

700px 아래는 문서 전체를 민다.

- 쓸 수 있는 폭 328 이 칸 4개(76×4 + 8×3)와 꼭 같다. 더 좁으면 3칸이 되고 오른쪽이 남는다. 칸 크기는 바꾸지 않는다.
- 검색칸이 한 줄을 다 쓰고 버튼은 그 아래에서 줄을 바꾼다. 가로 스크롤은 없다.
- 설명을 목록 아래에만 두면 칸을 모두 지나야 보인다. 설명 칸을 경험치 바(36px) 바로 위에 붙여 두고 높이는 화면의 40% 까지, 넘치면 그 안에서 민다. 목록 끝까지 가면 제자리에 놓여 마지막 칸을 가리지 않는다.

### 접근성

- 묶음 버튼과 칸은 `button` 에 `aria-pressed` 다. 칸의 이름은 "스킬 이름, 레벨 N", 그림은 `alt=""` 다.
- 데스크톱처럼 Tab 으로 칸을 차례로 지난다. 화살표 이동은 넣지 않는다.
- 설명 칸은 이름 있는 `region` 이고 `tabindex="0"` 이라 키보드로 밀 수 있다. 글자마다 읽어 대지 않게 `aria-live` 는 쓰지 않고, 안내 제목과 "조건에 맞는 스킬이 없습니다"만 `role="status"` 다.

## 다른 탭과 함께 만지는 파일

먼저 들어가 있어야 하는 것은 [common.md](common.md)에 있다: `isLimited`, `receiveEach`, `isRecent`, `{ body, time }`, 보일 것과 받을 것의 구분, `.fetched` 를 `update` 가 채우는 것, 5초 알림(`tellBriefly`), 안내 문구, `.choices`.

### 이 탭이 더하는 것

- `Fragments.cs`: `MapFragments` 안에 `app.MapSkillFragments();`. `RenderAsync`, `Decode`, `RefuseTooLarge`, `CharacterResponses` 를 `internal` 로 바꾼다
- `Home.razor`: `Pages` 의 장비 다음에 `skills`(값은 [common.md](common.md) 4절), `Modules` 에 `"skills.js"`
- `MapleDock.Web.csproj`: `Menu/skills.png` 를 `menu/skills.png` 로 연결한다. `Dockerfile.dockerignore` 와 `web.yml` 은 `Assets` 폴더째 들어 있어 그림 때문에 고칠 것은 없다.
- `character.js`
  - `PAGES` 에 `skills: { calls: [] }` 를 둔다. 빠뜨리면 `close()` 가 이 패널을 비우지 않아 앞 캐릭터의 스킬이 남는다.
  - 넥슨 주소를 만드는 줄을 `addressOf` 로 뗀다(일정 탭이 먼저 떼었으면 거기에 더한다). `skill-<차수>` 만 `character/skill` 에 `character_skill_grade` 를 붙인다.
  - 받기는 `receive` 대신 따로 한다. `basic` 이 없으면 받아 `responses` 에 넣고, 처음이면 `render("skills", …)` 의 껍데기를 `show()` 로 붙인 뒤(배너의 자리를 잡는 `watchBanner` 가 거기 있다) `mine.skills = openSkills(page)` 로 둔다. 그다음 `mine.skills.receive((이름, stopping) => callNexon(주소, signal, { stopping }), (이름, 본문) => render(이름, 본문, signal), 바뀜)`.
  - `update()` 가 `view.skills?.update(fetching.size > 0)` 를 부른다. 껍데기를 붙인 뒤, 묶음이 올 때마다, 끝난 뒤에 돌아야 한다. 끝은 지금 `fetchPage` 의 `finally` 가 한다. `바뀜` 은 `mine === view` 일 때만 `update()` 를 부른다. 키를 지운 뒤에는 `view` 가 없다.
  - 다시 받을지는 `isBehind` 대신 `isComplete()`, 조회 시각은 `fetchedAt()` 를 쓴다. `receive` 가 `false` 이고 사용자가 누른 새로고침이면 `tellBriefly` 로 15분 알림을 띄운다.
- `app.css`: 위의 스킬 묶음. `#key` 의 입력칸 모양(700px 아래의 높이 36px, 글자 16px 까지)에 `.skill-search input` 을 더해 함께 쓴다. `input` 으로 넓히면 일정과 기록의 체크 상자까지 바뀐다.
- `WebTests.cs`: 지문 시험의 기대 목록에 `skills`(`overview` 와 `thief` 사이). `조각에_스타일과_스크립트를_적지_않는다` 에도 스킬 조각을 넣는다.
- `MapleDock.Web.Tests.csproj` 의 `Content` 와 `.github/workflows/web.yml` 의 paths 두 곳에 `windows/MapleDock.App/Skills/SkillsModel.cs`. 이름을 견주는 시험이 읽는다. 앱에는 넣지 않으므로 `Dockerfile.dockerignore` 에는 더하지 않는다.
- `browser.test.mjs`: `choices.js` 에도 `arrange` 가 있으니 `import * as skills` 로 부른다.
- 문서: `docs/design.md` 의 "웹"(탭 목록과 아래의 다른 점), `web/README.md` 의 첫 문장, `docs/status.md` 의 "앱을 맡은 쪽에". 마지막 것에는 가져다 쓰는 그림에 `skills`, Core 로 옮겨 주면 좋은 것에 `TitleForGradeKey`·`ShortTitleForTitle`, 그리고 설명 글의 `secondary` 가 화면에 듣지 않는다는 것을 적는다.

## 시험

**서버** (`web/MapleDock.Web.Tests/SkillTests.cs` 나 `WebTests.cs`). `Post`, `Values`, `Fixture`, `InlineCode` 는 공용의 `FragmentTests` 에 있다. 자료는 시험 안에서 지어낸다. 스킬 수는 데스크톱 그림과 견주기 좋게 `windows/MapleDock.Tests/App/ScreenCaptures.cs` 의 `Sample` 과 같이 둔다: 6차 6, 5차 14, 4차 11, 하이퍼 패시브 9, 1.5·2.5차 0, 나머지 5, 링크 12 와 내 것 1.

1. 껍데기: `data-page="skills"`, 이름·레벨·경험치, 자리의 순서가 `skill-6 … skill-0, link-skill` 이고 버튼 쪽과 목록 쪽이 같다.
2. 묶음: 이름, 짧은 이름, 수, 칸의 순서와 레벨, 효과가 설명보다 앞.
3. 레벨 0 인 차수 스킬은 빠지고 링크는 남는다. 링크는 내 것이 먼저, 내 것이 비어 오면(`skill_name: null`) 받은 것만.
4. `{}`, `{"character_skill":null}`, 전부 레벨 0 → 200 에 빈 본문.
5. 효과나 설명이 없으면 그 문단이 없다.
6. 스킬 300개는 200, 301개는 413. `null`, `[]`, `{"character_skill":"-"}`, 깨진 JSON → 400. `/fragments/skill-7` → 405.
7. 그림은 넥슨 주소만. 이름·효과·설명에 든 HTML 은 글자로(칸, `title`, `aria-label`, `template` 모두).
8. 인라인 스타일과 스크립트가 없다.
9. 이름이 데스크톱과 같다: `SkillsModel.cs` 에서 `"6" => "6차 스킬"` 과 `"하이퍼 액티브" => "하이퍼A"` 꼴의 줄을 뽑아 견준다. 뽑은 줄이 없으면 실패한다.

**`browser.test.mjs`** 의 `arrange`: 처음은 전체와 첫 스킬 / 묶음을 고르면 그것만 / 없어진 묶음은 전체 / 이름·효과·설명 어디에 있어도 찾고 대소문자와 앞뒤 공백을 무시 / 고른 것이 걸러지면 남은 첫 스킬, 아니면 그대로 / 맞는 것이 없으면 고른 것도 없음 / 스킬이 하나도 없는 처음 상태.

**창 없는 Chrome 과 가짜 넥슨**

1. 12건이 정한 순서로 나가고 1150ms 에 다섯 건을 넘지 않는다. 뒤의 것이 먼저 와도 정한 순서로 그린다. 우리 서버로 간 본문과 주소에 `ocid` 가 없다.
2. `skill-hyperactive` 를 붙잡아 두면 6차·5차가 보이고 고르기와 검색이 된다. 풀면 고른 것·묶음·검색어가 남은 채 채워진다.
3. `skill-hyperactive` 에 `OPENAPI00009` → 12건을 다 부르고 나머지 묶음과 알림이 보인다. 다시 열면 1건만 부른다. 풀리지 않는 응답도 같다.
4. `skill-hyperactive` 에 429 → 1초 뒤 한 번 더, 모두 4건에서 멈추고 두 묶음과 알림이 보인다. 네트워크가 끊겨도 받은 묶음이 남는다.
5. 모두 `{}` → "배운 스킬이 없습니다".
6. 다 받은 뒤 새로고침 → 0건과 15분 알림. 시계를 15분 뒤로 돌리면 12건이고 끝날 때 한 번만 바뀐다.
7. 셋째 스킬을 고르고 `Input.imeSetComposition` 으로 조합해도 고른 것이 남는다. 칸에 초점을 두고 새로고침해도 초점이 그 칸에 있다.
8. 받는 중에 다른 탭, 다른 캐릭터, 키 지우기. 늦게 온 묶음이 다른 캐릭터에 붙지 않는다.
9. 1200×800, 1040×680, 768, 360 의 그림을 데스크톱 그림과 견준다. 데스크톱 그림은 `MAPLEDOCK_SHOTS` 에 폴더를 주고 `ScreenCaptures` 를 돌리면 나온다. 360 에서 가로 스크롤이 없고, 설명 칸이 경험치 바 위에 붙고, 마지막 칸이 가려지지 않는다.

## 데스크톱과 다른 점

| 다른 점 | 까닭 |
|---|---|
| 700px 아래에서 설명 칸이 화면 아래에 붙는다 | 문서 전체를 미는 폭이라 절반씩 나눈 두 스크롤을 둘 수 없다 |
| 700px 아래에서 검색칸이 한 줄을 다 쓴다 | 240 이면 옆에 놓을 것이 없어 자리만 남는다 |
| 다시 열면 처음부터 받는다 | 웹은 응답을 저장하지 않는다 |
| `basic` 이 실패하면 스킬도 보이지 않는다 | 배너와 경험치 바가 껍데기에 있다. 다른 탭도 같다 |
| 개요를 새로고침해도 이 탭의 배너와 경험치 바는 연 때의 값이다 | 장비 탭과 같다. 고치려면 배너를 탭 밖으로 빼야 한다 |
| 새로고침 때 고른 스킬을 그 묶음 안에서 이름으로 찾는다 | 데스크톱은 전체에서 찾아, 이름이 같은 링크 스킬이 있으면 다른 묶음으로 옮겨 갈 수 있다 |

## 확인하지 못한 것

- 스킬 API 의 응답 시간과 실제 스킬 수·글 길이. 실제로 부르지 않았다. 지어낸 글로 40개를 채운 한 차수는 본문 100KB, 돌아온 HTML 80KB(압축 전)로 상한 1MiB 에 한참 못 미쳤다.
- 상한 300 을 채운 묶음의 크기는 재지 않았다. 위의 40개로 셈하면 600KB 쯤이다(추측).
- 키를 헤더에 실어 주소마다 CORS 사전 요청이 한 번 더 간다. 넥슨이 이것도 한도에 세는지 모른다.
- 데스크톱과 같은 키로 동시에 받으면 초당 한도를 나눠 쓴다. 호출량 초과로 한 번 다시 부르는 것으로 모자라면 받은 데까지 보이고, 새로고침으로 이어 받는다.
- 조합을 알리지 않는 입력기에서는 검색하는 동안 고른 스킬이 옮겨 갈 수 있다.
