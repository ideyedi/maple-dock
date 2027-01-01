# MapleDock

메이플스토리 캐릭터 정보와 성장 기록, 공식 웹 옥션을 한 창에서 보는 Mac·윈도우 앱(가칭). 캐릭터 정보를 브라우저에서 보는 웹 버전도 이 리포에서 만듭니다.

- **키를 보내지 않는 앱:** API 키와 조회한 데이터는 기기에만 저장하고, 키는 넥슨에만 보냅니다. 키 없이 볼 때만 닉네임과 캐릭터 정보가 우리 서버를 거칩니다.
- **키를 받지 않는 웹:** 방문자의 키는 브라우저에만 둡니다. 서버에 기본 키를 두면, 키가 없는 방문자에게는 서버가 넥슨을 대신 불러 닉네임으로 찾은 캐릭터와 소식을 보여 줍니다.
- **공식 API 전용:** 캐릭터 데이터는 NEXON Open API 로만 조회합니다.
- **단순 웹 옥션:** 공식 웹 옥션 화면을 그대로 띄울 뿐 스크립트 주입, 자동 입력, UA 변경, 응답 수집을 하지 않습니다.

[Releases](https://github.com/ideyedi/maple-dock/releases/latest)에서 내려받습니다. 처음 여는 방법은 [시작하기](#시작하기)에 있습니다.

## 기능

Mac 과 윈도우가 같은 앱이라 기능도 같습니다.

| 화면 | 내용 |
|---|---|
| 캐릭터 | 계정 목록 불러오기, 닉네임으로 추가, 메이플 핸즈식 선택기, 즐겨찾기, 숨기기(레벨 250 미만은 처음부터) |
| 개요 | 기본 정보, 전투력, 실전 예상 DPS와 내 허수딜, 다음 목표 보스, 핵심 스탯, 경험치 바, 캐릭터 점검, 요약 복사 |
| 장비 | 5열 슬롯, 옵션 분해, 프리셋 1~3 비교, 스타포스·잠재 통계 |
| 스킬 | 0~6차, 하이퍼, 링크 스킬 |
| 심볼 · HEXA | 심볼, HEXA 코어와 다음 레벨·목표 레벨까지 드는 솔 에르다·조각, HEXA 스탯 |
| 세팅 | 하이퍼스탯과 어빌리티의 프리셋 비교, 남은 포인트와 명성치, 세트 효과와 다음 단계. 버튼을 누르면 유니온 레벨, 유니온 스탯과 아티팩트의 프리셋 비교, 공격대원 효과, 챔피언 휘장 |
| 성장 | 전투력(장비 프리셋별)·레벨·일일 성장량 차트, 다음 레벨 예상, 과거 기록 채우기 |
| 기록 | 날짜별 변화와 전투력이 오른 까닭, 지난 날짜 보기 |
| 만료 | 장비·칭호·펫·펫 장비·캐시·옵션의 만료일 |
| 일정 | 일일·주간·보스 현황, 보스 필터, 보스컷(내 스탯으로 셈한 데미지 배율과 노도핑·내 도핑 필요 전투력, 물약 고르기) |
| 소식 | 메이플스토리 홈페이지의 이벤트(남은 날), 업데이트, 공지 |
| 주간 보스 | 고른 캐릭터마다 이번 주에 끝낸 수와 남은 보스, 결정 값의 합 |
| 강화 통계 | 계정 전체의 스타포스·큐브·잠재능력 재설정. 공식 확률로 흔히 나오는 범위와 등급 상승 보장에 쌓은 횟수 |
| 매물 추옵 계산 | 경매장 매물의 추가옵션을 적으면 몇 급인지 계산 |
| 허수딜 기록 | 노도핑으로 잰 피해량과 시간으로 DPS와 도핑한 값, 물약마다의 증가율 |
| 캐릭터 비교 | 두 캐릭터의 스탯, 부위별 장비, HEXA 를 나란히 |
| 웹 옥션 | 공식 웹 옥션, 캐릭터 화면과 나란히 보기 |
| 설정 | API 키, 호출 한도, 옥션 로그인 유지(Mac)와 지우기, 오류 기록 |

웹은 월드별 캐릭터 고르기(즐겨찾기 여러 개, 숨기기, 닉네임으로 추가)와 개요, 장비, 스킬, 심볼, HEXA, 세팅, 성장, 기록, 만료, 일정, 소식, 주간 보스, 강화 통계, 캐릭터 비교, 매물 추옵 계산, 허수딜 기록이 앱과 같습니다. 매물 추옵 계산에 캡처를 붙여넣어 칸을 채우는 것은 웹에만 있습니다. 웹 옥션은 매물 추옵 계산에서 새 탭으로 엽니다. 다만 받은 강화 이력과 주간 보스의 일정, 유니온은 새로고침하면 사라지며, 성장의 날짜별 기록은 브라우저에 30일까지만 남습니다.

앱을 켜 두면 하루 한 번 최신 값을 받고, GitHub Releases 에 새 버전이 있으면 알립니다.

두 운영체제에서 다른 것은 옥션 로그인 유지뿐입니다. Mac 은 앱을 다시 켜도 로그인이 남고(설정에서 끌 수 있음), 윈도우는 넥슨 로그인 화면에서 "로그인 상태 유지"를 체크했을 때만 남습니다.

## 시작하기

1. 1.1.0 까지는 앱을 켜면 API 키를 넣는 화면이 나옵니다. 그다음 버전부터는 닉네임으로 바로 볼 수 있고, 스킬, 성장, 기록, 주간 보스, 강화 통계와 계정의 캐릭터는 키를 넣어야 나옵니다. 키를 넣으려면 **내 캐릭터 모두 보기**를 누릅니다.
2. **키 발급받기**로 [NEXON Open API](https://openapi.nexon.com/)를 열어 키를 발급받습니다.
3. 키를 붙여 넣고 저장하면 그 계정의 캐릭터를 불러옵니다. 다른 캐릭터는 왼쪽 위 **추가**에서 닉네임으로 더합니다.
4. 호출 한도는 개발 단계 키 기준(초당 5건, 하루 1,000건)입니다. 키의 한도가 다르면 **설정**에서 바꿉니다.

### 윈도우 (Windows 10·11, 64비트)

`MapleDock-win-x64.zip` 의 압축을 모두 푼 뒤 `MapleDock` 폴더의 `MapleDock.exe` 를 실행합니다. 설치 과정은 없고 .NET 도 따로 필요 없습니다. 압축 파일 안에서 바로 실행하면 켜지지 않습니다.

- 코드 서명이 없어 SmartScreen("Windows의 PC 보호") 경고가 뜰 수 있습니다. 릴리스 노트의 SHA-256 을 확인한 뒤 **추가 정보 > 실행**으로 엽니다.
- Windows 11 에는 WebView2 런타임이 들어 있습니다. Windows 10 에서 웹 옥션이 열리지 않으면 Microsoft WebView2 Evergreen 런타임을 설치해 주세요.
- 새 버전은 다른 폴더에 풀어도 됩니다. API 키와 기록은 그대로 남습니다.

### Mac (macOS 26 이상, Apple Silicon)

`MapleDock-mac.zip` 을 풀어 `MapleDock.app` 을 응용 프로그램 폴더로 옮깁니다. 공증을 받지 않아 처음에는 막힙니다. 한 번 연 뒤 **시스템 설정 > 개인정보 보호 및 보안**에서 **그래도 열기**를 눌러 주세요.

전에 SwiftUI 로 만든 MapleDock 을 썼다면 그 앱과 자료를 지운 뒤에 설치합니다. 번들 ID 가 같고, 기록을 옮기는 기능은 없습니다.

### 데이터 저장 위치

- **윈도우:** `%LocalAppData%\MapleDock` (`snapshots.sqlite`, `usage.json`, `settings.json`, DPAPI 로 암호화한 `key.bin`, 옥션 로그인이 든 `WebView2`)
- **Mac:** 키와 옥션 로그인 쿠키는 로그인 키체인, 나머지는 앱 샌드박스 안 Application Support 의 `MapleDock`

## 구조

- `windows/`: Mac·윈도우 공용 앱 (.NET 10, Avalonia, SQLite). 처음에 윈도우용으로 시작해 폴더 이름이 그대로입니다
  - `MapleDock.Core`: 응답 모델, API 클라이언트, 저장소, 갱신과 백필
  - `MapleDock.App`: 화면. 옥션은 윈도우에서 WebView2, Mac 에서 WebKit 으로 띄웁니다
  - `MapleDock.Tests` / `MapleDock.WindowsTests` / `MapleDock.MacTests`: 단위·화면·운영체제별 시험
- `web/`: 웹 버전 (.NET 10, ASP.NET Core). 응답 모델은 앱의 `MapleDock.Core` 를 같이 쓰고, Cloud Run 에 올리는 Terraform 은 `web/infra`, 그 앞에 두는 Cloudflare Workers 는 `web/edge` 에 있습니다
- `scripts/`: 배포 묶음과 API 키 형태 검사
- `docs/`: 기획, 설계, 릴리스 노트, 작업 프롬프트

## 빌드와 시험

[.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)가 필요합니다. Mac 에서는 Xcode 명령줄 도구도 있어야 합니다.

```sh
cd windows
dotnet restore MapleDock.slnx --locked-mode
dotnet build MapleDock.slnx --no-restore
dotnet run --no-build --project MapleDock.Tests
```

운영체제별 시험은 그 운영체제에서만 돌립니다.

```sh
dotnet run --no-build --project MapleDock.WindowsTests
dotnet run --no-build --project MapleDock.MacTests
```

앱 띄우기:

```sh
dotnet run --no-build --project MapleDock.App
```

웹을 띄우고 시험하는 방법은 [web/README.md](web/README.md)에 있습니다.

검사는 저절로 돌지 않습니다. 올리기 전에 아래의 키 검사와 고친 쪽의 시험을 로컬에서 돌립니다. GitHub Actions 의 `ci`(키 검사, 윈도우와 Mac 의 빌드와 시험, 배포 파일 묶기)와 `web`(웹의 빌드와 시험, 이미지로 하는 브라우저 시험)은 필요할 때 손으로 돌립니다. 쓰는 패키지에 알려진 취약점이 있으면 복원이 실패합니다.

데스크톱 시험은 진짜 오늘 날짜로 자료를 만듭니다. 한국 시각 0시나 2시까지 10분이 안 남았으면 지날 때까지 기다렸다가 시작합니다.

### 묶은 앱을 스스로 눌러 보기 (Mac)

```sh
./scripts/package-avalonia.sh com.ideyedi.MapleDock.qa
./scripts/qa.sh open
./scripts/qa.sh "click 스킬" idle "shot skills"
```

버튼을 누르고 화면을 그림으로 남깁니다. 명령은 `scripts/qa.sh` 위쪽에 있습니다. 조작하는 코드는 QA 용 묶음에만 들어가고, 릴리스 묶음에 섞이면 묶기가 멈춥니다. 키와 자료는 쓰는 앱과 따로 둡니다.

### API 키 형태 검사

올리기 전에 돌립니다.

```sh
COMMITS=origin/main..HEAD ./scripts/key-scan.sh
```

올릴 커밋과 아직 `git add` 하지 않은 새 파일까지 보고, 넥슨 API 키 형태가 섞여 있으면 값은 출력하지 않고 위치만 알린 뒤 실패합니다.

## 배포

릴리스 파일은 GitHub Actions(`.github/workflows/release.yml`)가 태그의 커밋으로 만들고 출처 증명을 붙입니다.

1. `windows/Directory.Build.props` 의 `Version` 을 올리고 `docs/releases/v1.2.3.md` 를 써서 `main` 에 병합합니다. SHA-256 자리에는 `{{MapleDock-win-x64.zip}}`, `{{MapleDock-mac.zip}}` 이라고 적어 둡니다.
   키 없이 보는 길을 넣으려면 리포의 비밀값 `LOOKUP_ADDRESS` 에 웹 서버의 주소(https)가 있어야 합니다. 직접 묶을 때는 환경 변수 `MapleDockLookup` 으로 줍니다. 없으면 키를 넣어야 쓰는 앱이 됩니다.
2. 버전에 `v` 를 붙인 태그를 올립니다. 태그와 버전이 다르면 멈춥니다.
3. 만들어진 초안 릴리스의 파일을 받아 확인한 뒤 공개합니다. 파일 이름이 다르면 앱의 새 버전 알림이 뜨지 않으므로 바꾸지 않습니다.

받은 파일이 이 저장소의 코드로 만들어졌는지는 [GitHub CLI](https://cli.github.com/)로 확인합니다. 1.0.0 은 개인 Mac 에서 묶어 올려 출처 증명이 없습니다.

```sh
gh attestation verify MapleDock-win-x64.zip --repo ideyedi/maple-dock
```

Mac 에서 직접 묶을 수도 있습니다. Microsoft 가 배포하는 .NET SDK 10.0.405 를 쓰고, 커밋하지 않은 변경이 있으면 중단됩니다. 번들 ID 가 `com.ideyedi.MapleDock` 이 아니면 쓰는 앱과 자료가 섞이지 않는 시험용 `MapleDock-test-mac.zip` 이 됩니다.

```sh
./scripts/package-windows.sh
./scripts/package-avalonia.sh com.ideyedi.MapleDock.test
```

## 주의 사항

- **비공식 개인 프로젝트:** 넥슨과 제휴·승인 관계가 없습니다.
- **API 키 보안:** 앱의 키는 로컬에 저장되지만 같은 OS 사용자 계정으로 실행되는 다른 프로그램은 읽을 수 있습니다. NEXON Open API 약관에 따라 본인 키를 공유하거나 타인의 키를 사용하지 마세요.
- **공개 리포 기여 기준:** 이슈·PR·테스트 자료에는 실제 API 키, `ocid`, 실제 캐릭터 데이터를 올리지 않고 지어낸 값만 사용합니다.

## 문서

- [진행 상황 (docs/status.md)](docs/status.md): 지금 하는 일과 서로 전할 말. 작업하기 전에 먼저 봅니다
- [기획 (docs/plan.md)](docs/plan.md)
- [설계 (docs/design.md)](docs/design.md)
- [기술을 고른 까닭 (docs/tech-choices.md)](docs/tech-choices.md)
- [화면 확인 목록 (docs/qa-checklist.md)](docs/qa-checklist.md)
- [웹 버전 (web/README.md)](web/README.md)
- [웹의 남은 탭 설계 (docs/web-tabs/)](docs/web-tabs/README.md)
- [윈도우 앱 점검 기록 (docs/windows-review-2026-12-23.md)](docs/windows-review-2026-12-23.md)
- [릴리스 노트 (docs/releases/)](docs/releases/)
- [초기 설계서와 변경 사항 (docs/first-draft.md)](docs/first-draft.md)
- [작업 프롬프트 (docs/prompts/)](docs/prompts/)

## 출처

- Data based on NEXON Open API
- 이미지 출처: 넥슨 메이플스토리
