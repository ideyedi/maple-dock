# 성장 · 기록 탭

웹의 성장 탭과 기록 탭 문서다. 성장은 만들었고 기록은 아직이다. 화면, 문구, 규칙은 데스크톱(`windows/`)이 기준이고, 2026-12-24 의 `main` 과 대조했다. 데스크톱의 화면은 `Growth/GrowthView.axaml`, `Growth/LineChart.cs`, `History/HistoryView.axaml` 이고 여기에는 그 파일만 봐서는 알기 어려운 것을 적는다. 앞에 폴더가 없는 화면 파일은 `windows/MapleDock.App`, 저장과 셈은 `windows/MapleDock.Core`, `Components`·`wwwroot`·`Fragments.cs` 는 `web/MapleDock.Web` 아래다.

성장은 지어낸 자료와 가짜 넥슨 서버로만 돌려 봤고 실제 넥슨 API 는 부르지 않았다. 기록의 묶기(`pack`)와 `/fragments/history` 는 설계만 있다. 성장에 관한 글이 코드와 어긋나면 코드가 맞다. 재지 않은 것은 "추측"이라고 적고 끝에 모았다. 다른 탭과 함께 쓰는 것은 [common.md](common.md)에 있고 먼저 들어가 있다고 본다.

## 먼저 정할 것

**성장은 아래의 권한 대로 만들었고 사용자의 확인을 기다린다(2026-12-25).** 답이 다르면 고칠 곳은 `days.js`, `app.js` 의 키 지우기, `Home.razor` 의 문구다.

1. **날짜별 기록을 방문자의 브라우저(IndexedDB)에 30일까지 둘까?** 지금 원칙은 받은 캐릭터 자료를 어디에도 저장하지 않는 것이라, 정하면 [plan.md](../plan.md)의 "결정 사항"에 적는다. **두기를 권한다.** 두지 않으면 창을 닫거나 새로고침할 때마다 90일에 270건, 1분 남짓을 다시 쓰고, 1년과 전체는 하루 한도 때문에 끝까지 채울 수 없다.
2. **`키 지우기` 를 누르면 받은 기록도 함께 지울까?** **지우기를 권한다.** 데스크톱은 키를 지워도 기록을 남기지만, 웹은 함께 쓰는 컴퓨터일 수 있고 키를 지운 뒤에는 기록을 지울 버튼이 없다. 대신 다시 보려면 90일에 270건이 든다.

저장하지 않기로 하면 `days.js` 가 메모리에만 담게 하고 `dropExpired`, `clearDays`, 키 안내에 더한 문장을 뺀다. 화면과 규칙은 같다. 1번의 답은 강화 통계의 이력을 어디에 둘지에도 걸린다.

웹에만 있는 문구 셋도 확인이 필요하다.

- 키 안내에 더한 문장: `성장 탭에서 받은 날짜별 기록은 이 브라우저에만 30일까지 두고, 키 지우기를 누르면 함께 지웁니다.` 기록 탭이 생기면 `성장·기록 탭` 으로 고친다
- 저장소를 열 수 없을 때: `이 브라우저에 기록을 저장하지 못했습니다. 창을 닫으면 사라집니다.`
- 보낼 수 있는 크기를 넘을 때: `기록이 많아 최근 N일만 보입니다.` 기록 탭에서만 쓴다. 성장은 전체 기간도 상한 안이라 넣지 않았다
- 키를 지웠는데 기록을 지우지 못했을 때(만들면서 더했다): `날짜별 기록을 지우지 못했습니다. 키를 다시 넣고 한 번 더 지워 주세요.`

고르지 않은 안:

- **`sessionStorage` 에만 두고 짧게 받기:** 기기에 남지 않지만 날마다 다시 받아야 하고, 긴 기간은 며칠 간격으로만 보인다.
- **매주 하루씩 드문드문 받기:** 첫 화면은 가장 빠르다. 그러나 최고 전투력, 하루 성장량, 기간 합계의 뜻이 데스크톱과 달라진다.
- **탭을 열면 저절로 받기:** 지금 데스크톱은 버튼으로만 받는다. 앱이 "최근 일주일 자동 채우기"([status.md](../status.md)의 앱 쪽 할 일)를 넣으면 같은 규칙으로 웹에도 넣는다.

## 프리셋별로 나누기 (2026-12-24 결정)

성장의 전투력을 장비 프리셋마다 따로 보인다. 데스크톱과 웹이 같고, 규칙은 Core 에 한 번만 둔다. 데스크톱에는 넣었다. 호출은 늘지 않는다. 날마다 적용 중이던 프리셋 번호와 세 프리셋의 장비를 이미 받고 있다.

- **전투력은 그 프리셋을 적용해 둔 날의 값만 쓴다.** 넥슨의 `stat` 은 적용 중인 상태의 값 하나만 준다. 적용하지 않은 프리셋의 전투력은 어림해 채우지 않는다.
- **선은 프리셋마다 따로 긋는다.** 한 선으로 이으면 프리셋을 바꾼 날이 성장처럼 보인다. 같은 프리셋의 앞 기록과 이어, 1 → 2 → 1 로 돌아온 날은 앞의 1 과 견준다.
- **고르는 칸은 `전체`, `프리셋 1~3` 이고 처음은 `전체` 다.** 기록이 있는 프리셋만 두고, 하나뿐이면 칸을 두지 않는다. 고르면 요약(처음 → 끝, 최고)도 그 프리셋의 것이다. `전체` 에서 둘 이상이면 요약을 프리셋마다 한 줄씩 적는다. 서로 다른 프리셋의 처음과 끝은 견주지 않는다.
- **프리셋 번호가 비어 온 날은 어느 선에도 넣지 않고** 점만 둔다.
- **레벨, 경험치, 하루 성장량은 나누지 않는다.** 프리셋과 관계가 없다.
- **기록 탭도 같은 칸을 쓴다.** 장비가 바뀐 것은 적용하지 않은 프리셋의 것까지 안다.

정한 것에 없어 만들면서 고른 것. 웹도 같게 한다.

- **프리셋을 바꿨다 돌아온 날의 심볼·HEXA 는 더 받지 않는다.** 호출이 늘지 않게 하려는 것이다. 프리셋을 날마다 바꾸면 거의 모든 날이 들어 하루 3건씩 는다. 이미 받아 둔 것이 두 날 모두 있으면 견주고, 하루라도 받지 않았으면 원인에서 빠질 수 있다고 그런 날의 수와 함께 알린다. 심볼은 200, HEXA 는 260 레벨부터 센다.
- **돌아온 날의 까닭은 견준 두 날 사이에 바뀐 것 모두다.** 다른 프리셋을 쓰는 동안 바꾼 장비도 든다. 어느 날과 견주었는지 그 줄에 적는다(`전투력은 26.12.11 기록과 비교`).
- **기록에서 프리셋을 고르면** 그 프리셋을 적용한 날과, 적용하지 않았어도 그 프리셋의 장비가 바뀐 날을 보인다. 뒤의 날은 전투력을 비우고 `프리셋 1 적용 중` 처럼 적는다.
- **칸은 보고 있는 기간에 전투력이 있는 프리셋으로 만든다.** 기간을 바꿔 고른 프리셋의 기록이 없어지면 `전체` 로 돌아간다. 성장과 기록은 따로 고른다.
- **`가장 크게 오른 날` 은 `전체` 에서 프리셋을 가리지 않고 셋이고**, 앞에 `프리셋 2 · ` 를 붙인다.
- 번호가 비어 온 날은 `프리셋 모름` 과 날수로 한 줄 적는다. 그 점은 솎지 않는다.

| 쓰는 것 | 하는 일 |
|---|---|
| `PresetPower.From`, `Unknown`, `Choices` | 프리셋마다의 선(처음, 끝, 최고), 번호를 모르는 날, 고르는 칸에 둘 번호(하나뿐이면 비어 있다) |
| `DayLog.PowerSince`, `Gain`, `SkipsForPower`, `MissesDetail` | 전투력을 견준 날, 달라진 전투력, 바로 앞이 아닌 기록과 견주었는지, 견준 두 날 가운데 심볼·HEXA 를 받지 않은 날이 있는지 |
| `DayLog.ForPreset(logs, preset)` | 고른 프리셋의 날만 |
| `Growth/PresetPowerText.cs` | 성장의 요약 줄. 웹이 연결해 쓴다 |

한계: 번호는 장비 프리셋의 것이다. 어빌리티와 하이퍼스탯에도 프리셋이 따로 있어, 장비 프리셋이 같아도 그것을 바꾸면 전투력이 달라진다. 어빌리티와 하이퍼스탯까지 받으면 하루에 2건씩 늘어 넣지 않는다.

근거: 받아 둔 두 캐릭터의 63일에서 확인했다. 한 명은 57일 내내 같은 프리셋이고, 다른 한 명은 6일 가운데 한 번 바꿨다. 사람이 적어 얼마나 자주 바꾸는지는 말할 수 없다.

## 차례

1. **재기.** 실제 키로 90일 270건을 이어 받아 429 횟수, 걸린 시간, 넥슨 통계에 잡힌 건수, 접속하지 않은 날의 응답을 본다. 429 가 잦으면 간격부터 늘린다. 수백 건을 이어 받아도 되는지는 아직 아무도 재지 않았다.
2. **성장 탭.** 만들었다. 1번은 하지 않았으니 성장을 알리기 전에 한다. 심볼·HEXA 도 받아 두지만 기록 탭이 생길 때까지 화면에 쓰이지 않는다.
3. **기록 탭.** 쓸 함수와 글은 아래 "앱 쪽에 부탁할 것"에 있다.
4. **이날 보기.** 그날의 3건을 다시 받아 개요와 장비를 그리고 날짜 줄(앞 기록, 날짜, 뒤 기록, `최신 값 보기`)을 둔다. 저장한 줄은 필드를 줄인 것이라 그것으로는 그릴 수 없다. 그때까지 버튼을 그리지 않는다.

## 부르는 API

주소는 `character/<이름>?ocid=…&date=2026-12-23` 이다.

| 언제 | 부르는 것 |
|---|---|
| 탭을 열 때 | `basic`(날짜 없이). 이미 받았으면 0건. 배너, 경험치 바, 생성일에 쓴다 |
| 기록 채우기, 빈 날마다 | `basic`, `stat`, `item-equipment` 3건 |
| 빈 날이 끝난 뒤 | `symbol-equipment`, `hexamatrix`, `hexamatrix-stat`. 전투력이 달라진 날과 그 앞 기록에만 하루 최대 3건 |
| 새로고침 | `basic` 1건. 받은 지 15분이 안 됐으면 0건. 빈 날을 저절로 받지는 않는다 |

간격이 230ms 일 때 보내는 데만 드는 시간이다. 전체는 2023-12-21 부터 2026-12-23 까지다.

| 기간 | 건수 | 시간 |
|---|---|---|
| 30일 | 90 | 21초 |
| 90일(처음 기간) | 270 | 62초 |
| 1년 | 1,095 | 4분 12초, 이틀에 나눔 |
| 전체 1,099일 | 3,297 | 12분 38초, 나흘에 나눔 |

- 심볼·HEXA 는 따로 든다. 90일이 모두 달라졌으면 273건이 더 든다.
- 뒤에서 하는 호출은 하루 970건에서 멈춘다. 30건은 새로고침 몫이다(`CallLimiter` 와 같다).
- 날짜마다 주소가 달라 요청마다 프리플라이트(`OPTIONS`)가 하나 더 나간다. 한도에 드는지는 모른다.

## 저장: `wwwroot/days.js`

저장을 아는 곳은 이 파일뿐이다. 데이터베이스 `maple-dock`, 저장소 `days`, 키 `["label", "date"]`, 색인 `received`. `label` 은 `choices.js` 의 `labelOf(ocid)` 다. `ocid` 와 캐릭터 이름은 넣지 않는다.

```js
{ label, date: "2026-12-23", received: 1798070400000,
  character_level, character_exp_rate,
  final_stat: [{ stat_name: "전투력", stat_value }],
  preset_no, item_equipment_preset_1, item_equipment_preset_2, item_equipment_preset_3,
  // 심볼·HEXA 를 받은 날만
  symbol,                                       // symbol-equipment
  character_hexa_core_equipment,                // hexamatrix
  character_hexa_stat_core, character_hexa_stat_core_2, character_hexa_stat_core_3, character_hexa_stat_core_4, // hexamatrix-stat
  // 서버에 기록이 없는 날
  absent: true }
```

- 필드 이름은 넥슨 그대로 둔다. Core 의 읽는 함수에 그대로 넘기기 위해서다. 목록 속 항목은 아래만 남긴다. 장비 응답 하나가 250KB 에서 29KB 로 준다(시험 자료).
  - 장비: `item_equipment_slot`, `item_name`, `starforce`, `potential_option_grade`, `potential_option_1`~`3`, `additional_potential_option_grade`, `additional_potential_option_1`~`3`
  - 심볼: `symbol_name`, `symbol_level`
  - HEXA 코어: `hexa_core_name`, `hexa_core_level`
  - HEXA 스탯: `main_stat_name`, `main_stat_level`, `sub_stat_name_1`, `sub_stat_level_1`, `sub_stat_name_2`, `sub_stat_level_2`
- `final_stat` 은 전투력만 둔다. 모두 두면 전체 기간의 성장 조각이 2MB 를 넘는다.
- **응답에 없는 필드는 `null` 로 적는다.** 이름이 있으면 받은 것이다. `symbol: null` 은 "받았는데 비었다"라서 다시 부르지 않는다. `Number()` 나 `?? 0` 으로 0 을 만들지 않는다.
- 하루 3건이 모두 와야 한 줄을 쓴다. 심볼·HEXA 는 오는 대로 같은 줄에 더하고 `received` 는 처음 값을 지킨다.
- `absent` 는 `OPENAPI00004`·`00009` 가 온 날이 오늘보다 7일 넘게 앞일 때만 적는다. 이미 받은 날의 심볼·HEXA 에서 그러면 받은 값은 두고 표시만 더한다. 30일 뒤 줄이 사라지면 다시 부르게 되어 데스크톱(`BackfillPlan.cs` 의 `AbsentPeriod`)과 같다.
- 남기는 필드가 바뀌면 데이터베이스 버전을 올리고 `onupgradeneeded` 에서 저장소를 비운다. 줄인 줄에서는 새 값을 되살릴 수 없다. 앱이 소울 잠재능력과 어센틱 스펙트럼을 읽게 되면 필요하다.

| 함수 | 하는 일 |
|---|---|
| `readDays(label)` | 만료된 줄을 거르고, 날짜 형식이 아니거나 목록이어야 할 값이 목록도 null 도 아닌 줄은 버리고 지운다. 깨진 줄 하나 때문에 탭이 계속 400 이 되지 않게 한다 |
| `putDay(day)` | 한 줄을 쓴다 |
| `hasUnsaved()` | 저장하지 못해 메모리에만 있는 줄이 있는지 |
| `dropExpired()` | 30일이 지난 줄을 지운다. `app.js` 가 시작할 때 키가 없어도 부르고 기다리지 않는다 |
| `clearDays()` | 모두 지운다. `키 지우기` 버튼에서만 부른다 |

첫 화면의 60KB 를 지키려고 `days.js` 는 쓸 때 받는다. 시작할 때는 이 사이트의 데이터베이스가 있을 때만(`indexedDB.databases()`) 받아 `dropExpired` 를 부른다. 그 함수가 없는 옛 브라우저에서는 시작할 때 지우지 못하고 성장 탭을 열 때 지난 줄을 거른다.

키가 거절됐을 때는 기록을 남기므로, `키 지우기` 버튼의 처리기만 `forgetKey()`(채우기도 멈춘다) 뒤에 `clearDays()` 를 부른다. 저장소를 열 수 없으면 받은 것을 메모리로만 보이고 알린다.

30일은 [plan.md](../plan.md)의 갱신 고지에 맞춘 값이다. Safari 는 7일 동안 사이트를 쓰지 않으면 더 일찍 지운다. 막을 수 없고 다시 채우면 된다.

## 받기: `wwwroot/records.js`

버튼, 막대, 고른 기간과 프리셋은 `growth.js` 가 맡고 `records.js` 는 `document` 를 만지지 않는다. 둘은 성장 탭을 처음 열 때 받는다. `character.js` 는 날짜별 기록을 `days` 라는 이름의 응답처럼 다룬다(`PAGES.growth`).

채우기는 한 번에 한 캐릭터만 하고 탭이나 캐릭터를 옮겨도 이어진다. `character.close()` 가 끊는 `view.closing` 에 묶지 않고 제 `AbortController` 를 둔다. 멈추는 것은 `멈추기`, `키 지우기`, 거절된 키, 창 닫기다.

1. 탭을 열면 `basic` 이 없을 때만 받고, `readDays` 로 읽어 조각을 그린다.
2. `기록 채우기` 를 누르면 조각의 `data-days`(전체 기간의 빈 날, 최근 날부터)에서 고른 기간의 앞 `data-day-count` 개를 받는다. 어느 기간이든 전체 목록의 앞부분이라 목록은 하나면 된다. 심볼·HEXA 의 `data-details` 와 `data-detail-count` 도 같다. 목록은 조각의 뿌리에, 수와 상태 글(`data-status`)은 기간 버튼에 있다.
3. 하루 3건을 함께 부르고 간격은 `callNexon` 에 맡긴다. **`character.js` 의 `view.turn` 에 넣지 않는다.** 넣으면 다른 탭이 1분을 기다린다. 이렇게 하면 다른 탭의 호출은 많아야 3건 뒤에 끼어든다.
4. 하루가 끝날 때마다 `putDay` 하고 막대와 `n / N일` 만 바꾼다. 차트는 끝난 뒤에 다시 그린다.
5. 빈 날이 끝나면 성장 조각을 다시 그려 `data-details` 를 얻고, 그것까지 받은 뒤 한 번 더 그린다. 기록 탭을 넣을 때는 열어 둔 적이 있으면 그것도 다시 그린다. 멈추거나 실패해도 그때까지 받은 것으로 그린다.

오류:

- `OPENAPI00004`·`00009` 는 그날만 건너뛰고 수를 센다. 나머지 오류는 멈춘다.
- 뒤에서 하는 호출은 `isBackground` 로 부른다. 다시 부르는 규칙은 [common.md](common.md) 9절에 있다.
- 숨은 탭에서는 타이머가 1초에 한 번, 5분이 지나면 1분에 한 번까지 느려질 수 있다. 끊기지는 않는다.

`nexon.js` 의 하루 횟수:

- 970건 제한은 `isBackground` 일 때만이다. 강화 통계도 함께 멈춘다.
- 하루 횟수를 `localStorage` 의 `calls` 에 `{ date, count }` 로 둔다. 날짜는 한국 자정에 바뀐다. 다시 부른 것까지 모든 호출을 세고 뒤에서 하는 것만 막는다. 이것이 없으면 1년을 채우다 하루치를 다 써 다른 탭도 열리지 않는다. 같은 키를 다시 넣을 수 있어 `키 지우기` 에도 남긴다. 데스크톱이나 다른 브라우저가 쓴 몫은 모르므로 마지막 기준은 서버의 429 다.

## 서버 조각

`growth` 는 있고 `history` 는 아직 없다. 둘 다 `ocid` 와 `label` 을 보내지 않는다. **`character_level` 이라는 이름이 있는 줄만 기록이다**(값은 null 이어도 된다). 이름이 없고 `absent` 만 있는 줄은 빈 날에서만 빼고, 기록 수·차트·앞 기록과의 비교에는 넣지 않는다.

### `POST /fragments/growth`

```json
{ "basic": { }, "days": [
  { "date": "2026-12-23", "character_level": 251, "character_exp_rate": "45.678",
    "final_stat": [{ "stat_name": "전투력", "stat_value": "12345678" }], "preset_no": 1,
    "details": ["symbol-equipment", "hexamatrix", "hexamatrix-stat"] },
  { "date": "2026-11-02", "absent": true }] }
```

`details` 는 그날 이미 받은 심볼·HEXA 의 이름이다. 장비를 싣지 않아 전체 기간도 233KB, `{` 2,200개로 지금 상한 안이다.

- `days` 의 값은 `Endpoint.Decode` 로 풀지 않는다. 빈 값이 오류가 된다. 하루마다 `DailyRecord` 를 만들고, 읽지 못했거나 범위를 벗어난 값(레벨 0~1,000, 경험치 0~100, 전투력 0~1,000조)은 null 로 둔다. `DaySummary` 가 이 규칙이다.
- 날짜는 `GameDate.Parse` 로 읽는다. 2023-12-21 부터 `GameDate.LatestRecorded` 까지가 아니거나 겹치면 400. 이것으로 날수도 묶인다.
- 기간의 첫날은 `HistoryRange.FirstDay` 이고 가장 이른 날은 생성일과 2023-12-21 가운데 늦은 쪽이다.
- 하루 성장량은 **전체 기록으로** `DailyGrowth.From` 을 부른 뒤 기간으로 자른다. 먼저 자르면 첫 막대가 빠진다.
- 심볼·HEXA 를 받을 날은 프리셋 번호가 같고 전투력이 다른 이웃한 두 기록이다. 기간에 드는지는 뒤의 날로 보고 앞 기록은 기간 밖이어도 넣는다. 심볼은 200, HEXA 둘은 260 레벨부터이고 레벨을 모르는 날은 받는다. `details` 에 있는 것과 `absent` 인 날은 뺀다(`PowerDetail.From`).

### `POST /fragments/history`

같은 장비를 날마다 되풀이해 보내지 않도록, 목록 속 항목을 `items` 에 한 번만 두고 번호로 가리킨다. 되돌리면 원래와 같은 것을 확인했다. `records.js` 에 두고 시험이 부르므로, 이 파일은 불러올 때 `document` 를 만지지 않는다.

```js
function pack(basic, days) {
    const items = [], numbers = new Map();
    const share = (name, value) => Array.isArray(value) ? value.map(item => {
        const text = JSON.stringify(item);
        if (!numbers.has(text)) numbers.set(text, items.push(text) - 1);
        return numbers.get(text);
    }) : value;
    const rows = days.map(({ label, received, ...day }) => JSON.stringify(day, share));
    return `{"basic":${basic},"items":[${items}],"days":[${rows}]}`;
}
```

| 날수 | 이틀에 한 곳 바뀔 때 | 날마다 세 곳 바뀔 때 |
|---|---|---|
| 90 | 138KB, `{` 388 | 261KB, 611 |
| 365 | 448KB, 1,253 | 957KB, 2,163 |
| 1,099 | 1,342KB, 3,552 | 2,849KB, 6,297 |

- 지금의 상한(`MaxBody` 1MiB, `MaxObjects` 5,000)을 넘으므로 `RenderAsync` 가 상한을 인자로 받게 하고 이 조각만 4MiB, 10,000 으로 한다. `ReadBodyAsync` 도 같이 바꾼다.
- **`MaxEscapes`(20,000)도 걸릴 수 있다.** 잠재능력 글마다 `+` 가 들어 있어 서로 다른 장비가 수천 개면 넘는다. 얼마나 되는지는 재지 않았으니 상한을 정할 때 함께 잰다.
- 작은 본문이 크게 불어나지 않게 막는다. 번호가 `items` 밖이거나 목록 하나가 100개를 넘으면 400. 앞날과 번호가 같으면 다시 풀지 않는다. 바뀐 것이 모두 10,000개를 넘으면 그리기 전에 413.
- 브라우저도 보내기 전에 재서 넘으면 최근 날부터 들어가는 만큼만 보내고 알린다. `fragments.js` 는 413 도 `응답을 해석하지 못했습니다.` 로 보이므로, 그대로 보내면 까닭을 알 수 없이 탭 전체가 막힌다.
- 메모리가 버티는지(`web/infra/run.tf` 의 메모리와 동시 요청 수)는 재야 한다. 버티지 못하면 상한을 그대로 두고 최근 1년만 보낸다.

## 화면

두 탭 모두 얇은 배너와 경험치 바를 쓰고 **조회 시각을 적지 않는다.** 공용의 `update` 가 시각이 없으면 앞의 "·"까지 숨긴다. `PAGES.growth` 의 `calls` 는 `basic` 과 `days` 이고, 기록도 같게 두면 된다.

### 성장

- 기간 줄: `.choice` 버튼 `30일` `90일` `1년` `전체`(`HistoryRange.Title`), 처음은 90일. 버튼 사이 4, 오른쪽 상태와의 간격 12, 넘치면 다음 줄로 가고 줄 사이는 8이다. 네 기간을 함께 그려 두고 `hidden` 만 바꾼다. 기간을 바꿀 때 서버를 부르지 않는다.
- 상태와 버튼의 원본은 `GrowthModel.SyncRunnerState` 다. Avalonia 에 기대어 연결해 쓸 수 없으니 문구를 옮긴다.

| 상태 | 글 | 버튼 |
|---|---|---|
| 빈 날이 있음 | `빈 날 N일, 호출 M건 이상` | `기록 채우기` |
| 심볼·HEXA 만 없음 | `심볼·HEXA 기록이 없는 날 N일, 호출 M건` | `기록 채우기` |
| 다 있음 | `이 기간의 기록이 모두 있습니다.` | 없음 |
| 받는 중 | 막대 160×8, `n / N일`, 다음 차례는 `심볼·HEXA n / N일` | `멈추기` |
| 다른 캐릭터를 채우는 중 | `다른 캐릭터의 기록을 채우는 중입니다.` | 없음 |

- M 에는 지금 아는 심볼·HEXA 의 건수도 더한다.
- 기간 줄 아래의 알림은 그 캐릭터의 것만 보인다. 원본은 `BackfillRunner.RunAsync` 다.
  - `멈췄습니다. 다시 누르면 남은 날부터 이어집니다.`
  - `새로고침에 쓸 몫을 남기고 오늘의 호출을 다 썼습니다. 내일 남은 날부터 이어서 채울 수 있습니다.`
  - 오류 문구 뒤에 ` 받은 기록은 저장했고, 남은 날부터 이어서 채울 수 있습니다.`
  - `N일은 서버에 기록이 없어 건너뛰었습니다.`
- 전투력 카드는 제목 옆에 고르는 칸(좁으면 아랫줄), 그 아래에 색 점과 요약을 프리셋마다 한 줄씩 둔다(`PresetPowerText`). 나머지 두 카드의 오른쪽 요약 글은 `GrowthModel.ApplyRange` 에 있다. 요약은 모두 12px 말줄임이고 `title` 에 전체를 둔다. `하루 성장량` 은 성장이 하루라도 있을 때만 보인다.
- 비었을 때: `저장된 과거 기록이 없습니다` / `위의 기록 채우기를 누르면 어제까지의 기록을 받아 옵니다.` 그림은 `Empty/history.webp`. 기간 줄은 그대로 보인다. 저장소를 읽지 못한 것은 빈 것이 아니므로 오류만 보인다.

### 차트: `Components/TrendChart.razor`

서버가 SVG 하나로 그린다. `viewBox="0 0 1000 100" preserveAspectRatio="none"` 에 `vector-effect: non-scaling-stroke` 를 주면 폭이 바뀌어도 선이 찌그러지지 않는다. CSP(`style-src 'self'`) 아래 900px 과 336px 에서 봤다(Chrome 만).

```css
.chart { position: relative; height: 180px; padding: 14px 12px 26px; container-type: inline-size; font-size: 11px; }
.chart.power { height: 190px; }
.chart svg { display: block; width: 100%; height: 100%; overflow: visible; }
.chart path { fill: none; vector-effect: non-scaling-stroke; }
.chart span { position: absolute; top: calc(100% - 20px); left: 12px; white-space: nowrap; }
.chart span + span { left: max(100% - 72px, 76px); }
```

| 요소 | 그리는 법 | 색과 굵기 |
|---|---|---|
| 안내선 셋 | `M0 0H1000M0 50H1000M0 100H1000` | `--line` 1 |
| 전투력 선 | 프리셋마다 `path` 하나. 기록이 하루뿐이면 점만 | 프리셋 1~3 의 색 1.8 |
| 점 | 길이 0 인 선 `M x y h0`, `stroke-linecap: round`. 프리셋마다 `path` 하나, 번호를 모르는 날은 따로 하나 | 굵기 6. 프리셋 1~3 의 색, 모르면 ChartLine |
| 레벨 선 | `path`, 점 없음 | `--maple` 2 |
| 막대 | `M x y V100` 을 이어 `path` 하나. `stroke-width="clamp(2px, {65/수}cqw, 16px)"` | `--maple`, `stroke-opacity` .55 |
| 7일 평균 | `path`, 값이 둘 이상일 때 | `--primary` 1.8 |

- 가로 자리는 줄 번호가 아니라 **날짜**로 잡아 빈 날만큼 벌어진다. 값이 하나면 가운데에 둔다.
- 점은 선마다 `max(모든 점의 수 / 60, 1)` 개에 하나이고 선의 마지막 값에는 늘 둔다. 번호를 모르는 날은 솎지 않는다. 데스크톱의 막대는 값이 0 이어도 높이가 1px 이다. 길이 0 인 선은 보이지 않으므로 그리는 자리 140px 에서 1px 인 0.72 를 막대 길이의 하한으로 둔다.
- 세로는 최소와 최대에 맞춘다. 차이의 하한은 전투력 1, 레벨 0.01, 막대는 0 부터이고 최대의 하한이 0.01 이다.
- 경로는 `Trend.cs` 가 만들고 숫자는 `InvariantCulture` 로 쓴다. `style=` 은 CSP 와 시험이 막으므로 막대 폭은 표현 속성으로 준다. Safari·Firefox 에서 안 되면 스크립트가 `path.style.strokeWidth` 로 넣는다.

### 기록

문구는 `HistoryText.cs` 를 연결해 쓴다. 요약, 장비, 심볼·HEXA 를 견주는 규칙은 Core 에 있다.

- 저장된 모든 날을 최근 날부터 보인다. 서버가 모든 줄을 그리고 브라우저가 60줄까지 보인다. `이전 기록 더 보기 (N일 남음)` 은 120줄씩 늘리고, `달라진 날만 보기` 를 바꾸면 60줄로 돌아간다.
- 고르는 칸은 요약 카드 위에 둔다. 요약 카드는 전투력이 달라진 날이 하나라도 있을 때만 보이고, 합계와 원인별 합을 프리셋마다 한 줄씩 적는다. 심볼·HEXA 가 없는 날의 수는 고른 기간이 아니라 전체에서 세고, 프리셋을 골랐으면 그 프리셋의 날만 센다.
- 바뀐 것이 하나뿐인 날은 전투력 변화를 그 줄에 붙이고 머리줄의 까닭은 뺀다.
- 맞는 날이 없으면 `달라진 날이 없습니다.` 기록이 없으면 제목은 성장과 같고 둘째 줄이 `성장 화면에서 기록 채우기를 누르면 날짜별 변화가 나옵니다.`
- 폭 680 미만이면 바뀐 장비의 이름을 부위 아랫줄 전체에, 가장 크게 오른 날의 까닭을 증감 아랫줄에 쓴다. 데스크톱은 안쪽 여백까지 넣은 화면 폭으로 잰다. 웹은 `#panel-history` 에 `container-type: inline-size` 를 주면 680 을 그대로 쓸 수 있다.

### 360px 과 접근성

- 탭이 여덟일 때 폭 320 에서 한 칸이 꼭 32px 다(누르는 곳의 하한). 기록 탭까지 아홉이면 28px 가 되니 그 폭의 탭 줄을 먼저 정한다. 360 에서는 아홉도 들어간다(셈한 값).
- 사이드바가 위로 접히는 700px 아래에서는 문서 전체를 민다. 기간 줄의 상태와 버튼은 아랫줄로, 기록의 날짜 줄은 값마다 다음 줄로 넘긴다. 가로로 밀리는 것이 없어야 한다.
- 기간 버튼은 `aria-pressed`, 묶음은 `role="group"` 과 `aria-label="기간"`. 차트는 `role="img"` 와 요약 글을 담은 `aria-label`.
- 진행 막대는 `<progress>` 이고 이름(`aria-label`)을 준다. 모양은 강화 통계와 같다([common.md](common.md) 9절). `n / N일` 은 하루마다 바뀌므로 읽어 주는 영역(`role="status"`)에 넣지 않고, 끝났을 때의 알림만 넣는다.
- 조각을 다시 그린 뒤에도 고른 기간, `달라진 날만 보기`, 보이던 줄 수, 초점이 남아야 한다.

## 앱 쪽에 부탁할 것

둘 다 됐다(2026-12-24). 날을 견주는 규칙과 글이 SQLite 와 `IBrush` 를 모르고, 데스크톱도 같은 것을 쓴다. `MapleDock.Core` 의 internal 은 `MapleDock.Web` 에 열려 있다.

| 쓰는 것 | 하는 일 |
|---|---|
| `DaySummary.Level`, `CombatPower`, `Gear` | `basic`, `stat`, `item-equipment` 응답에서 쓰는 값만 뽑는다. 범위를 벗어난 값은 null |
| `LevelText.Symbols`, `Cores`, `Stats` | `symbol-equipment`, `hexamatrix`, `hexamatrix-stat` 에서 레벨을 뽑는다. 받지 않은 날은 부르지 않고 null 로 둔다 |
| `JsonReading.ParseOrDefault(body, 읽는 함수)` | 풀리지 않는 응답을 빈 값으로 친다. 위의 함수는 모두 이것으로 부른다 |
| `DayLog.From(days, saved)` | 날짜순 `DayState` 와 이미 받은 심볼·HEXA 의 종류와 날짜(아래 `PowerDetail.From` 의 것과 같다)를 받아 최근 날부터 변화를 돌려준다. 장비가 앞날과 같은 것을 알면 같은 목록(같은 참조)을 넘긴다. 그러면 견주지 않는다 |
| `PowerDetail.From(records, first, last, absent, saved)` | 심볼·HEXA 를 더 받을 날. `records` 는 기간으로 자르지 않은 모든 기록이다 |
| `History/HistoryText.cs` | 기록 탭의 글: 요약(`HistorySummary`. 거른 날과 고른 프리셋을 넘긴다), 하루 한 줄(`DayRowModel`), 바뀐 것 한 줄(`ChangeLineModel`). 웹이 연결해 쓴다. 색은 `PowerDelta`, `Total` 의 부호를 보고 웹에서 정한다. `Shared/GameDateText.cs` 가 함께 있어야 한다 |

같은 응답이면 저장소를 거친 것과 같은지는 `DayLogTests` 의 `저장소_없이_응답에서_만들어도_같다` 가 본다.

## 만질 파일

성장의 것은 모두 들어갔다. 기록에 남은 것은 `HistoryPage.razor`, `records.js` 의 `pack`, `/fragments/history` 와 상한을 인자로, `Pages`·`PAGES` 의 `history`, `History/HistoryText.cs` 연결, `Menu/history.png`, 키 안내의 문구다.

| 파일 | 할 일 | 다른 탭과 겹침 |
|---|---|---|
| `wwwroot/days.js`, `records.js` | 새로 | |
| `Components/GrowthPage.razor`, `TrendChart.razor`, `HistoryPage.razor` | 새로 | |
| `wwwroot/nexon.js` | `isBackground`, 하루 횟수 | 강화 통계 |
| `wwwroot/character.js` | `PAGES` 에 탭 둘. 받기는 `records.js` 로 보낸다 | 겹침 |
| `wwwroot/app.js` | `dropExpired`, `키 지우기` 처리기 | 강화 통계 |
| `wwwroot/app.css` | 기간 줄(`.choices`), 차트, 날짜 줄, `<progress>` | 겹침 |
| `Components/Home.razor` | `Pages` 에 `growth` `성장`, `history` `기록`(데스크톱 차례로 HEXA 다음, 만료 앞), `Modules` 에 새 모듈 둘, 키 안내 문장 | 겹침 |
| `Fragments.cs` | 조각 둘, 상한을 인자로 | 겹침 |
| `MapleDock.Web.csproj` | `Growth/HistoryRange.cs`, `Growth/PresetPowerText.cs`, `Shared/GameDateText.cs`, `History/HistoryText.cs` 연결. 그림 `Menu/growth.png`, `Menu/history.png`, `Empty/history.webp` | 겹침 |
| `web/Dockerfile.dockerignore`, `.github/workflows/web.yml` 의 `paths` 두 곳 | 연결한 `.cs` 넷. 그림은 `Assets` 전체가 이미 들어 있다 | 겹침 |
| `docs/design.md`, `docs/plan.md`, `docs/status.md`, `web/README.md` | 저장하는 것과 지우는 때, 연결한 파일, 부탁할 것 | 겹침 |

웹 서버의 시간대는 상관없다. `GameDate` 가 한국 날짜를 스스로 센다. `GameDateText` 의 `LocalTimeText` 만 서버 시간대를 쓰므로 부르지 않는다.

## 시험

성장의 것은 `GrowthTests.cs`, `records.test.mjs`, `nexon.test.mjs`, `e2e.mjs` 에 있다. .NET 과 node 의 시험은 응답과 줄인 줄을 `day.json` 하나로 함께 쓴다. 아래에서 `/fragments/history`, `DayLog`, `pack` 에 관한 것은 기록 탭과 함께 넣는다.

지금 있는 시험 가운데 함께 고칠 것(`web/MapleDock.Web.Tests/WebTests.cs`):

- `그림과_서체와_스타일을_지문이_붙은_주소로_준다`: 그림 이름 목록
- `모듈을_모두_미리_받는다`: `Home.razor` 의 `Modules` 가 빠지면 실패한다
- `색이_데스크톱과_같다`: 색은 `app.css` 의 변수로만 적고 이름을 `ThemeBrushes.cs` 와 맞춘다. `--chart-line`, `--loss`, `--preset1`~`3` 을 더한다
- `조각에_스타일과_스크립트를_적지_않는다`: 새 조각 둘을 더한다

더할 것:

- **빈 날과 호출 수:** `windows/MapleDock.Tests/BackfillTests.cs` 와 같은 자료로 수와 문구를 견준다. 값이 모두 null 인 날, `absent` 뿐인 줄, 레벨 199·200·259·260 과 null, 프리셋이 바뀐 날, 기간 밖의 앞 기록, 30일의 첫 막대
- **막기:** 겹치거나 범위 밖인 날짜 400, 없는 번호 400, 상한을 넘는 본문과 바뀐 것 10,001개 413
- **줄인 줄과 원본 응답이 같은 `DayLog` 를 내는지.** 필드 하나가 빠지면 그날이 30일 동안 "모름"으로 남아 눈에 띄지 않는다. HEXA 스탯은 네 번째 코어까지 넣는다
- **기록:** 같은 응답을 `SnapshotStore` 에 저장해 얻은 `DayLogsAsync` 와 같은지
- **`browser.test.mjs`:** `pack` 을 되돌리면 같은지, 없는 필드가 null 로 남는지, 보내는 본문에 `ocid` 와 `label` 이 없는지, 970 에서 뒤에서 하는 호출만 멈추는지, 한국 자정에 0 이 되는지, 재시도 횟수
- **브라우저(가짜 넥슨 서버):** 채우다 멈추고 새로 열어 이어 받기, 채우는 동안 다른 탭과 다른 캐릭터 열기, 키 지우기 뒤 저장소가 빔, 거절된 키 뒤에는 남음, 31일 지난 줄이 사라짐, 900px 과 360px 의 그림

## 데스크톱과 다른 점

| 다른 곳 | 까닭 |
|---|---|
| 기록이 30일 뒤 사라진다 | 30일 갱신 고지에 맞춘다. 데스크톱은 계속 둔다 |
| `키 지우기` 가 기록도 지운다 | 함께 쓰는 컴퓨터일 수 있다 |
| 새로고침이 `basic` 만 받는다 | 이 탭이 쓰는 최신 값이 그것뿐이다 |
| 멈추면 받던 하루(최대 3건)를 버린다 | 하루를 한 줄로 쓴다. 데스크톱은 건마다 저장한다 |
| 막대의 모서리가 각지다 | 선으로 그려 둥근 모서리 2px 를 넣지 못한다 |
| `이날 보기` 가 없다 | 마지막 단계에서 넣는다 |

알고 두는 약점:

- 처음 온 사람은 버튼을 누르고 1분 넘게 기다린다. 최근 날부터 채우므로 멈추면 그때까지의 차트를 볼 수 있다.
- 키를 지우지 않고 창만 닫으면 키는 사라지고 날짜별 레벨·전투력·장비는 최대 30일 남는다. 이름은 없지만 개발자 도구로는 읽힌다.
- 창 둘에서 함께 채우면 간격과 횟수가 어긋나 429 가 날 수 있다. 자료는 깨지지 않는다. 한 창에서 키를 지워도 다른 창이 채우던 것은 다시 쌓인다.

## 확인하지 못한 것

- 수백 건을 이어 받을 때의 429, 프리플라이트가 한도에 드는지
- 접속하지 않은 날의 응답이 200 에 null 인지. 어느 쪽이든 받은 날로 남아 다시 부르지 않는다
- 기록 조각의 메모리, 돌려받는 HTML 의 크기, `MaxEscapes` 에 걸리는지
- Safari·Firefox 의 차트. `stroke-width` 속성에 `clamp` 와 `cqw` 를 쓰는 것은 Chrome 에서만 봤다
- 성장의 저장, 이어 받기, 화면은 창 없는 Chrome 에서만 봤다. Safari 의 IndexedDB 는 보지 않았다
- 저장과 크기는 지어낸 자료(장비 75칸, 심볼 12, HEXA 20)로 쟀다. 하루 한 줄이 약 44KB, 1,099일을 읽고 묶는 데 0.23초였다. 실제 자료는 다를 수 있다
