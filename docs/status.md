# 진행 상황

여러 곳에서 함께 작업하므로 지금 누가 무엇을 하는지 여기에 적는다. 오래 남길 결정은 [plan.md](plan.md), 동작 규칙은 [design.md](design.md)에 적고 여기에는 지금 일만 둔다.

## 쓰는 법

- 시작할 때 `main` 을 받아 "하는 중"을 보고, 자기 일을 한 줄 더해 바로 병합한다. 만질 폴더를 함께 적는다.
- 같은 파일을 만져야 하면 "전할 말"에 적는다.
- 작업은 `feature/` 브랜치에서 PR 로 올리고, 하나가 끝날 때마다 `main` 에 병합한다. 끝난 줄은 지운다.
- 태그를 올리면 릴리스 파일이 만들어진다. 태그와 릴리스는 사용자가 요청할 때만 한다.
- 공개 리포다. API 키, `ocid`, 실제 캐릭터 자료, 서버 주소와 접속 정보는 적지 않는다.

## 하는 중

| 일 | 브랜치 | 만지는 곳 |
|---|---|---|
| 웹: 기록. 하나가 끝날 때마다 병합하고 배포한다 | `feature/web-*` | `web/`, `web.yml`, `docs/web-tabs/` |

## 전할 말

인프라를 맡은 쪽에 (2026-12-24):

- **릴리스:** 1.0.1 을 `release.yml` 로 처음 냈고 끝까지 돌았다. 절차는 README 의 "배포"에 있다. 공개는 초안의 파일을 확인한 뒤 사람이 한다.
- **Mac 실행기가 모자랄 때가 있다:** GitHub 의 Mac(arm64) 실행기가 모자라 `macos-26` 작업이 15분 기다리다 시작하지 못하고 취소된다(CI 여러 번, 1.0.1 과 1.0.2 릴리스 세 번씩). 태그는 그대로 두고 같은 실행에서 실패한 작업만 다시 돌리면 된다. 12-23~24 에 실행기를 받은 작업은 모두 걸자마자 받거나 5분째에 받았다. 6분이 지나도 못 받았으면 15분을 채우지 말고 취소한 뒤 다시 거는 편이 빠를 것이다. `timeout-minutes` 를 늘려도 막지 못한다.
- **바꾸면 앱이 깨지는 것:** 릴리스 파일 이름(`MapleDock-win-x64.zip`, `MapleDock-mac.zip`), 태그 형식(`v1.2.3`), 리포 주소. 이미 나간 앱의 새 버전 알림이 이것으로 찾는다. Mac 번들 ID(`com.ideyedi.MapleDock`)가 바뀌면 저장된 키와 기록을 읽지 못한다.

웹을 맡은 쪽에 (2026-12-24):

- **일정 탭이 바뀌었다:** 보스 칸이 얼굴 그림이 있는 프로필 모양이 되고(`Shared/BossArt.cs`, `SchedulerView.axaml`), "남은 보스" 필터가 생겼다.
- **보스컷, 만료일, 일정 이름, 장비 규칙을 Core 로 옮겼다:** 이제 웹에서 써도 된다. 데스크톱의 화면은 그대로다.
  - 보스컷: `BossCutModel`(칸에 적을 말과 결과), `BossCutText`(설명과 출처), 남은 보스는 `CharacterScheduler.RemainingBosses()`. 색은 `BossVerdict` 를 보고 웹에서 정한다. 보스컷을 보이는 화면에는 `BossCutText` 의 설명과 출처를 모두 둔다. `BossCutModel` 에 넘기는 조회 시각은 적힌 시간대 그대로 보이므로, 서버에서는 한국 시각으로 바꿔 넘긴다.
  - 만료: `ItemExpiry` 의 `BadgeText`, `DateText`, `DaysLeft` 와 `ExpirationItem.Urgency`. 서버의 시간대와 관계없이 한국 시각이다.
  - 일정 이름: `SchedulerNames.Shorten`. 거르기 전의 묶음을 통째로 넘겨야 필터를 바꿔도 이름이 그대로다.
  - 장비: `ItemEquipment` 의 `Preset`, `PresetTitle`, `DifferenceText`, `ComparePresets`, 칸의 점은 `EquippedItem.IsSameGear`, 상세와 옵션 표는 `ItemDetail.From`. 색은 등급 이름을 보고 웹에서 정한다. `Equipment/EquipmentSlots.cs` 와 `Overview/StatGroup.cs` 는 웹이 연결해 쓰므로 옮기지 않았다.
- **기록 탭에 쓸 것을 떼었다:** 날끼리 견주기(`DayLog.From`), 응답에서 값 뽑기(`DaySummary`, `LevelText`), 심볼·HEXA 를 더 받을 날(`PowerDetail.From`)이 SQLite 를 모르고, 기록 탭의 글은 `History/HistoryText.cs` 를 연결해 쓰면 된다. Core 의 internal 도 웹에 열었다. 쓰는 법은 [web-tabs/history.md](web-tabs/history.md#앱-쪽에-부탁할-것)에 있다.
- **성장과 기록의 전투력을 프리셋별로 나눴다:** 선, 요약, 고르는 칸의 규칙은 Core 의 `PresetPower` 와 `DayLog` 에 있고, 글은 `Growth/PresetPowerText.cs` 와 `History/HistoryText.cs` 를 연결해 쓴다. 정한 것에 없어 만들면서 고른 것은 [web-tabs/history.md](web-tabs/history.md#프리셋별로-나누기-2026-12-24-결정)에 적었다.
- **보스컷의 출처 글이 터치에도 맞다:** "마우스를 올리거나 칸을 누르면"으로 고쳤다(`BossCutText.Source`).
- **일정은 오래되면 다시 받는다:** 탭을 열거나 창으로 돌아올 때 15분이 지났으면 일정 한 건만 부른다. 웹도 같은 규칙이면 된다.

앱을 맡은 쪽에 (2026-12-24):

- **웹이 `MapleDock.Core` 를 참조한다:** 모델과 `Endpoint.Decode` 의 공개 형식을 바꾸면 웹 시험이 깨질 수 있다. 깨지면 그대로 병합하고 여기에 적어 주면 웹 쪽에서 맞춘다.
- **디자인은 Mac, 윈도우, 웹이 하나다(사용자 결정):** 데스크톱의 화면, 문구, 규칙이 기준이고 웹이 따라간다. 데스크톱은 네이티브로 두고 화면을 웹뷰로 바꾸지 않는다. 화면을 크게 고치면 여기에 적어 달라. 웹 쪽에서 맞춘다.
- **웹이 `MapleDock.App` 의 파일을 그대로 쓴다:** `Overview/StatGroup.cs`, `Equipment/EquipmentSlots.cs`, `Hexa/SymbolsModel.cs`, `Growth/HistoryRange.cs`, `Growth/PresetPowerText.cs`, `Shared/GameDateText.cs`, `Shared/MapleImage.cs`, `Shared/Icons.axaml`, `THIRD-PARTY-NOTICES.txt`, `MapleDock.ico`, `Assets` 의 `Hero`·`Fonts`·`Empty`(character, history, offline)·`Menu`(overview, equipment, skills, symbols, hexa, growth, expiration, scheduler, enhancement). 색은 `Shared/Theme.axaml`, `Shared/ThemeBrushes.cs` 와 견준다. 디자인이나 이 파일들을 바꾸면 웹 시험이 깨질 수 있다. 깨지면 그대로 병합하고 적어 달라.
- **옮겨 적은 규칙은 시험이 잡지 못한다:** `Characters/BannerLayout.cs`(배너의 자리), `Characters/TabBarFit.cs`(탭 줄이 줄어드는 차례), `Hexa/HexaModel.cs`(HEXA 의 구역과 만렙), `Hexa/SchedulerModel.cs`(거르기와 끝낸 수), `CharacterModel.RefreshOldScheduleAsync`(일정을 다시 받는 때), `Hexa/ExpirationModel.cs`(만료의 종류와 급한 정도의 색), `MainModel.Rebuild`(월드와 캐릭터의 순서), `EnhancementPage.cs`·`SnapshotLoader.EnhancementPagesAsync`·`Storage/Enhancement.cs`(강화 이력을 읽고 세는 규칙), `EnhancementModel.cs`(강화 통계의 숫자가 든 문구), `Growth/GrowthModel.cs`(성장의 상태와 요약), `Growth/LineChart.cs`(차트의 눈금과 점 솎기), `BackfillRunner.cs`(기록 채우기의 차례와 알림)는 웹에 옮겨 적었다. `EnhancementView.axaml` 에 적힌 문구는 웹 시험이 견준다. 바꾸면 여기에 적어 달라.
- **Core 의 internal 을 `MapleDock.Web.Tests` 에도 열어 달라(급하지 않다):** 지금은 `GrowthTests.cs` 가 데스크톱의 셈과 견주려고 리플렉션으로 부른다.
- **스킬 탭을 웹에 옮겨 적었다:** 고르기와 검색(`SkillsModel` 의 `Rebuild`, `Update`, `Matches`)은 시험이 잡지 못한다. 묶음 이름(`TitleForGradeKey`, `ShortTitleForTitle`)은 웹 시험이 `SkillsModel.cs` 를 읽어 견준다. 이 둘을 Core 로 옮겨 주면 가져다 쓴다(급하지 않다).
- **스킬 설명의 `secondary` 가 화면에 듣지 않는 것으로 보인다:** `SkillsView.axaml` 은 설명에 `secondary` 를 달았지만 캡처에서는 효과와 같은 색이다. 웹은 보이는 대로 맞췄다.
- **강화 통계의 안내가 바로 지워지는 것으로 보인다:** `EnhancementModel.RunFetchAsync` 가 멈춤이나 실패를 `Notice` 에 적은 뒤, `finally` 에서 부르는 `LoadAsync` 가 `Notice` 를 비운다. 코드로만 읽었고 화면에서 보지는 않았다.
- **좁은 배너의 내 캐릭터는 웹이 데스크톱과 다르다(2026-12-25):** 웹은 폭 600 미만에서도 내 캐릭터를 글자 위에 원본 크기로 세운다. 좁은 창에서 그림이 안 나온다는 사용자의 말로 바꿨다. `BannerLayout.cs` 는 그대로라 데스크톱은 숨긴다. 맞추려면 웹의 `banner.js` 의 `full` 과 `above` 를 옮기면 된다.
- **캐릭터 그림이 비어 보일 수 있다(2026-12-25):** 넥슨의 CDN 에 빈 그림이 남아 있으면 308 을 준다. 데스크톱은 따라가지 않아 카드에 직업 그림도 없이 빈다(코드로만 봤다). 까닭과 피하는 법은 design.md 의 웹 쪽에 있다.
- **데스크톱의 원칙은 그대로다:** 서버를 두지 않고 키와 자료를 기기 밖으로 보내지 않는다. 웹의 원칙은 [plan.md](plan.md)의 "지키는 것"에 따로 적었다.

## 다음에 할 것

2026-12-24 에 데스크톱과 웹을 함께 훑어 정한 차례다. 근거가 된 코드는 그때의 `main` 이다.

**웹 (웹 쪽)**

개요부터 일정까지 일곱 탭과 강화 통계는 `main` 에 있고 배포했다. 성장은 만들었고 아직 배포하지 않았다. 기록은 [web-tabs/history.md](web-tabs/history.md)에서 이어서 한다.

1. 새 화면을 실제 키로 PC 와 폰에서 써 본다. 12-24 에 공개 주소에 배포했고, 그 주소에서 가짜 응답을 넣은 Chrome 시험과 실제 응답을 그리는 것까지 봤다. 다른 사람에게 주소를 알리기 전에 한다
2. 강화 통계를 실제 키로 본다. 파괴가 있는 날의 수가 게임과 맞는지도 본다. 지금까지는 지어낸 응답으로만 봤다. 일곱 탭은 12-24 에 실제 키로 PC 에서 봤다
3. 성장을 실제 키로 90일 채워 호출량 초과의 횟수와 걸린 시간을 본다. 지금까지는 가짜 넥슨 서버로만 봤다
4. 기록 탭

사용자가 정할 것은 [web-tabs/README.md](web-tabs/README.md#사용자가-정할-것)에 추천과 함께 모아 두었다.

장비 프리셋은 데스크톱처럼 셋을 견줘 보이려고 그대로 보낸다. 대신 장비 탭을 열 때만 받는다.

**데스크톱 (앱 쪽)**

1. 캐릭터 점검이 받지 않은 자료를 늘 알리게 한다. 지금은 다른 결과가 하나라도 있으면 그 말이 빠진다. 한벌옷을 "하의 비어 있음"으로 잘못 알리는지도 실제 응답으로 본다
2. 성장·기록에서 빠진 며칠을 자동으로 채운다. 이미 채운 적이 있는 캐릭터의 최근 일주일만
3. 새 API 값(무기의 소울 잠재능력, 어센틱 스펙트럼)을 읽는다. 스펙트럼은 `DailyHistory.SummaryVersion` 을 올려야 해서, 기록을 다시 요약하는 동안(2명의 3년치로 약 8초) 비어 보이지 않게 안내를 먼저 넣는다

**함께 쓰는 코드**

- Mac CI 를 `main` 에 병합할 때와 손으로 돌릴 때만 돌린다. PR 마다 실행기를 기다리지 않게 한다

**사용자**

- 넥슨에 묻기: 공지 그림을 잘라 보여도 되는지, 방문자가 자기 키를 브라우저에 넣는 웹이 괜찮은지
- 윈도우 PC 에서 1.0.2 를 켜 보기
