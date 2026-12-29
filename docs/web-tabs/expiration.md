# 웹 만료 탭

장비(적용 중인 칭호 포함)·펫·캐시의 기간제 항목을 남은 기간이 짧은 순으로 보이고, 종류로 거른다. 기준 화면은 `windows/MapleDock.App/Hexa/ExpirationView.axaml`, 규칙은 `Hexa/ExpirationModel.cs` 와 `windows/MapleDock.Core/Models/PetEquipment.cs` 다.

2026-12-24 의 `main` 과 웹 틀(개요·장비)을 보고 적었다. 모두 만들었고, 아래의 브라우저에서 볼 것은 `e2e.mjs` 가 가짜 넥슨으로 본다. 추측은 추측이라고 적었다. 다른 탭과 함께 쓰는 것은 [common.md](common.md)에 있고 먼저 들어가 있다고 본다.

## 날짜

`ItemExpiry` 의 `BadgeText`, `DateText`, `DaysLeft` 와 `ExpirationItem.Urgency` 가 고정된 9시간 차이로 한국 날짜를 센다. 서버가 UTC 여도 맞으므로 `Dockerfile` 에 시간대 자료나 `TZ` 를 넣지 않는다. 기기 시간대를 UTC 와 뉴욕으로 두고 확인했다. `DateTimeOffset.UtcNow` 를 그대로 넘긴다.

## 부르는 API

| 언제 | 부르는 것 | 건수 |
|---|---|---|
| 개요만 본 뒤 처음 열기 | `item-equipment`, `pet-equipment`, `cashitem-equipment` | 3 |
| 장비 탭도 본 뒤 처음 열기 | `pet-equipment`, `cashitem-equipment` | 2 |
| 다시 열기 | 못 받은 것만 | 0~3 |
| 새로고침 | 받은 지 15분이 지난 것 | 0~3 |

모두 `character/<이름>?ocid=…` 이고 `date` 는 없다. `basic` 은 배너와 경험치 바에 쓰므로 없을 때만 함께 받는다(+1).

## 조각

`POST /fragments/expiration`. 이름은 넥슨 주소와 같고 값은 응답 원문이다.

```json
{ "basic": {}, "item-equipment": {}, "pet-equipment": {}, "cashitem-equipment": {} }
```

- `basic` 만 꼭 있어야 한다. 없거나 풀리지 않으면 400 이다. 나머지는 받지 못했으면 뺀다
- 나머지 셋 가운데 풀리지 않는 것이 있으면 그것만 없는 것으로 치고 그린다. 이름은 `data-unreadable` 에 적는다. 펫과 캐시는 `{}` 도 빈 값으로 풀리지만 장비는 `{}` 면 풀리지 않는다(확인). 전체를 400 으로 돌리면 멀쩡한 펫과 캐시까지 보이지 않는다
- 만료됐거나 7일 안에 끝나는 수(`ExpirationSummary.UrgentCount`)를 뿌리의 `data-urgent` 에 적는다. 탭의 배지가 쓴다
- 항목이 `MaxRows`(500)를 넘으면 413 이다. 막지 않으면 1MiB 안쪽의 본문이 약 1만 줄, 3.5MB 의 HTML 이 된다(잰 값). 캐시는 기본과 프리셋 셋(제로와 엔젤릭버스터는 그 두 배)에 기한이 둘씩이라 많으면 300줄을 넘을 수 있어(추측), 장비의 `MaxItems`(300)를 쓰지 않는다

```csharp
// Fragments.cs. CharacterResponses 에 PetEquipment, CashItemEquipment 를 더한다.
var unreadable = new List<string>();
var gear = DecodeReadable(CharacterResource.ItemEquipment, responses.ItemEquipment, "item-equipment", unreadable);
var pets = DecodeReadable(CharacterResource.PetEquipment, responses.PetEquipment, "pet-equipment", unreadable);
var cash = DecodeReadable(CharacterResource.CashItemEquipment, responses.CashItemEquipment, "cashitem-equipment", unreadable);
var items = ExpirationItem.Collect(gear, pets, cash);
if (items.Count > MaxRows) return RefuseTooLarge();
return new RazorComponentResult<ExpirationPage>(new
{
    Basic = Decode(CharacterResource.Basic, responses.Basic),
    Items = items,
    HasPetsAndCash = pets is not null && cash is not null,
    Unreadable = unreadable.Count > 0 ? string.Join(' ', unreadable) : null,
});
```

## 파일

그대로 쓰는 것:

- Core: `ExpirationItem.Collect`(모으기, 장비와 캐시의 프리셋까지 모으고 겹친 것 빼기, 순서), `.Urgency`, `.CategoryLabel`, `ExpirationSummary.From`, `ItemExpiry.BadgeText`·`DateText`
- 웹: `CharacterBanner`(얇은 것), `ExperienceBar`, `Guide`, `NexonImage.Address`, `app.css` 의 `.choice`·`.panel`·`.error`·`.warning`
- 그림: `windows/MapleDock.App/Assets/Menu/expiration.png`

`ExpirationModel.cs` 는 Avalonia 붓에 기대어 연결할 수 없다. 웹에 다시 적는 것은 색뿐이다. 줄은 `Expired` 가 `error`, `Soon` 이 `warning`, 나머지는 기본 글자색이고, 위쪽의 급한 수는 차례로 `error`, `warning`, `secondary` 다.

새로 쓰는 것:

- `web/MapleDock.Web/Components/ExpirationPage.razor`
- `web/MapleDock.Web/wwwroot/expiration.js`
- `web/MapleDock.Web.Tests/ExpirationTests.cs`
- `character.css` 의 한 토막

## 화면

위에서부터 얇은 배너, 거르는 버튼과 급한 수, 목록 카드, 경험치 바다. axaml 만 봐서는 알기 어려운 것만 적는다.

- 배너와 버튼 줄 사이는 12 다. 웹의 얇은 배너는 아래 여백이 16 이라 이 탭에서만 줄인다
- 버튼은 `전체 (N)`, `장비 (N)`, `펫 (N)`, `캐시 (N)`. 0개인 종류도 둔다
- 급한 수는 `만료 N`, `7일 내 N`, `30일 내 N` 이고 0 이면 두지 않는다
- 목록 카드는 줄이 적어도 남은 높이를 채운다. 아래 선은 마지막 줄에도 있다. 한 줄의 높이는 69 다
- 둘째 줄은 `종류 · 자리` 다. 예: `펫 · 펫 1 장비`, `캐시 · 망토 옵션`, `장비 · 칭호 옵션`, `캐시 · 베타 모자`, `펫 · 월드 공유 펫 1`. 별명이 있는 펫은 이름이 `별명 (펫 이름)` 이다
- 끝나는 때 없이 `expired` 로 온 것은 `만료됨` 아래에 `기간 만료` 라고 적힌다
- 그림 칸 44 의 안쪽은 34 인데 그림은 36 이다. 데스크톱에서 36 그대로 그려지는지는 눈으로 보지 못했다(추측)

줄 하나의 모양과 CSS:

```razor
<li data-category="@item.Category">
    <span class="expiration-icon">@if (NexonImage.Address(item.Icon) is { } icon) { <img src="@icon" alt="" width="36" height="36" loading="lazy"> }</span>
    <span class="expiration-text"><span class="expiration-name">@item.Name</span><span class="secondary">@item.CategoryLabel · @item.Slot</span></span>
    <span class="expiration-date number"><strong class="@Color(item.Urgency(now))">@item.Expiry.BadgeText(now)</strong><span class="secondary">@item.Expiry.DateText</span></span>
</li>
```

```css
#panel-expiration .thin { margin-bottom: 12px; }
#panel-expiration .scroll { display: flex; flex-direction: column; }
.expiration-bar { flex: none; display: grid; grid-template-columns: minmax(0, 1fr) auto; align-items: center; gap: 8px; margin: 0 16px 12px; }
.urgency { display: flex; gap: 6px; }
.urgency span { padding: 3px 8px; border-radius: 6px; background: var(--surface); font-size: 11px; font-weight: 600; }
.no-match { flex: 1; display: grid; place-content: center; }
.expirations { flex: 1 0 auto; padding: 0; }
.expirations li { display: grid; grid-template-columns: auto minmax(0, 1fr) auto; align-items: center; gap: 14px; padding: 12px 16px; border-bottom: 1px solid var(--line); }
.expiration-icon { display: grid; place-items: center; width: 44px; height: 44px; border: 1px solid var(--line); border-radius: 6px; background: var(--background); }
.expiration-icon img { object-fit: contain; image-rendering: pixelated; }
.expiration-text, .expiration-date { display: grid; gap: 3px; min-width: 0; }
.expiration-name { font-weight: 500; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
.expiration-date { justify-items: end; }
.expiration-text .secondary, .expiration-date .secondary { font-size: 12px; }
@media (max-width: 480px) {
    .expiration-bar { grid-template-columns: minmax(0, 1fr); }
    .expirations li { display: flex; flex-wrap: wrap; }
    .expiration-text { flex: 1 1 5.5em; }
    .expiration-date { margin-left: auto; }
    .expiration-name { white-space: normal; }
}
```

버튼 줄은 `.expiration-bar` 안에 `.choices` 와 `.urgency number`, 목록은 `.scroll` 안에 `<ul class="panel expirations">` 다. 그 사이에 `<p class="no-match secondary" hidden>` 을 둔다.

## 조작

종류는 브라우저에서만 거르고 서버를 부르지 않는다. 장비 탭의 `watchGear` 처럼, 조각을 붙일 때 `character.js` 의 `show` 가 `watchKinds(content, picks)` 를 부른다. `picks` 는 캐릭터마다 하나라, 새로 그려도 고른 종류가 남는다.

```js
export function watchKinds(content, picks) {
    const kinds = [...content.querySelectorAll("[data-filter]")];
    const rows = [...content.querySelectorAll("[data-category]")];
    content.addEventListener("click", event => {
        const chosen = event.target.closest("[data-filter]");
        if (!chosen) return;
        picks.kind = chosen.dataset.filter;
        show(picks.kind);
    });
    // 항목이 없으면 버튼도 목록도 없다.
    if (picks.kind && kinds.length > 0) show(picks.kind);

    function show(filter) {
        for (const kind of kinds) kind.ariaPressed = kind.dataset.filter === filter;
        for (const row of rows) row.hidden = filter !== "" && row.dataset.category !== filter;
        const isEmpty = rows.every(row => row.hidden);
        content.querySelector(".scroll").hidden = isEmpty;
        content.querySelector(".no-match").hidden = !isEmpty;
    }
}
```

"전체"의 `data-filter` 는 빈 글자이고 나머지는 `Equipment`, `Pet`, `Cash` 다. 다른 탭에 다녀오거나 자료를 새로 받아도 고른 종류와 스크롤이 남는다. 데스크톱도 그렇다.

## 비었을 때와 일부 실패

| 상태 | 보이는 것 |
|---|---|
| 처음 받는 중 | "만료일 정보를 불러오는 중" |
| 항목이 있음 | 목록. 일부를 못 받았으면 알림 띠도 |
| 0개, 펫과 캐시를 모두 받음 | "기간제 항목이 없습니다". 버튼 줄은 없다 |
| 0개, 펫이나 캐시를 못 받음 | "아직 불러온 만료일 정보가 없습니다" 와 알림 띠 |
| 고른 종류가 0개 | 버튼 줄은 두고 "이 종류의 기간제 항목이 없습니다" |
| 셋 다 없음 | 조각을 부르지 않고 "아직 불러온 만료일 정보가 없습니다" 와 알림 띠 |
| 새로고침 실패 | 보이던 목록과 알림 띠 |
| 새로고침에서 하나가 풀리지 않음 | 그 종류는 앞서 받은 값 그대로, 알림 띠 |

- "기간제 항목이 없습니다"는 데스크톱처럼 장비를 못 받았어도 나온다. 그때는 알림 띠가 까닭을 말한다
- "연결하지 못했습니다" 그림은 이 캐릭터의 응답이 하나도 없을 때만이다
- `OPENAPI00004`, `OPENAPI00009`, 풀리지 않는 응답은 나머지를 마저 받는다. 그 밖의 오류는 멈추고 그때까지 받은 것을 보인다. 거절된 키는 지금처럼 키 화면으로 간다([design.md](../design.md))
- 펫과 캐시를 모두 못 받았어도 장비 탭에서 받아 둔 장비가 있으면 그것으로 그린다

## 다른 탭과 함께 만지는 파일

받기, 일부 실패, 안내 문구, 개요 다시 그리기, 탭 줄은 [common.md](common.md)에 있다. 이 탭이 더하는 것만 적는다.

**`character.js`** 개요의 `extras` 에 `pet-equipment`, `cashitem-equipment` 를, `PAGES` 에 아래를 더한다. 장비 탭과 `item-equipment` 를 함께 쓰므로 어느 쪽에서 새로 받아도 다른 쪽을 열 때 조각만 다시 받는다.

```js
    expiration: {
        calls: ["item-equipment", "pet-equipment", "cashitem-equipment"],
        optional: ["item-equipment", "pet-equipment", "cashitem-equipment"],
    },
```

**개요** `/fragments/overview` 가 펫과 캐시도 받고, `OverviewPage` 가 셋을 `ExpirationItem.Collect` 로 모아 `DiagnosticItem.Evaluate` 에 넘긴다.

**배지** 개요와 만료 조각의 뿌리에 `data-urgent` 를 두고, 있으면 `show` 가 `view.urgent` 에 적는다. `update` 가 그것으로 만료 탭의 배지를 바꾸므로(`showUrgent`), `show` 뒤에는 `update` 를 부른다. 장비 조각에는 두지 않는다. 장비만 센 수로 줄어들기 때문이다. 0 이면 숨기고, 다른 캐릭터를 열거나 닫을 때도 숨긴다. 모양은 `CharacterView.axaml` 의 `Border.badge` 이고 탭이 그림만 남으면 그림의 오른쪽 위로 간다(위에서 1, 그림 밖으로 5). 탭의 여백이 6 이라 `overflow: hidden` 에 잘리지 않고, 여백까지 4 로 줄인 때만 1 이 잘린다. 창 없는 Chrome 에서 봤다.

**`Home.razor`** `Pages` 의 기록과 일정 사이(아직 없으면 그 차례의 자리)에 만료(문구는 [common.md](common.md) 4절의 표)를 더한다. 만료 탭의 버튼 끝에 `hidden` 인 배지를 둔다.

**`MapleDock.Web.csproj`** `DesktopAsset` 에 `Menu/expiration.png` 를 더한다. `Assets` 는 폴더째 들어가 있어 `Dockerfile.dockerignore` 와 `web.yml` 은 그대로다.

**문서** [design.md](../design.md) 의 웹 절에서 "탭은 개요와 장비뿐이다"를 고친다.

## 360px

- 480px 아래에서는 급한 수를 버튼의 아랫줄로 내린다. 옆에 두면 버튼이 두 줄이 되고, 글자를 키우면 서로 겹친다. 창 없는 Chrome 에서 360 과 320 폭 모두 버튼 넷이 한 줄에 들어갔다(2026-12-26)
- 날짜 옆에서 이름이 쓸 폭이 100 안팎이라 480px 아래에서는 이름을 줄바꿈한다. 이름을 다시 볼 곳이 없기 때문이다
- 이름이 77px(5.5em)을 얻지 못하면 날짜를 이름 아래로 내린다. 날짜의 폭이 줄마다 달라(1월 1일, 12월 29일) 5em 으로 잡으면 320px 에서 줄마다 자리가 갈린다. 320px 에서는 모두 아래, 360px 에서는 모두 옆이다. 360px 에서 글자만 130% 로 키우면 날짜가 긴 줄만 내려가고, 150% 부터는 모두 내려간다(2026-12-26, 창 없는 Chrome 의 `text-size-adjust`)
- 탭 줄은 탭 셋과 배지만으로 360px 이 꽉 찬다. 공용의 탭 줄 셈에 배지의 폭(`TabBarFit.cs` 의 `Badge`)을 더한다

## 접근성

- 거르는 버튼은 `role="group"`(이름 "종류") 안의 `aria-pressed` 버튼이다. 누른 뒤 초점은 버튼에 남는다
- 목록은 `ul`/`li`, 그림은 `alt=""`. 급한 정도는 색만이 아니라 글자(만료됨, 오늘 만료, D-N)로도 있다
- 배지가 있으면 탭의 이름은 "만료, 곧 만료 3건"이다. 데스크톱의 `AccessibleName` 과 같다

## 시험

`ExpirationTests.cs`. 자료는 본문에 지어내 적고, 날짜는 지금의 한국 날짜에서 센다.

1. 장비·펫·펫 장비·캐시·캐시 옵션이 만료된 것부터 남은 기간 순으로 나온다. 이름과 둘째 줄
2. 남은 날 −1, 0, 1, 7, 8, 30, 31 과 `expired` 의 글자와 색, 급한 수 셋(0 이면 없음), `data-urgent`
3. `2030-01-02T00:30+09:00` 이 "2030년 1월 2일 00:30"으로 나온다. CI 는 UTC 라 서버 시간대로 세면 여기서 깨진다
4. 종류별 수. 칭호와 칭호 옵션은 장비에 든다. 적용 중인 것과 프리셋에 같은 장비나 캐시가 있으면 한 번만
5. 0개일 때의 두 안내
6. 장비가 `{}`, 펫과 캐시도 `{}` 이면 200, `data-unreadable="item-equipment"`, "기간제 항목이 없습니다"
7. `basic` 이 없으면 400, 펫만 있어도 200, 항목 500개는 200, 501개는 413
8. 개요에 펫만 넘겨도 "만료된 아이템 N개"와 `data-urgent` 가 있다
9. 이름의 HTML 은 글자로 나오고, 넥슨이 아닌 그림 주소는 그리지 않는다

`WebTests.cs` 에서는 지문 붙은 주소의 이름 목록에 `expiration` 을, `조각에_스타일과_스크립트를_적지_않는다` 에 이 조각을 더한다.

브라우저에서 볼 것:

- 넥슨 호출 수: 처음 3건, 장비 탭 뒤 2건, 15분 뒤의 새로고침 3건, 종류 고르기 0건
- 하나만 `OPENAPI00009` 일 때, 429 일 때, 끊겼을 때. 다시 열면 못 받은 것만 받는지
- 우리 서버만 끊겼다가 다시 열 때 넥슨 호출 0건
- 장비 탭에서 새로고침한 뒤 만료 탭이 새 값인지
- 만료 탭을 본 뒤 장비 탭을 새로고침해도 배지와 개요의 점검에서 펫과 캐시가 빠지지 않는지
- 목록을 내려 본 뒤 새로고침해 0개가 될 때
- 배지의 모양과 화면 읽기 이름

## 데스크톱과 다른 점

- 배지는 장비나 만료 탭을 연 뒤에 뜬다. 데스크톱은 캐릭터를 열 때 장비까지 받는다. 웹은 배지 때문에 캐릭터마다 넥슨을 더 부르지 않는다
- 처음 받는 동안 배너와 경험치 바가 없고, 장비를 이미 받았어도 그 항목을 먼저 보이지 않는다. 화면을 서버가 한 번에 그린다
- 480px 아래에서 긴 이름이 줄을 바꾸고, 급한 수와(자리가 없으면) 날짜가 아랫줄로 간다. 데스크톱은 말줄임하고 옆에 둔다

D-N 과 배지는 그린 때의 값이다. 켜 둔 채 자정을 넘기면 만료나 개요를 열거나 창으로 돌아올 때 다시 그린다(`character.js` 의 `countsDays`). 넥슨은 부르지 않는다. 데스크톱은 탭을 바꾸거나 창으로 돌아올 때와 10분마다 하는 확인에서, 날이 바뀌었으면 다시 센다(`CharacterModel` 의 `Recount`). 보고 있던 만료 탭은 새로 만들어져 고른 종류가 전체로 돌아간다.

## 확인하지 못한 것

- 실제 응답으로는 보지 않았다. 오래 접속하지 않은 캐릭터의 장비가 어떤 모양으로 오는지도 모른다
- 캐시 응답의 크기. 지어낸 자료로는 약 215KB, 묶음 1,440개라 장비(약 250KB, 700개)와 함께 보내도 상한의 절반 아래다(추측)
- 아이콘이 든 화면을 데스크톱과 나란히 견주지 않았다
