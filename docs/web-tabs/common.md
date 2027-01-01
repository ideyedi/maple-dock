# 공용 변경

탭을 나눠 만들기 전에 한 사람이 한 PR 로 넣는 것이다. 이름과 모양은 여기 적은 것 하나로 하고, 탭 문서는 이것이 있다고 보고 적었다. 2026-12-24 의 `web/`(개요, 장비)을 기준으로 했다. 코드와 어긋나면 코드가 맞다.

2절부터 7절까지는 넣었고 `nexon.test.mjs`, `FragmentTests` 를 잇는 시험들, 가짜 넥슨을 둔 `e2e.mjs` 가 본다. 9절은 하루 횟수만 빼고 강화 통계와 함께 넣었다.

이미 있어 더하지 않는 것: 호출의 차례와 간격(세 건까지 바로, 그 뒤 230ms, 1150ms 에 다섯 건), 호출량 초과 때 1초 미루고 한 번 다시 부르기(`isOverLimit`), 아직 보내지 않은 것만 그만두기(`callNexon` 의 `stopping`), 본 캐릭터를 다섯 명까지 남겨 두기(`seen`), `.choice`, `node --test MapleDock.Web.Tests/*.test.mjs`, `Assets` 폴더 전체의 연결 허용(`Dockerfile.dockerignore`).

## 1. 정한 것

| 무엇 | 정한 것 | 까닭 |
|---|---|---|
| 여러 건 받기 | `receiveEach`. 제한기가 보내 주는 대로 부르고, 결과는 부른 차례로 하나씩 쓴다. 계속해도 소용없는 오류면 아직 보내지 않은 것을 그만둔다 | 사용자가 넥슨에서 받는 시간이 느리다고 해 PM 이 정했다(12-24). 앞의 응답을 기다리면 그만큼 늦어진다. 데스크톱의 `RefreshEachAsync` 는 기다린다. 멈출 때 오는 중이던 것은 버리지 않고, 스킬도 같은 것을 쓴다 |
| 그 자료만의 오류 | `Failure` 의 `isLimited` | Core 의 `IsLimitedToResource` 와 같은 뜻이다. 나머지를 마저 받을지를 이것 하나로 가린다 |
| 받은 응답 | `responses[이름] = { body, time }`. `body` 는 응답 원문, `time` 은 `Date` | 조회 시각, 15분 규칙, 보스컷의 시각이 모두 응답마다 다르다 |
| 15분 규칙 | 새로고침도 15분이 안 된 것은 다시 부르지 않는다. 키 없이 볼 때는 10분이다. 모든 탭이 같고 `isRecent` 하나를 쓴다. 부를 것이 없었으면 5초 동안 알린다 | 데스크톱의 규칙과 문구다. 서버 값도 평균 15분마다 바뀌고, 하루 1,000건을 아낀다 |
| 빠진 응답 | 서버가 풀지 못한 이름을 조각 뿌리의 `data-unreadable` 에 공백으로 이어 적는다. 브라우저는 앞서 받은 값이 있으면 그것으로 다시 그리고, 없으면 받지 않은 것으로 친다 | 하나 때문에 조각 전체를 버리지 않는다. 풀리지 않는 응답은 저장하지 않는 데스크톱과 같다 |
| 우리 서버가 그리지 못했을 때 | 받은 응답을 남기고 다시 열 때 그리기만 한다. 400·413 이면 남기지 않는다 | 우리 쪽 사정으로 넥슨을 또 부르지 않는다. 풀리지 않는 것을 남기면 다시 열어도 계속 400 이다 |
| 개요 다시 그리기 | 개요가 쓰는 응답이 새로 오면 뒤에서 `/fragments/overview` 를 한 번 부른다. 장비 조각에 개요를 넣던 것은 없앤다 | 탭마다 개요를 함께 돌려주면 큰 장비 응답을 매번 다시 올려야 한다 |
| 안내 문구 | 탭 버튼의 `data-loading`, `data-empty` | `update` 가 이미 탭 버튼을 돌며 고른 것을 가린다 |
| 항목 수의 상한 | 칸이나 카드로 그리는 것(장비, 심볼, HEXA)은 `MaxItems` 300, 스킬은 모두 합쳐 `MaxSkills` 600, 한 줄씩인 것(만료, 일정)과 세팅의 줄은 `MaxRows` 500, 유니온의 줄은 `MaxUnionRows` 2,000, 캐릭터 목록은 계정을 합쳐 `MaxCharacters` 3,000. 넘으면 413 이고, 유니온 공격대 때문이면 그것만 `data-unreadable` 에 넣고 나머지를 그린다 | 빈 항목으로 채운 본문이 수 MB 의 HTML 이 되는 것을 막는다. 탭마다 다른 수를 두지 않는다. 캐릭터 목록은 수만 막아서는 모자라 한 번에 하나씩 그린다. 힙 384MB, CPU 하나로 묶은 서버(Mac)에 긴 이름으로 채운 1MiB 본문을 넷씩 160건 보내면 2,500명에서도 500 이 나왔고, 고친 뒤 3,000명은 모두 200 이고 메모리는 최대 434MB 였다 |
| 막대 | 값을 보이는 막대는 `Gauge.razor`(SVG). 받는 중의 진행은 `<progress>` | 앞은 곁에 같은 글자가 있어 화면 읽기에 숨긴다. 뒤는 이름과 값을 브라우저가 읽어 준다. 둘 다 `style` 속성이 필요 없다 |

## 2. `nexon.js` 와 `fragments.js`

`nexon.js`

- `Failure` 에 `isLimited` 를 더한다. `OPENAPI00004`, `OPENAPI00009` 에 켠다.
- 200 인데 JSON 객체가 아닌 본문(`null`, 목록, 깨진 것)은 `isLimited` 인 "응답을 해석하지 못했습니다."로 던진다. 그대로 이어 붙이면 요청 본문 전체가 깨진다.
- `date` 없는 `character/basic` 의 `character_name` 이 null 이면 `isLimited` 인 "오래 접속하지 않아 넥슨에 정보가 없는 캐릭터입니다."로 던진다. 데스크톱의 `ErrorMessage.cs` 와 같은 문구다. 카드의 그림 채우기는 이것을 건너뛰어 카드의 이름과 레벨을 지우지 않는다.
- 한 호출은 보낸 뒤 15초에서 끊는다. 데스크톱과 같은 시간이다. 결과를 차례로 쓰므로, 끝내 오지 않는 응답 하나가 뒤의 탭까지 막는다. 17.4 전의 Safari 에 없는 `AbortSignal.any` 는 쓰지 않는다. `fetchText` 에 `AbortController` 를 두고 `signal` 의 `abort` 와 `setTimeout` 이 그것을 끊게 하고, 끝나면 둘 다 뗀다. 우리 서버의 조각(`fragments.js`)도 이것으로 받고 28초에서 끊는다.

```js
/** 서버 데이터는 평균 15분 뒤에 반영된다. 그 안에 다시 불러도 같은 값이 온다. */
const UPDATE_INTERVAL = 15 * 60 * 1000;

export const isRecent = (time, now = Date.now()) => Math.abs(now - time) < UPDATE_INTERVAL;

/**
 * 한꺼번에 부르고(보내는 때는 callNexon 이 정한다) 결과는 names 의 차례로 하나씩 take 에 넘긴다.
 * 그 자료만의 오류면 나머지를 마저 받는다. 계속해도 소용없는 오류면 아직 보내지 않은 것을 그만두고, 보낸 것까지만 받는다.
 * take 가 그런 오류를 내면 남은 결과는 넘기지 않지만, 보낸 것이 모두 올 때까지는 기다린다.
 * take 가 돌려준 것과 오류를 함께 돌려준다.
 */
export async function receiveEach(names, call, take = (name, result) => result) {
    const stopping = new AbortController();
    const received = {};
    let failure;
    const fail = error => {
        // 멈춘 뒤의 오류는 멈춰서 난 것이거나 같은 까닭이다.
        if (stopping.signal.aborted) return;
        if (error.isLimited) {
            failure ??= error;
        } else {
            failure = error;
            stopping.abort();
        }
    };
    // 차례가 오기 전에 난 오류도 바로 나머지를 멈춘다.
    const calls = names.map(name => call(name, stopping.signal).then(result => ({ result }), fail));
    for (const [index, name] of names.entries()) {
        const answer = await calls[index];
        if (!answer) continue;
        try {
            received[name] = await take(name, answer.result);
        } catch (error) {
            fail(error);
            if (error.isLimited) continue;
            await Promise.all(calls);
            break;
        }
    }
    return { received, failure };
}
```

- `call(name, stopping)` 은 `stopping` 을 `callNexon(주소, signal, { stopping })` 에 넘긴다. 넘기지 않으면 멈춘 뒤에도 남은 호출이 나간다.
- `take` 는 앞의 것이 끝난 뒤에 다음을 부른다. 스킬이 묶음을 정한 차례로 그리고, 우리 서버에 한 번에 하나씩만 보낸다.
- 호출량 초과로 다시 부르는 호출은 뒤에 부른 것보다 앞에 선다(`callNexon`). 양보하는 호출(`isYielding`)만은 양보하지 않는 것보다 늘 뒤다. 하루 한도를 다 썼으면 그 한 번으로 드러나 나머지 열 건 남짓을 헛되이 보내지 않는다.
- 스킬 12건은 0, 0, 0, 230, 460, 1150ms 에 나가고 그 뒤는 230ms 씩이다. 마지막은 2,530ms 로 처음부터 고르게 보낸 것과 같다.

`fragments.js`: 400 과 413 만 `isLimited` 인 "응답을 해석하지 못했습니다."로 하고, 나머지는 "화면을 그리지 못했습니다. 잠시 뒤 다시 시도해 주세요."로 한다. 지금은 500 아래가 모두 앞의 문구라 실행 환경이 주는 429 도 여기 걸린다.

## 3. `character.js`

코드는 `wwwroot/character.js` 에 있다. 새 탭을 붙일 때 알아야 할 것만 적는다.

- **`PAGES`**: 탭마다 `calls`(그 탭이 받는 것, 부르는 차례), `optional`(그 가운데 없어도 그리는 것), `extras`(다른 탭에서 받아 두었으면 함께 보내는 것), `dated`(조회 시각을 셀 것. 없으면 `calls`), `countsDays`(남은 날을 세어 날이 바뀌면 다시 그리는 것)를 둔다. 기본 정보는 배너와 경험치 바가 쓰므로 적지 않아도 받고 보낸다.
- **`responses`, `drawn`**: 받은 것은 `responses[이름] = { body, time }`, 탭을 그릴 때 쓴 것은 `drawn[탭]` 이다. 같은 것인지로 견주므로 고치지 않고 새로 만들어 바꾼다.
- **`wantedOf`**: 지금 넥슨에서 받을 이름이다. 새로고침이면 15분이 지난 것, 일정을 저절로 받을 때는 `dueResponses` 가 준 것, 나머지는 빠진 것이다. 탭이 받는 것(`calls`) 말고 다른 것을 버튼으로 받을 때는 `fetchPage(탭, { isRefresh: true, calls })` 로 넘긴다. 유니온이 이렇게 받는다.
- **`isBehind`**: 받을 것이 있거나, 그릴 때 쓴 것과 달라졌으면 참이다. 부를 것이 없으면 넥슨은 0건이고 조각만 다시 받는다. 만료와 장비처럼 같은 응답을 쓰는 탭이 이렇게 맞춰진다. 기본 정보만 새로 왔으면 다시 그리지 않고 `matchBasic` 이 배너와 경험치 바를 맞춘다. 앞서 받은 것으로 그릴 때는 부르지 않는다. 그 뒤에 불러온 목록의 새 레벨을 되돌리기 때문이다.
- **`receive`**: 받은 것까지 그린 뒤에 오류를 던져 알림 띠에 나오게 한다. 키가 거절됐으면 그리지 않는다.
- **`redraw`**: `data-unreadable` 에 적힌 것은 앞서 받은 값으로 되돌려 다시 그리고, 없으면 받지 않은 것으로 친다. 우리 서버가 끊긴 것이면 받은 것을 둔다. 400·413 이면 두지 않는다.
- **`redrawBehind`**: 개요나 만료를 뒤에서 다시 그린다. 차례(`turn`)에 세우지 않고, 그사이 더 새 자료로 그린 것이 있으면 버린다. 실패하면 있던 화면을 두고 그 탭을 열 때 다시 그린다.
- **`addressOf(이름, ocid)`**: 넥슨 주소를 만든다. `character/이름` 이 아닌 것(일정, 스킬, 유니온)은 여기에 적는다.
- 스킬은 `receiveSkills` 가 따로 받는다. 껍데기만 `receive` 로 그리고, 나머지는 차례(`turn`) 밖에서 받아 다른 탭을 막지 않는다. 우리 서버가 그리지 못한 응답은 `skills.js` 의 `undrawn` 에 두었다가 넥슨을 부르지 않고 그린다.

`show`

- `.fetched` 는 채우지 않는다. `update` 가 채운다.
- 스크롤 자리는 새 내용에 `.scroll` 이 있을 때만 되돌린다.

`update`

- 패널은 고른 탭이고 내용이 있을 때 보인다. "보일 것이 있는가"와 "다시 받아야 하는가"(`isBehind`)를 나눈다.
- 고른 패널의 `.fetched` 에 받는 중이면 "불러오는 중", 아니면 조회 시각을 적는다. 개요의 것은 배너에 있지 않아 받는 중에도 시각을 둔다. 새로고침 버튼의 툴팁에는 어느 탭이든 받는 중이면 "불러오는 중", 아니면 조회 시각을 적는다. 시각은 `drawn` 에서 그 탭의 `calls` 가운데 가장 오래된 것이다. 적을 것이 없으면 앞의 "·"까지 숨긴다(`.note`).
- `page-loading`, `page-empty` 의 제목을 고른 탭의 `data-loading`, `data-empty` 로 바꾼다. `role=status` 라, 글자가 같으면 다시 쓰지 않는다.
- "연결하지 못했습니다"는 네트워크 오류이고 `view.responses` 가 비었을 때만 보인다(데스크톱의 `HasNothing`).
- 알림 띠에는 오류가 없으면 `view.brief` 를 보인다. `tellNothingNew` 가 거기에 적고 5초 뒤 지운다. 탭을 고르면 둘 다 지운다.

## 4. `Fragments.cs` 와 컴포넌트

- `MaxRows`(500)를 더하고, 다른 파일에서도 쓰게 `RenderAsync`, `Decode`, `DecodeReadable`, `RefuseTooLarge`, `CharacterResponses` 를 `internal` 로 한다.
- `/fragments/equipment` 에서 `Stat` 을 빼고, `EquipmentPage.razor` 의 `Stat` 과 그 안의 `OverviewPage` 를 지운다.
- `/fragments/overview` 는 `basic` 만 꼭 있어야 한다. `stat` 이 없으면 얇은 배너, 안내, 경험치 바를 그리고, 풀리지 않으면 `data-unreadable` 에 적는다. 나머지는 풀리지 않으면 없는 것으로 친다. 이름은 돌려주지 않는다. 그 응답을 받은 탭이 이미 알렸다.

```csharp
/// <summary>풀리지 않으면 이름을 적고 없는 것으로 친다. 이름은 Core 안에서만 보여 따로 받는다.</summary>
internal static T? DecodeReadable<T>(CharacterResource<T> resource, JsonElement? response, string name, List<string> unreadable) where T : class
{
    try
    {
        return DecodeOptional(resource, response);
    }
    catch (JsonException)
    {
        unreadable.Add(name);
        return null;
    }
}
```

조각은 `Unreadable = unreadable.Count > 0 ? string.Join(' ', unreadable) : null` 을 넘겨 뿌리에 `data-unreadable="@Unreadable"` 로 적는다. null 이면 속성이 없다.

`Guide.razor`: 조각 안에도 쓰게 `Id` 를 선택으로 하고 `hidden="@(Id is not null)"` 로 바꾼다. 첫 탭이 쓴다.

`Home.razor`: `Pages` 에 두 칸(`Loading`, `Empty`)을 더해 탭 버튼에 적는다. 차례는 데스크톱과 같다.

| 이름 | 탭 | 받는 중 | 아직 없음 |
|---|---|---|---|
| `overview`, `equipment` | 개요, 장비 | 정보를 불러오는 중 | 아직 불러온 정보가 없습니다 |
| `skills` | 스킬 | 스킬을 불러오는 중 | 아직 불러온 스킬이 없습니다 |
| `symbols` | 심볼 | 심볼을 불러오는 중 | 아직 불러온 심볼이 없습니다 |
| `hexa` | HEXA | HEXA 정보를 불러오는 중 | 아직 불러온 HEXA 정보가 없습니다 |
| `loadout` | 세팅 | 세팅을 불러오는 중 | 아직 불러온 세팅이 없습니다 |
| `growth`, `history` | 성장, 기록 | 정보를 불러오는 중 | 아직 불러온 정보가 없습니다 |
| `expiration` | 만료 | 만료일 정보를 불러오는 중 | 아직 불러온 만료일 정보가 없습니다 |
| `scheduler` | 일정 | 스케줄러 정보를 불러오는 중 | 아직 불러온 스케줄러 정보가 없습니다 |

`Gauge.razor`(새 파일): 높이 6, 모서리 3 의 막대. `PresetPanel.razor` 의 별 분포가 같은 SVG 를 직접 적고 있어 이것으로 바꾼다.

```razor
@using System.Globalization
@* 값은 곁의 글자로도 적혀 있어 화면 읽기에는 숨긴다. *@
<svg class="gauge" width="100%" height="6" aria-hidden="true">
    <rect class="track" width="100%" height="6" rx="3" />
    <rect class="fill" width="@Percent" height="6" rx="3" />
</svg>

@code {
    /// <summary>0부터 1까지. 넘으면 끝에 맞춘다.</summary>
    [Parameter, EditorRequired]
    public required double Value { get; set; }

    private string Percent => (Math.Clamp(Value, 0, 1) * 100).ToString("0.##", CultureInfo.InvariantCulture) + "%";
}
```

브라우저에서 값이 바뀌면 `.fill` 의 `width` 속성을 `setAttribute` 로 고친다.

## 5. `app.css` 와 `character.css`

캐릭터 목록 없이도 보이는 화면(키, 안내, 소식, 강화 통계, 매물 추옵 계산, 고지)과 함께 쓰는 모양은 `app.css` 에, 목록이 와야 보이는 화면(고르기, 캐릭터의 탭, 주간 보스, 허수딜 기록)의 모양은 `character.css` 에 둔다. `character.css` 는 `character-loader.js` 가 닉네임을 넣는 동안이나 목록과 함께 받고, 다 받은 뒤에 그 화면을 연다.

```css
/* 여럿 가운데 하나를 고르는 .choice 의 줄 */
.choices { display: flex; flex-wrap: wrap; gap: 4px; }
.gauge { display: block; }
.gauge .track { fill: var(--line); }
```

- `.presets` 를 `.choices` 로, `.range .track` 을 `.gauge .track` 으로 바꾼다. 경험치 바의 `.track`(`--raised`)은 그대로다.
- 이미 쓰는 이름이 많다: `.grade`(잠재능력 등급의 색), `.stats`, `.statistics`, `.stars`, `.starforce`, `.range`, `.count`, `.total`, `.detail`, `.option`, `.panels`, `.card`. 탭의 것은 탭 이름을 앞에 붙이거나 `#panel-이름` 아래에 적는다.
- 색은 `:root` 의 변수로만 적고 이름을 `Theme.axaml`, `ThemeBrushes.cs` 와 맞춘다. 데스크톱의 이름에 숫자가 든 것(`Preset2`)이 있어 시험 `색이_데스크톱과_같다` 의 변수 이름을 `[a-z0-9-]+` 로 넓힌다.
- 휴대폰의 것은 그 화면의 모양이 있는 파일의 맨 뒤 묶음 안에 넣는다. 순서로 이기므로 앞에 두면 안 된다.
- `character.css` 는 늘 `app.css` 뒤에 온다. 특이성이 같으면 `app.css` 의 미디어 묶음도 `character.css` 의 규칙에 진다. 그런 규칙은 `character.css` 에 둔다.
- 가로로 든 휴대폰(844×390)에서는 장비와 스킬의 목록이 거의 보이지 않아, 칸 대신 문서를 미는 700px 규칙을 높이 500px 까지의 화면에도 건다. 스크립트에서 같은 것을 가릴 때는 `equipment.js` 처럼 `matchMedia("(max-width: 700px), (max-height: 500px)")` 를 쓴다.

## 6. 탭 줄

탭은 여섯이고(2027-01-02) 구성은 Core 의 `CharacterTabs` 에 있다. 위의 탭(`data-group`)은 묶음이고, 화면(`data-page`)은 그 아래 고르는 줄(`[data-views]`)의 버튼이다. 화면이 하나뿐인 탭은 줄이 없고 탭이 곧 화면이라 `data-page` 도 있다. 받는 동안의 글(`data-loading`, `data-empty`)은 `data-page` 와 같은 버튼에 둔다. 묶음마다 마지막에 본 화면은 `view.lastOf` 에 둔다.

- 묶음의 첫 화면은 탭이 `tab-이름`, 고르는 줄의 버튼이 `view-이름` 이다. 나머지 화면의 버튼은 `tab-이름` 이다. 화살표는 줄마다 따로 돈다
- 좁으면 새로고침의 글자, 탭의 그림 차례로 뺀다. 이름은 늘 보인다. 셈은 `wwwroot/tabs.js` 의 `fit` 이고 화면 없이 시험한다. `ResizeObserver` 로 `.bar` 를 보다가 `data-fit` 에 `action-icons`, `names` 를 적는다. 데스크톱의 `Characters/TabBarFit.cs` 와 같다
- 폭 700px 까지에서는 그림을 빼는 대신 이름을 그림 아래에 적고 탭이 폭을 고루 나눈다. 글자의 폭은 이름이 아니라 탭의 글자 크기로 잰다. 이름은 작아졌다 커졌다 해서 그것으로 재면 줄이는 단계가 오락가락한다
- 배지는 버튼 안의 `.badge` 다. 만료 배지는 장비 탭과 만료 버튼에 함께 켠다. 탭 줄의 것만 폭에 센다. 보이거나 숨긴 뒤에는 `fitTabs()` 를 부른다

## 7. 시험

- `WebTests` 의 `client`, `Cancellation`, `Fixture`, `Responses`, `Values`, `Post`, `InlineCode` 를 탭의 시험 파일이 함께 쓰게 밑 클래스 `FragmentTests` 로 옮긴다. `Responses` 는 이름과 응답의 쌍을 받게 한다.
- `장비를_그리고_개요를_받았으면_함께_고친다` 를 장비와 개요로 나눈다. 풀리지 않는 장비를 보낸 개요는 200 이다.
- `nexon.test.mjs`: 객체가 아닌 200, 15초 제한, `fragments.js` 의 28초 제한과 400·413 과 429 의 문구.
- `nexon.test.mjs`: `receiveEach` 의 차례, 이어 받기, 멈춤(아직 보내지 않은 것은 나가지 않고 보낸 것은 남는다), `isRecent` 의 경계.

가짜 넥슨을 둔 브라우저로 보는 것(`e2e.mjs`). 새 탭의 응답은 `e2e-samples.mjs` 에 더한다. 시계는 `later(분)` 으로 돌린다:

- 개요 2건, 장비 1건. 다시 오가도 늘지 않고, 15분 안의 새로고침은 0건과 알림
- 장비를 받은 뒤 개요의 점검과 요약이 바뀌어 있다. 우리 서버로 가는 본문에 키와 `ocid` 가 없다
- 우리 서버만 끊겼다가 다시 열 때 넥슨 0건
- 받는 중에 캐릭터를 바꾸거나 키를 지우면 늦게 온 것이 붙지 않는다

## 8. 탭마다 더하는 것

서로 겹치는 파일이다. 나란히 만들면 뒤에 병합하는 쪽이 맞춘다. 모든 화면이 Core 의 `CharacterTabs`, `Home.razor` 의 `Guides`, `character.js` 의 `PAGES`, `MapleDock.Web.csproj` 의 메뉴 그림, `WebTests.cs` 의 지문 시험(이름 목록)과 `조각에_스타일과_스크립트를_적지_않는다` 에 제 것을 더한다. 새 모듈은 `character.js` 나 `enhancement.js` 가 부르면 저절로 나중에 받고, 그 탭만 쓰는 큰 것은 `growth.js` 처럼 탭을 열 때 `import()` 로 받는다. `Home.razor` 의 `Modules` 에는 `app.js` 가 처음부터 쓰는 것만 적는다.

| 탭 | `PAGES` | 개요의 `extras` | 연결하는 앱의 파일 | 그 밖 |
|---|---|---|---|---|
| 심볼 | `calls: ["symbol-equipment"]` | `symbol-equipment` | `Hexa/SymbolsModel.cs` | |
| HEXA | `calls`, `optional` 모두 `["hexamatrix", "hexamatrix-stat"]` | `hexamatrix` | | |
| 세팅 | `calls`, `optional` 모두 `["hyper-stat", "ability", "set-effect"]`, `extras` 는 버튼을 눌러 받는 유니온 넷(`union.js` 의 `UNION`) | | | 일정의 `extras` 에 `ability` |
| 만료 | `calls`, `optional` 모두 `["item-equipment", "pet-equipment", "cashitem-equipment"]` | `pet-equipment`, `cashitem-equipment` | | 탭의 배지 |
| 일정 | `calls: ["basic", "scheduler", "stat"]`, `optional: ["stat"]`, `extras: ["ability", "item-equipment"]` | `scheduler`(오늘 받은 것만) | | CSP, 고지, 저절로 다시 받기 |
| 스킬 | `calls: ["basic"]`(껍데기에 드는 것). 받기는 `skills.js` | | | |
| 성장, 기록 | `calls: ["basic", "days"]`, `["basic", "records"]`. 뒤의 것은 넥슨이 아니라 `records.js` 가 읽은 날짜별 기록 | | `Growth/HistoryRange.cs`, `Growth/PresetPowerText.cs`, `Shared/GameDateText.cs`, `History/HistoryText.cs` | `app.js` 의 키 지우기 |
| 강화 통계 | 탭이 아니다 | | | `app.js`, `picker.js` |
| 소식 | 탭이 아니다 | | | `app.js` 의 `toolScreens` |
| 캐릭터 비교 | 탭이 아니다. 캐릭터 화면과 받은 기본 정보, 스탯, 장비, HEXA 를 서로 쓴다 | | | `app.js` 의 `toolScreens`, `picker.js`, `character.js` |
| 매물 추옵 계산 | 탭이 아니다 | | | `app.js` 의 `toolScreens`, `picker.js` |
| 허수딜 기록 | 탭이 아니다. 개요와 받은 스탯을, 장비·만료 탭과 받은 장비를, 일정 탭과 켠 물약을 나눠 쓴다 | | | `app.js` 의 `toolScreens`, `picker.js`, `character.js`, `scheduler.js` |
| 주간 보스 | 탭이 아니다. 일정 탭과 받은 일정을 서로 쓴다 | | | `app.js` 의 `toolScreens`, `picker.js`, `choices.js` |

- `PAGES` 에서 빠지면 `close` 가 그 패널을 비우지 않아 앞 캐릭터의 것이 남는다.
- 연결하는 `.cs` 는 `MapleDock.Web.csproj`, `web/Dockerfile.dockerignore` 에 함께 적는다. 시험만 읽는 파일(강화 통계의 `Enhancement/EnhancementView.axaml`, 기록의 `History/HistoryModel.cs`·`HistoryView.axaml`, 이날 보기의 `Characters/CharacterModel.cs`)은 `MapleDock.Web.Tests.csproj` 에만 적는다. 일정의 `Shared/BossArt.cs` 는 `faces.test.mjs` 가 바로 읽어 어디에도 적지 않는다.
- 개요에 쓰는 응답을 더하는 탭은 `CharacterResponses`, `/fragments/overview`, `OverviewPage.razor` 의 `DiagnosticItem.Evaluate`·`CharacterSummaryText.Make` 에 넘기는 값도 고친다. 받지 않은 것(장비·펫·캐시·심볼·HEXA·오늘 일정)의 이름은 `DiagnosticItem.Missing` 이 고른다.
- CSP 를 고치는 것은 일정뿐이다. 보스 얼굴을 자르려고 `connect-src` 에 `https://lwi.nexon.com` 을 더한다.

## 9. 성장·기록과 강화 통계가 함께 쓰는 것

모두 들어 있다.

- **`callNexon(path, signal, { isBackground })`**: 뒤에서 여러 건을 받을 때다. 네트워크 오류, 호출량 초과, 까닭을 모르는 5xx 에 2초, 10초 뒤 두 번까지 다시 부른다(데스크톱의 `CallPriority.Background`). 이것을 가리려고 `Failure` 에 `isTransient` 를 둔다. `isBackground` 가 아닌 호출은 지금처럼 호출량 초과만 한 번 다시 부른다. 멈췄는지는 오류가 아니라 `signal.aborted` 로 본다. 보낸 것이 끊기면 네트워크 오류로 온다.
- **수백 건을 받을 때의 간격**: 따로 할 것이 없다. 처음 다섯 건을 앞당겨 보낸 뒤에는 1150ms 안에 늘 다섯 건이 차 있어 저절로 230ms 씩이다. `receiveEach` 에 수백 건을 한꺼번에 넘기지 않고 하루치(3건)씩 부른다. 뒤에서 하는 호출은 다른 탭의 것에 양보하지만 스킬과는 부른 차례라, 한꺼번에 넘기면 스킬이 끝까지 기다린다.
- **하루 횟수**: `nexon.js` 가 모든 호출을 `localStorage` 의 `calls` 에 세고, `isBackground` 인 호출만 970건에서 막는다(`isDailyLimit`). 횟수는 키마다 세고, 넘칠 것은 누르기 전에 `limitText` 로 알린다. 성장과 강화 통계가 함께 멈춘다([history.md](history.md)).
- **`<progress>` 의 모양**: 160×8, 바탕 `--line`, 채움 `--maple`. `app.css` 에 한 번만 적는다.
- **`--preset2`**, 그림 `Empty/history.webp`(`empty/history.webp`)

## 10. 문서

- [design.md](../design.md) 의 웹 절: 탭이 생기면 "데스크톱과 다른 곳"의 첫 줄을 고친다.
- [status.md](../status.md) 의 "앱을 맡은 쪽에": 연결한 파일과 그림, 옮겨 적은 규칙(`Characters/TabBarFit.cs` 와 탭마다의 것)을 더한다.
- `web/README.md` 의 첫 문장: 탭 목록.
