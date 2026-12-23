# MapleDock

메이플스토리 캐릭터 정보와 성장 기록, 공식 웹 옥션을 한 창에서 보는 Mac·윈도우 앱(가칭).

- **서버 없음:** API 키와 조회한 데이터는 기기에만 저장합니다.
- **공식 API 전용:** 캐릭터 데이터는 NEXON Open API 로만 조회합니다.
- **단순 웹 옥션:** 공식 웹 옥션 화면을 그대로 띄울 뿐 스크립트 주입, 자동 입력, UA 변경, 응답 수집을 하지 않습니다.
- **다크 테마:** 어두운 바탕(Mac 은 무채색, 윈도우는 남청색)에 메이플 주황(`#F68600`)을 일부에만 씁니다.

## 기능 현황

| 기능 | Mac | 윈도우 |
|---|---|---|
| 설정 (API 키, 호출 한도, 옥션 로그인 지우기) | 지원 | 지원 |
| 캐릭터 (계정 목록, 닉네임 추가, 메이플 핸즈식 선택기, 대표 캐릭터, 숨기기) | 지원 | 지원 |
| 개요 (기본 정보, 전투력, 핵심 스탯, 경험치 바, 캐릭터 점검, 요약 복사) | 지원 | 지원 |
| 장비 (5열 슬롯, 상세 툴팁·옵션 분해, 프리셋 1~3 비교, 통계) | 지원 | 지원 |
| 스킬 (0~6차, 하이퍼, 링크 스킬) | 지원 | 지원 |
| 성장 (전투력·레벨·일일 성장량 차트, 과거 기록 채우기) | 지원 | 지원 |
| 기록 (날짜별 변화 피드, 과거 날짜 보기) | 지원 | 지원 |
| 강화 통계 (계정 전체 스타포스·큐브·잠재 재설정) | 지원 | 지원 |
| 웹 옥션 (공식 웹 옥션 내장) | 지원 | 지원 |
| 하루 한 번 최신 값 자동 갱신 | 지원 | 지원 |
| 새 버전 알림 (GitHub Releases) | 지원 | 지원 |
| 웹 옥션 분할 뷰 | 지원 | 지원 |
| 앱을 다시 켜도 옥션 로그인 유지 | 지원 (설정에서 끌 수 있음) | 넥슨 로그인 화면에서 "로그인 상태 유지"를 체크한 경우 |
| 심볼 (`symbol-equipment`) | 지원 | 지원 |
| HEXA (`hexamatrix`, `hexamatrix-stat` 1~4슬롯) | 지원 | 지원 |
| 만료일 보드 (장비·펫·펫 장비·캐시·옵션) | 지원 | 지원 |
| 스케줄러 현황 (`scheduler/character-state`, 보스 필터) | 지원 | 지원 |

## 구조

- `MapleDock/`: Mac 앱 (SwiftUI, Swift Charts, App Sandbox 활성)
- `MapleDockCore/`: 플랫폼 중립 공용 Swift 패키지
  - `MapleModels`: 응답 모델, 날짜, 통계 계산
  - `MapleOpenAPI`: API 클라이언트, 호출 제한기, 키·사용량 저장소 인터페이스
  - `MapleStorage`: SQLite 저장소 (원본 deflate 압축 + `daily` 요약)
  - `MapleSync`: `SnapshotLoader`, 백필, 강화 이력 수집, 하루 한 번 갱신
  - `MapleUpdate`: 새 버전 확인
- `windows/`: 윈도우 앱 (.NET 10, Avalonia 12.2.2, SQLite, WebView2)
  - `MapleDock.Core`: Mac 과 같은 경계의 공용 로직
  - `MapleDock.App`: Avalonia 화면
  - `MapleDock.Tests` / `MapleDock.WindowsTests` / `MapleDock.MacTests`: 단위·화면·운영체제별 시험
- `scripts/`: 배포 묶음(윈도우 `package-windows.sh`, Mac `package-avalonia.sh`, SwiftUI 앱 `package.sh`)과 API 키 형태 검사(`key-scan.sh`)
- `docs/`: 기획, 설계, 초안, 작업 프롬프트

## 시작하기

1. [NEXON Open API](https://openapi.nexon.com/)에서 API 키를 발급받습니다.
2. 앱을 켜고 **설정**에서 API 키와 호출 한도(기본 개발 키: 초당 5건, 하루 1,000건)를 입력합니다.
3. 왼쪽 상단 버튼으로 계정 캐릭터를 불러오거나 닉네임으로 추가합니다.

### 데이터 저장 위치

- **Mac:** 키와 옥션 로그인 쿠키는 `/usr/bin/security` 경유 로그인 키체인, 데이터는 Application Support 의 `MapleDock/snapshots.sqlite`
- **윈도우:** `%LocalAppData%\MapleDock` (`snapshots.sqlite`, `usage.json`, `settings.json`, DPAPI 암호화 `key.bin`, `WebView2`)

### 공증 없는 Mac 앱 열기

Mac 배포본(`dist/MapleDock-mac.zip`)은 공증 없이 ad-hoc 서명과 hardened runtime 만 적용되어 있습니다. 처음 실행이 막히면 **시스템 설정 > 개인정보 보호 및 보안**에서 **그래도 열기**를 눌러 주세요.

### 윈도우 포터블 앱 실행

윈도우 배포본(`MapleDock-win-x64.zip`)은 .NET 런타임이 포함된 자체 포함 압축 파일입니다. 압축을 모두 푼 뒤 `MapleDock` 폴더의 `MapleDock.exe` 를 실행합니다. 압축 파일 안에서 바로 실행하면 켜지지 않습니다.

- 코드 서명이 없어 처음 실행 시 SmartScreen("Windows의 PC 보호") 경고가 뜰 수 있습니다. 릴리스 노트의 SHA-256 해시를 확인한 뒤 **추가 정보 > 실행**으로 열 수 있습니다.
- Windows 11 에는 WebView2 런타임이 기본 포함되어 있습니다. 구형 Windows 10 에서 웹 옥션이 열리지 않으면 Microsoft WebView2 Evergreen 런타임을 설치해 주세요.
- 데이터는 `%LocalAppData%\MapleDock` 에 저장되므로 새 버전 ZIP 을 다른 폴더에 풀어도 API 키와 기록은 유지됩니다. 옥션 로그인은 넥슨 로그인 화면에서 "로그인 상태 유지"를 체크했을 때만 남습니다.

## 빌드 · 테스트 · 패키징

### 공용 패키지 (MapleDockCore)

```sh
swift test --package-path MapleDockCore
```

### Mac 앱

- `MapleDock/MapleDock.xcodeproj` 를 Xcode 에서 열어 `MapleDock` 스킴을 빌드·실행합니다.
- 배포용 묶음 생성(커밋하지 않은 변경이 있으면 중단됩니다):

```sh
./scripts/package.sh
```

결과는 `dist/MapleDock-mac.zip` 에 저장되며 SHA-256, CDHash, 커밋 해시를 출력합니다.

### 윈도우 앱

GitHub Actions(`windows-latest`)에서 아래 명령으로 검증합니다.

```sh
cd windows
dotnet restore MapleDock.slnx --locked-mode
dotnet build MapleDock.slnx --no-restore
dotnet run --no-build --project MapleDock.Tests
dotnet run --no-build --project MapleDock.WindowsTests
dotnet publish MapleDock.App -c Release -r win-x64 --self-contained -p:RestoreLockedMode=true
```

GitHub Actions 는 빌드와 시험만 하고 파일을 올리지 않습니다. 배포용 `dist/MapleDock-win-x64.zip` 은 Mac 에서 묶습니다(커밋하지 않은 변경이 있으면 중단됩니다).

```sh
./scripts/package-windows.sh
```

### Avalonia 앱을 Mac 에서

`windows/` 의 앱은 Mac 에서도 빌드됩니다(Xcode 와 .NET 10 SDK 필요).

```sh
cd windows
dotnet run --project MapleDock.MacTests
../scripts/package-avalonia.sh <번들 ID>
```

번들 ID 가 `com.ideyedi.MapleDock` 이면 릴리스에 올리는 `dist/MapleDock-mac.zip`, 다른 ID 면 시험용 `dist/MapleDock-test-mac.zip` 이 나옵니다.

### 릴리스

1. `windows/Directory.Build.props` 의 `Version` 을 올려 `main` 에 병합합니다.
2. 병합한 `main` 에서 `package-windows.sh` 와 `package-avalonia.sh com.ideyedi.MapleDock` 을 돌립니다.
3. `docs/releases/` 의 글에 두 SHA-256 을 채워, 버전에 `v` 를 붙인 태그(`v1.0.0`)로 두 파일과 함께 올립니다. 태그 형식이나 파일 이름이 다르면 앱의 새 버전 알림이 뜨지 않습니다.

### API 키 형태 검사

```sh
./scripts/key-scan.sh
```

리포 파일에 넥슨 API 키 형태가 섞여 있으면 값은 출력하지 않고 위치만 알린 뒤 실패합니다.

## 주의 사항

- **비공식 개인 프로젝트:** 넥슨과 제휴·승인 관계가 없는 개인용 앱입니다.
- **API 키 보안:** 키는 로컬에 저장되지만 같은 OS 사용자 계정으로 실행되는 다른 프로그램은 읽을 수 있습니다. NEXON Open API 약관에 따라 본인 키를 공유하거나 타인의 키를 사용하지 마세요.
- **공개 리포 기여 기준:** 이슈·PR·테스트 자료에는 실제 API 키, `ocid`, 실제 캐릭터 데이터를 올리지 않고 지어낸 값만 사용합니다. PR 과 `main` push 시 `key-scan` 워크플로가 자동 실행됩니다.
- **윈도우 배포 시 고지:** WebView2 SDK 를 포함해 배포할 경우 해당 BSD 라이선스 문구를 함께 포함해야 합니다.

## 문서

- [기획 (docs/plan.md)](docs/plan.md)
- [설계 (docs/design.md)](docs/design.md)
- [초기 설계서와 변경 사항 (docs/first-draft.md)](docs/first-draft.md)
- [작업 프롬프트 (docs/prompts/)](docs/prompts/)

## 출처

- Data based on NEXON Open API
- 이미지 출처: 넥슨 메이플스토리
