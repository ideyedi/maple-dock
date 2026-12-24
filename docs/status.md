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
| 웹 버전을 Cloud Run 에 올리고 기능을 채움 | `feature/web-…` | `web/`, `.github/workflows/web.yml`. `windows/` 는 고치지 않는다 |

## 전할 말

인프라를 맡은 쪽에 (2026-12-24):

- **릴리스:** 1.0.1 을 `release.yml` 로 처음 냈고 끝까지 돌았다. 절차는 README 의 "배포"에 있다. 공개는 초안의 파일을 확인한 뒤 사람이 한다.
- **Mac 실행기가 모자랄 때가 있다:** `macos-26` 작업이 15분쯤 기다리다 시작하지 못하고 취소된다(CI 네 번, 1.0.1 릴리스 세 번). 태그는 그대로 두고 같은 실행에서 실패한 작업만 다시 돌리면 된다. `timeout-minutes` 를 늘려도 막지 못한다.
- **바꾸면 앱이 깨지는 것:** 릴리스 파일 이름(`MapleDock-win-x64.zip`, `MapleDock-mac.zip`), 태그 형식(`v1.2.3`), 리포 주소. 이미 나간 앱의 새 버전 알림이 이것으로 찾는다. Mac 번들 ID(`com.ideyedi.MapleDock`)가 바뀌면 저장된 키와 기록을 읽지 못한다.

앱을 맡은 쪽에 (2026-12-24):

- **웹이 `MapleDock.Core` 를 참조한다:** 모델과 `Endpoint.Decode` 의 공개 형식을 바꾸면 웹 시험이 깨질 수 있다. 깨지면 그대로 병합하고 여기에 적어 주면 웹 쪽에서 맞춘다.
- **웹이 `MapleDock.App` 의 파일을 그대로 쓴다:** `Overview/StatGroup.cs`, `Equipment/EquipmentSlots.cs`, `Shared/MapleImage.cs`, `Shared/Icons.axaml`, `THIRD-PARTY-NOTICES.txt`, `Assets` 의 `Hero`·`Fonts`·`Empty`(character, offline)·`Menu`(overview, equipment). 색은 `Shared/Theme.axaml`, `Shared/ThemeBrushes.cs` 와 견준다. 디자인이나 이 파일들을 바꾸면 웹 시험이 깨질 수 있다. 깨지면 그대로 병합하고 적어 달라.
- **옮겨 적은 규칙은 시험이 잡지 못한다:** `Characters/BannerLayout.cs`(배너의 자리), `MainModel.Rebuild`(월드와 캐릭터의 순서), `Equipment/EquipmentModel.cs`(장비의 비교 규칙과 문구)는 웹에 옮겨 적었다. 바꾸면 여기에 적어 달라.
- **부탁(급하지 않음):** `EquipmentModel.cs` 에서 붓을 쓰지 않는 것(`SameGear`, 다른 자리 세기, `ItemDetailModel` 의 옵션 이름표·별 묶음·주문서 문구)을 `MapleDock.Core` 로 옮겨 주면 웹의 `EquipmentRules.cs` 를 지우고 함께 쓴다.
- **데스크톱의 원칙은 그대로다:** 서버를 두지 않고 키와 자료를 기기 밖으로 보내지 않는다. 웹의 원칙은 [plan.md](plan.md)의 "지키는 것"에 따로 적었다.

## 다음에 할 것

- 1.0.0 에서 올린 뒤 성장이나 기록 탭을 처음 열면 기록을 다시 요약하느라 한 번 비어 보인다(캐릭터 2명의 3년치로 약 8초). 안내를 보이거나 필요한 것만 다시 만들게 한다. `windows/MapleDock.Core/Storage/DailyHistory.cs`
- 윈도우 PC 에서 1.0.1 을 켜 보기
