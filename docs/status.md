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
| (없음) | | |

## 전할 말

인프라를 맡은 쪽에 (2026-12-24):

- **릴리스:** 1.0.1 을 `release.yml` 로 처음 냈고 끝까지 돌았다. 절차는 README 의 "배포"에 있다. 공개는 초안의 파일을 확인한 뒤 사람이 한다.
- **Mac 실행기가 모자랄 때가 있다:** 그래서 PR 에서는 Mac 시험을 돌리지 않는다(2026-12-25, 사용자 결정). `main` 에 병합한 뒤와 손으로 돌릴 때, 월요일마다 돈다. 앱 코드를 고친 PR 은 병합하기 전에 데스크톱 시험을 Mac 에서 직접 돌린다. GitHub 의 Mac(arm64) 실행기가 모자라 `macos-26` 작업이 15분 기다리다 시작하지 못하고 취소된다(CI 여러 번, 1.0.1 과 1.0.2 릴리스 세 번씩). 태그는 그대로 두고 같은 실행에서 실패한 작업만 다시 돌리면 된다. 12-23~24 에 실행기를 받은 작업은 모두 걸자마자 받거나 5분째에 받았다. 6분이 지나도 못 받았으면 15분을 채우지 말고 취소한 뒤 다시 거는 편이 빠를 것이다. `timeout-minutes` 를 늘려도 막지 못한다.
- **바꾸면 앱이 깨지는 것:** 릴리스 파일 이름(`MapleDock-win-x64.zip`, `MapleDock-mac.zip`), 태그 형식(`v1.2.3`), 리포 주소. 이미 나간 앱의 새 버전 알림이 이것으로 찾는다. Mac 번들 ID(`com.ideyedi.MapleDock`)가 바뀌면 저장된 키와 기록을 읽지 못한다.

웹을 맡은 쪽에 (2026-12-24):

- **일정 탭이 바뀌었다:** 보스 칸이 얼굴 그림이 있는 프로필 모양이 되고(`Shared/BossArt.cs`, `SchedulerView.axaml`), "남은 보스" 필터가 생겼다.
- **보스컷의 물약을 하나씩 고른다(2026-12-26):** 데스크톱과 웹의 일정 탭에 있다. 셈(`Potion`)과 문구(`BossCutText.PotionRules`, `PotionSource`)는 Core 에 있다. 웹의 켜고 끄는 규칙은 `scheduler.js` 에 옮겨 적었고, 물약의 그림은 데스크톱의 `Assets/Potion` 을 함께 싣는다([web-tabs/scheduler.md](web-tabs/scheduler.md#물약-고르기-2026-12-26)). 2026-12-29 부터 둘 다 그림 칸에 물약마다의 증가율을 적고, 저절로 꺼진 물약을 알린다. 알리는 글은 데스크톱의 `PotionPickerModel` 과 웹의 `scheduler.js` 에 따로 있어 함께 고친다. 고르는 칸은 데스크톱도 웹처럼 접어 둔다(2026-12-29 사용자 결정).
- **보스컷의 물약 표를 고쳤다(2026-12-28):** 길드의 축복을 빼고 VIP 버프와 콜렉터의 영약을 더했다. 고급 보스 킬러, 고급 관통, 고급 대영웅은 셋 가운데 하나만 켜진다. Core 의 표라 데스크톱도 함께 바뀐다.
- **비약 줄을 다시 봐야 한다:** 2027-01-21 에 전문기술 개편이 예고되어 있다. 별 물약과 비약을 둘까지 쓰는 규칙(`Potion.Slots`)과 비약의 값이 바뀔 수 있다.
- **장비 상세에 추가옵션이 몇급인지 적는다(2026-12-27):** 셈과 문구는 Core 의 `AdditionalGrade` 에 있고 데스크톱과 웹에 함께 넣었다. 새 직업이 생기면 `MapleImage.Jobs` 와 함께 주스탯을 더한다. 빠지면 `AdditionalGradeTests` 가 알린다.
- **도구에 매물 추옵 계산이 있다(웹 2026-12-28, 데스크톱 12-29):** 숫자만으로 세는 `AdditionalGrade.OfGear`, `OfWeapon` 과 글(`ListingText`)은 Core 에 있다. 숫자 검사와 보던 캐릭터를 따라가는 것은 `ListingModel` 과 `listing.js` 에 따로 있어 함께 고친다. 캡처를 읽는 부분(`capture.js`, `tooltip.js`)은 웹에만 있다. 까닭과 잰 값은 [design.md](design.md) 의 장비 상세에 있다.
- **웹의 도구에 웹 옥션 링크가 생겼다(2026-12-28):** 공식 웹 옥션을 새 탭으로 연다. 이름과 그림(`Menu/auction.png`)은 앱의 것이다. 주소는 `AuctionModel` 에만 있어 웹에 한 번 더 적었다. 바뀌면 함께 고친다.
- **도구에 허수딜 기록이 있다(웹 2026-12-28, 데스크톱 12-29):** 읽고 셈하는 것은 Core 의 `DummyEntry`, `DummyDamage`, `DummyDoping`, 글은 `DummyDamageModel`, `DummyDamageText` 에 있다. 받는 규칙과 상태 줄의 글은 `DummyModel` 과 `dummy-damage.js` 에 따로 있어 함께 고친다. 안개 숲 수련장의 설정(방어율 380% 등)은 `DummyDoping` 에 정해 두었다. 장비에서 읽은 공격력%로 셈하고, 피해량을 적지 않아도 물약마다의 증가율이 나온다.
- **개요에 실전 예상 DPS 와 내 허수딜이 있다(웹 2026-12-28, 데스크톱 12-29):** 둘 다 Core 의 `DpsLine` 을 쓴다. 지난 날짜의 개요에는 두지 않는다.
- **HEXA 탭에 지금까지 쓴 솔 에르다와 조각이 생겼다(2026-12-27):** 셈과 문구는 Core 의 `HexaSpending` 에 있고 데스크톱과 웹에 함께 넣었다. 새 직업이나 코어가 생기면 이름과 드는 수를 더한다.
- **보스컷, 만료일, 일정 이름, 장비 규칙을 Core 로 옮겼다:** 이제 웹에서 써도 된다. 데스크톱의 화면은 그대로다.
  - 보스컷: `BossCutModel`(칸에 적을 말과 결과), `BossCutText`(설명과 출처), 남은 보스는 `CharacterScheduler.RemainingBosses()`. 색은 `BossVerdict` 를 보고 웹에서 정한다. 보스컷을 보이는 화면에는 `BossCutText` 의 설명과 출처를 모두 둔다. `BossCutModel` 에 넘기는 조회 시각은 적힌 시간대 그대로 보이므로, 서버에서는 한국 시각으로 바꿔 넘긴다.
  - 만료: `ItemExpiry` 의 `BadgeText`, `DateText`, `DaysLeft` 와 `ExpirationItem.Urgency`. 서버의 시간대와 관계없이 한국 시각이다.
  - 일정 이름: `SchedulerNames.Shorten`. 거르기 전의 묶음을 통째로 넘겨야 필터를 바꿔도 이름이 그대로다.
  - 장비: `ItemEquipment` 의 `Preset`, `PresetTitle`, `DifferenceText`, `ComparePresets`, 칸의 점은 `EquippedItem.IsSameGear`, 상세와 옵션 표는 `ItemDetail.From`. 색은 등급 이름을 보고 웹에서 정한다. `Equipment/EquipmentSlots.cs` 와 `Overview/StatGroup.cs` 는 웹이 연결해 쓰므로 옮기지 않았다.
- **성장과 기록의 전투력을 프리셋별로 나눴다:** 선, 요약, 고르는 칸의 규칙은 Core 의 `PresetPower` 와 `DayLog` 에 있고, 글은 `Growth/PresetPowerText.cs` 와 `History/HistoryText.cs` 를 연결해 쓴다. 정한 것에 없어 만들면서 고른 것은 [web-tabs/history.md](web-tabs/history.md#프리셋별로-나누기-2026-12-24-결정)에 적었다.
- **보스 칸에 배율이 생겼다(2026-12-25):** 레벨, 방어율, 포스를 곱한 값과 내역이다. 웹에도 함께 넣었다(`BossCutCell.Rates`). 2026-12-29 부터 방무 물약을 켜면 "물약 뒤" 줄이 생기고, 페이즈마다 다르면 평균을 앞에 적는다. 물약으로만 방무가 채워지면 "노도핑 방무 부족"과 내 도핑만 나온다. 하드 루시드와 하드 벨로나의 HP 도 고쳤다.
- **점검, HEXA, 심볼, 스킬, 만료가 달라졌다(2026-12-25):** 점검은 받지 않은 자료의 이름을 늘 적고 한벌옷의 하의를 비었다고 하지 않는다. HEXA 이벤트 레벨, 지금 올릴 수 있는 심볼, 스킬의 다음 레벨, 칭호의 만료를 보인다. 웹에도 함께 넣었다.
- **소식 화면이 생겼다(2026-12-25):** 도구의 맨 위에서 진행 중인 이벤트, 업데이트, 공지를 본다. 웹에도 있다. 실제 응답은 보지 못했다. "받지 못했습니다"가 나오면 `NoticeList.cs` 가 읽는 목록의 키부터 본다.
- **개요의 전투 보조 스탯, 장비 상세의 특수 반지 레벨과 가위 횟수(2026-12-25):** 이미 받던 응답에서 읽는다. 웹에도 있다.
- **데스크톱의 동작을 고쳤다(2026-12-25):** 강화 통계의 멈춤과 실패 안내가 남는다. 그림을 못 받은 카드는 직업 그림을 보인다. 일정의 필터를 저장한다. 닉네임으로 더한 캐릭터는 일정을 부르지 않는다. 보스컷의 필요 전투력은 올리고 내 전투력은 내려 적는다(웹도 같다).
- **보스컷의 출처 글이 터치에도 맞다:** "마우스를 올리거나 칸을 누르면"으로 고쳤다(`BossCutText.Source`).
- **오래 접속하지 않은 캐릭터와 프리셋이 없던 때의 장비(2026-12-26):** 까닭을 알리고, 그때의 장비는 프리셋 1 로 보인다. 웹에도 함께 넣었다. 둘 다 넥슨 공지를 보고 만들었고 실제 응답은 보지 못했다. 규칙은 [design.md](design.md)의 "호출"과 "저장과 읽기"에 있다.
- **일정은 오래되면 다시 받는다:** 탭을 열거나 창으로 돌아올 때 15분이 지났으면 일정 한 건만 부른다. 웹도 같은 규칙이면 된다.

앱을 맡은 쪽에 (2026-12-24):

- **웹의 흐름을 고친 것을 데스크톱에도 맞췄다(2026-12-28):** 키 화면, 고르기의 숨김, 개요의 조회 시각, 일정으로 열기, 다시 받기, 주간 보스, 보스컷의 물약, 강화 통계의 받지 않은 날, 기록 탭의 하루 받기다. 남은 차이는 [design.md](design.md) 의 "데스크톱과 다른 곳"에 있다.
  - 데스크톱에 아직 없는 것: 매물 추옵 계산의 캡처 읽기
  - 앱을 켤 때 날짜별 기록을 저절로 받지는 않는다. 하루 한 번 갱신은 최신 값만 받는다
- **데스크톱을 웹에 더 맞췄다(2026-12-30):** 실제 넥슨 그림과 앱 창으로는 아직 보지 못했다.
  - 즐겨찾기를 여러 캐릭터에 켤 수 있고, 레벨 250 미만은 처음부터 숨긴다
  - 하루 호출 횟수를 키마다 센다
  - 보스컷의 긴 설명은 "숫자 보는 법"에 접고, "물약 고르기"는 "내 전투력" 줄에 둔다. 보스 칸과 계산 근거는 누르거나 키보드로도 연다
  - 주간 보스의 고르는 칸에서 닉네임으로 더한 캐릭터를 뺐다
  - 스킬의 묶음을 고르면 목록이 맨 위로 가고, 장비 칸을 화살표로 옮겨 다닌다
  - 좁은 배너에서도 내 캐릭터를 세운다. 규칙은 `BannerLayout.cs` 와 웹의 `banner.js` 에 따로 있어 함께 고친다
- **웹이 `MapleDock.Core` 를 참조한다:** 모델과 `Endpoint.Decode` 의 공개 형식을 바꾸면 웹 시험이 깨질 수 있다. 깨지면 그대로 병합하고 여기에 적어 주면 웹 쪽에서 맞춘다.
- **디자인은 Mac, 윈도우, 웹이 하나다(사용자 결정):** 데스크톱의 화면, 문구, 규칙이 기준이고 웹이 따라간다. 데스크톱은 네이티브로 두고 화면을 웹뷰로 바꾸지 않는다. 화면을 크게 고치면 여기에 적어 달라. 웹 쪽에서 맞춘다.
- **웹이 `MapleDock.App` 의 파일을 그대로 쓴다:** `Overview/StatGroup.cs`, `Equipment/EquipmentSlots.cs`, `Hexa/SymbolsModel.cs`, `Growth/HistoryRange.cs`, `Growth/GrowthText.cs`, `Growth/PresetPowerText.cs`, `History/HistoryText.cs`, `Shared/GameDateText.cs`, `Shared/MapleImage.cs`, `Shared/Icons.axaml`, `THIRD-PARTY-NOTICES.txt`, `MapleDock.ico`, `Assets` 의 `Hero`·`Fonts`·`Empty`(character, history, offline)·`Potion`·`Menu`(`MapleDock.Web.csproj` 에 적은 것). 색은 `Shared/Theme.axaml`, `Shared/ThemeBrushes.cs` 와, 보스 얼굴의 주소와 자리는 `Shared/BossArt.cs` 와 견준다. 디자인이나 이 파일들을 바꾸면 웹 시험이 깨질 수 있다. 깨지면 그대로 병합하고 적어 달라.
- **옮겨 적은 파일이 바뀌면 웹 시험이 알린다:** `web/MapleDock.Web.Tests/ported.test.mjs` 에 파일마다 값과 옮긴 곳을 적었다. 실패하면 달라진 것을 웹에 옮기고 실패 문구의 새 값을 적는다. 무엇이 달라졌는지는 가리지 못한다. 대표적인 것: `Characters/BannerLayout.cs`(배너의 자리), `Characters/TabBarFit.cs`(탭 줄이 줄어드는 차례), `Hexa/HexaModel.cs`(HEXA 의 구역), `Hexa/SchedulerModel.cs`(거르기와 끝낸 수), `CharacterModel.RefreshOldScheduleAsync`(일정을 다시 받는 때), `CharacterModel.ShowDayAsync`(이날 보기), `GameDateText.LongText`(날짜 줄), `Hexa/ExpirationModel.cs`(만료의 종류와 급한 정도의 색), `MainModel.Rebuild`(월드와 캐릭터의 순서), `CharacterPickerModel.LoadImagesAsync`(카드의 그림을 받는 규칙. 웹은 버튼을 눌러야 받는다), `EnhancementPage.cs`·`SnapshotLoader.EnhancementPagesAsync`·`Storage/Enhancement.cs`(강화 이력을 읽고 세는 규칙), `EnhancementModel.cs`(강화 통계의 숫자가 든 문구), `Growth/GrowthModel.cs`(성장의 상태와 요약), `Growth/LineChart.cs`(차트의 눈금과 점 솎기), `BackfillRunner.cs`(기록 채우기의 차례와 알림), `History/HistoryModel.cs`(기록의 거르기와 줄 수)는 웹에 옮겨 적었다. `EnhancementView.axaml`, `HistoryModel.cs`, `HistoryView.axaml`, `CharacterModel.cs` 에 적힌 문구는 웹 시험이 견준다. 바꾸면 여기에 적어 달라.
- **스킬 탭을 웹에 옮겨 적었다:** 고르기와 검색(`SkillsModel` 의 `Rebuild`, `Update`, `Matches`)은 웹 시험이 파일이 바뀐 것만 알리고, 규칙이 같은지는 가리지 못한다. 묶음 이름은 Core 의 `SkillTitles` 를 함께 쓴다.
- **스킬 설명의 `secondary` 가 화면에 듣지 않는 것으로 보인다:** `SkillsView.axaml` 은 설명에 `secondary` 를 달았지만 캡처에서는 효과와 같은 색이다. 웹은 보이는 대로 맞췄다.
- **데스크톱의 원칙은 그대로다:** 서버를 두지 않고 키와 자료를 기기 밖으로 보내지 않는다. 웹의 원칙은 [plan.md](plan.md)의 "지키는 것"에 따로 적었다.

## 다음에 할 것

새로 만들 기능의 차례와 까닭은 [next-features.md](next-features.md) 에 있다. 아래는 2026-12-24 에 데스크톱과 웹을 함께 훑어 정한 것 가운데 남은 것이다. 근거가 된 코드는 그때의 `main` 이다.

**웹 (웹 쪽)**

데스크톱의 탭 열과 강화 통계, 소식, 이날 보기가 모두 `main` 에 있고 배포했다(2026-12-25). 세팅 탭, 소식, 강화 통계의 장비별 표, 기록의 달라진 스탯은 실제 키로 열어 보지 못했다. 나머지는 PC 의 Chromium 에서 모두 열어 봤다.

1. 실제 폰과 Safari, Firefox 에서 써 본다. 소식 화면은 실제 키로 열어 카드 셋이 채워지는지, 세팅 탭은 하이퍼스탯과 어빌리티와 세트 효과가 모두 나오는지 본다(명세만 보고 만들었다). 폰은 폭만 흉내 내 봤다. 다른 사람에게 주소를 알리기 전에 한다
2. 강화 통계에서 파괴가 있는 날의 수가 게임과 맞는지 본다. 본 기간(30일)에는 파괴가 없었다

사용자가 정할 것은 [web-tabs/README.md](web-tabs/README.md#사용자가-정할-것)에 추천과 함께 모아 두었다.

장비 프리셋은 데스크톱처럼 셋을 견줘 보이려고 그대로 보낸다. 대신 장비 탭을 열 때만 받는다.

**데스크톱 (앱 쪽)**

1. 무기의 소울 잠재능력과 어센틱 스펙트럼은 명세만 보고 읽게 했다(2026-12-25). 실제 값이 처음 오면 장비 상세와 기록 탭의 심볼 줄을 원문과 견준다

**사용자**

- 넥슨에 묻기: 방문자가 자기 키를 브라우저에 넣는 웹이 괜찮은지
- 윈도우 PC 에서 1.1.0 을 켜 보기
- 2026-12-29 에 고친 것 가운데 자동 시험이 보지 못한 것: 윈도우의 창 자리와 Mac 옥션의 끊긴 네트워크([qa-checklist.md](qa-checklist.md))
