# 웹의 남은 탭

데스크톱에 있고 웹에 아직 없는 화면을 만들 때 보는 문서다. 이 폴더와 리포만으로 이어서 만들 수 있게 적었다. 2026-12-24 의 `main` 을 보고 적었으니, 코드와 어긋나면 코드가 맞다. 새로 적은 코드는 대부분 빌드해 보지 않았고, 무엇을 돌려 봤는지는 문서마다 끝에 적었다.

웹의 구조와 실행은 [web/README.md](../../web/README.md), 지금 누가 무엇을 하는지는 [status.md](../status.md), 정한 것은 [plan.md](../plan.md)에 있다.

## 탭과 상태

| 차례 | 화면 | 문서 | 처음 열 때 넥슨 호출 | 상태 |
|---|---|---|---|---|
| 0 | 공용 변경 | [common.md](common.md) | | 바로 만들 수 있음. 나머지가 모두 이것을 기다린다 |
| 1 | 심볼, HEXA | [symbols-hexa.md](symbols-hexa.md) | 1건, 2건 | 바로 만들 수 있음 |
| 2 | 일정 | [scheduler.md](scheduler.md) | 1~3건 | 화면은 만듦. `character.js` 에 잇는 일이 남음([10절](scheduler.md#10-다른-탭과-함께-만지는-파일)). 보스 얼굴은 정할 때까지 첫 글자 |
| 3 | 스킬 | [skills.md](skills.md) | 12건 | 바로 만들 수 있음 |
| 4 | 만료 | [expiration.md](expiration.md) | 2~3건 | 바로 만들 수 있음 |
| 5 | 강화 통계 | [enhancement.md](enhancement.md) | 0건. 버튼을 누르면 7일 21건, 30일 90건, 90일 270건 이상 | 바로 만들 수 있음 |
| 6 | 성장 | [history.md](history.md) | 0건. 버튼을 누르면 90일 270건 이상 | 먼저 정할 것: 기록을 브라우저에 둘지. 만들기 전에 270건을 이어 받아 잰다 |
| 7 | 기록 | [history.md](history.md) | 0건. 성장과 같은 기록을 쓴다 | 앱 쪽을 기다림: 날짜를 견주는 코드를 SQLite 와 붓에서 떼기 |

- 건수는 개요(2건)를 거친 뒤의 수다. `basic` 이 없으면 한 건 는다. 하루 한도는 개발 단계 키로 1,000건이고 데스크톱과 같은 키를 쓰면 나눠 쓴다.
- 강화 통계는 캐릭터 탭이 아니라 사이드바 "도구"의 화면이다.
- 개요부터 일정까지 일곱 탭을 다 보면 한 명에 21건이고, 하루에 47명까지 본다(셈한 값). 절반 넘게 스킬이 쓴다.

## 만드는 차례

1. **한 사람이 [common.md](common.md)를 한 PR 로 넣는다.** 받기, 일부 실패, 개요 다시 그리기는 모든 탭이 같은 파일(`character.js`, `nexon.js`, `Fragments.cs`)에서 쓴다. 탭마다 따로 만들면 모양이 갈라지고 병합할 때마다 부딪친다.
2. **탭마다 `feature/` 브랜치와 PR 하나.** 1~4 는 나란히 만들어도 된다. 겹치는 줄은 [common.md](common.md) 8절에 있고 뒤에 병합하는 쪽이 맞춘다. 혼자 하면 표의 차례대로 한다(status.md 에 정한 차례와 같다). 심볼·HEXA 가 가장 작아 공용 변경이 맞는지 먼저 드러난다.
3. **강화 통계와 성장은 하나씩.** 뒤에서 수백 건을 받는 부분을 함께 쓴다(common.md 9절).
4. 기록은 성장과 앱 쪽 일이 끝난 뒤에 한다.

한 폴더에서 여럿이 동시에 만들면 브랜치를 나눌 수 없다. 그때는 브랜치 하나에 탭마다 커밋 하나로 하고, 공용 파일은 한 사람만 고친다.

시작할 때 [status.md](../status.md)의 "하는 중"에 적고, 끝나면 데스크톱과 다른 곳을 [design.md](../design.md)에, 앱에서 새로 가져다 쓰는 파일과 옮겨 적은 규칙을 status.md 의 "앱을 맡은 쪽에"에 더한다.

## 지키는 것

- **키와 식별자는 우리 서버로 보내지 않는다.** 키는 `sessionStorage` 에만 있고 `nexon.js` 밖으로 나가지 않는다. `ocid`, `account_id` 는 조각의 본문, 주소, 저장소, 로그 어디에도 넣지 않는다.
- **받은 자료는 저장하지 않는다.** 서버도 브라우저도 그렇다. 성장과 기록만 따로 정한다(아래 "사용자가 정할 것").
- **디자인은 데스크톱이 기준이다.** 색, 크기, 간격, 문구는 axaml 과 모델의 것을 쓰고, 달라야 하면 까닭을 적는다. 폭 700px 아래만 웹에서 정한다.
- **`windows/` 는 웹 쪽에서 고치지 않는다.** 필요한 것은 status.md 에 부탁한다.
- **실제 키로 자동 시험하지 않는다.** 시험은 가짜 응답으로 한다. 실제 키로는 사람이 화면에서 직접 본다.
- 시험 자료에는 지어낸 값만 쓴다. 공개 리포다. 커밋하기 전에 `scripts/key-scan.sh` 를 돌린다.
- `style` 속성과 인라인 스크립트를 쓰지 않는다. CSP 가 막고 시험도 실패한다.

## 새 컴퓨터에서

필요한 것:

- .NET SDK 10.0.405 (`web.yml` 이 쓰는 버전)
- Node. 24 에서 돌렸다. npm 패키지는 없다
- Mac 에서 데스크톱을 빌드하려면 Xcode 명령줄 도구
- 이미지까지 만들어 보려면 Docker. 탭을 만드는 데는 없어도 된다
- 화면을 눈으로 보려면 자기 NEXON Open API 키(개발 단계). 화면의 입력칸에만 넣고 파일에 적지 않는다. 클라우드 계정은 필요 없다

아래 명령은 모두 리포 루트에서 시작한다. 웹을 빌드하고 시험한다. 앞의 넷은 `web.yml` 과 같다.

```bash
cd web
dotnet restore MapleDock.Web.slnx --locked-mode
dotnet build MapleDock.Web.slnx --no-restore
dotnet run --no-build --project MapleDock.Web.Tests
node --test MapleDock.Web.Tests/*.test.mjs
ASPNETCORE_ENVIRONMENT=Development dotnet run --no-build --project MapleDock.Web  # http://localhost:5000
```

띄워 둔 웹을 창 없는 Chrome 으로 써 본다. 넥슨은 가짜 서버로 대신해 키가 필요 없다. 탭 문서의 "브라우저로 볼 것"은 이 파일에 더한다. Chrome 과 `openssl` 이 있어야 하고 CI 에서는 돌지 않는다.

```bash
node web/MapleDock.Web.Tests/e2e.mjs http://localhost:5000 "$HOME/mapledock-web-shots"
```

데스크톱의 화면을 그림으로 뽑아 견준다. 지어낸 자료로 채운 모든 화면이 나오고 키는 필요 없다. 폴더는 절대 경로로 준다.

```bash
cd windows
dotnet restore MapleDock.slnx --locked-mode
dotnet build MapleDock.slnx --no-restore
MAPLEDOCK_SHOTS="$HOME/mapledock-shots" dotnet run --no-build --project MapleDock.Tests -- -method "*화면_캡처*"
```

- `1200x800/`, `1040x680/` 에 `1-3-Symbols.png` 처럼 탭마다 한 장씩 생긴다. 강화 통계는 `3-` 으로 시작한다. 빈 화면의 안내도 함께 나온다.
- 주소로 부르는 그림(장비, 스킬, 보스 얼굴)은 비어 있다.
- 자료는 `windows/MapleDock.Tests/App/ScreenCaptures.cs` 의 `Sample` 이다. 웹에도 같은 값을 넣으면 바로 견줄 수 있다.
- PowerShell 에서는 `$env:MAPLEDOCK_SHOTS = "…"` 로 먼저 정한다.

## 병합하기 전에 볼 것

1. 위의 빌드와 시험, `e2e.mjs`, 이미지 만들기
2. 데스크톱 그림과 견준 1200×800, 1040×680, 768, 360 폭의 화면
3. 처음 열 때의 넥슨 호출 수. 서체를 뺀 첫 화면의 전송량은 60KB 이하
4. 512MiB 컨테이너에서 가장 큰 본문을 동시에 4건 보내도 죽지 않는지. 만료(짧은 항목 5,000개)와 기록(4MiB 본문)은 아직 재지 않았다. 본문에는 바꿔 적을 글자 20,000개의 상한(`Fragments.cs` 의 `MaxEscapes`)도 있는데, 탭의 자료로는 재지 않았다

## 사용자가 정할 것

| 무엇 | 걸리는 화면 | 권하는 것 |
|---|---|---|
| 날짜별 기록을 방문자의 브라우저(IndexedDB)에 30일까지 둘까 | 성장, 기록 | 둔다. 두지 않으면 새로고침할 때마다 90일에 270건을 다시 쓴다 |
| `키 지우기` 를 누르면 그 기록도 지울까 | 성장, 기록 | 지운다. 함께 쓰는 컴퓨터일 수 있다 |
| 보스 얼굴로 홈페이지의 공지 그림을 잘라 보일까 | 일정 | 정할 때까지 이름의 첫 글자로 두고 `faces.js` 와 CSP 변경을 뺀다. 나머지 화면은 같다 |
| 웹에만 있는 문구 셋 | 성장, 기록 | history.md 의 "먼저 정할 것"에 있다 |
| 개요와 장비의 새로고침에도 15분 규칙을 걸까 | 모든 탭 | 건다. 데스크톱의 규칙이고 호출을 아낀다. 답이 없으면 건다 |
| 강화 이력도 브라우저에 남길까 | 강화 통계 | 날짜별 기록을 두기로 하면 같이 둔다. 정하지 않아도 만들 수 있다 |

사용자가 자기 키로 확인할 것:

- **성장:** 90일 270건을 이어 받아 호출량 초과의 횟수와 걸린 시간을 본다. 자주 거절되면 간격부터 늘린다.
