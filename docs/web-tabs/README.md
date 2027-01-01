# 웹의 남은 탭

데스크톱에 있고 웹에 아직 없는 화면을 만들 때 보는 문서다. 이 폴더와 리포만으로 이어서 만들 수 있게 적었다. 2026-12-24 의 `main` 을 보고 적었으니, 코드와 어긋나면 코드가 맞다. 새로 적은 코드는 대부분 빌드해 보지 않았고, 무엇을 돌려 봤는지는 문서마다 끝에 적었다.

웹의 구조와 실행은 [web/README.md](../../web/README.md), 지금 누가 무엇을 하는지는 [status.md](../status.md), 정한 것은 [plan.md](../plan.md)에 있다.

## 탭과 상태

| 차례 | 화면 | 문서 | 처음 열 때 넥슨 호출 | 상태 |
|---|---|---|---|---|
| 0 | 공용 변경 | [common.md](common.md) | | 만들었음 |
| 1 | 심볼, HEXA | [symbols-hexa.md](symbols-hexa.md) | 1건, 2건 | 만들었음 |
| 2 | 일정 | [scheduler.md](scheduler.md) | 1~3건 | 만들었음 |
| 3 | 스킬 | [skills.md](skills.md) | 12건 | 만들었음 |
| 4 | 만료 | [expiration.md](expiration.md) | 2~3건 | 만들었음 |
| 5 | 강화 통계 | [enhancement.md](enhancement.md) | 0건. 버튼을 누르면 7일 21건, 30일 90건, 90일 270건 이상. 소울 잠재능력을 켜면 하루에 1건 더 | 만들었음 |
| 6 | 성장 | [history.md](history.md) | 0건. 버튼을 누르면 90일 270건 이상 | 만들었음. 실제 키로 90일을 채워 봤다 |
| 7 | 기록 | [history.md](history.md) | 0건. 성장과 같은 기록을 쓴다 | 만들었음. 이날 보기는 하루에 2~3건 |
| 8 | 소식 | [design.md](../design.md) | 3건. 15분(키 없이는 10분) 안에 다시 열면 0건 | 만들었음. 실제 응답으로 봤다(2026-12-31) |
| 9 | 세팅 | [design.md](../design.md) | 3건. 유니온은 버튼을 누르면 4건 | 만들었음. 유니온만 실제 응답을 보지 못했다 |
| 10 | 주간 보스 | [design.md](../design.md) | 0건. 버튼을 누르면 고른 캐릭터마다 1건 | 만들었음. 실제 키로는 보지 않았다 |
| 11 | 매물 추옵 계산 | [design.md](../design.md) | 0건 | 만들었음. 데스크톱은 숫자를 직접 적는다 |
| 12 | 허수딜 기록 | [design.md](../design.md) | 0건. 저장하거나 "스탯 받기"를 누르면 스탯과 장비 가운데 없는 것만(많아야 2건) | 만들었음 |
| 13 | 캐릭터 비교 | [design.md](../design.md) | 0건. "비교하기"를 누르면 기본 정보, 스탯, 장비, HEXA 가운데 없는 것만(많아야 8건) | 만들었음. 실제 키로는 보지 않았다 |

- 건수는 개요(2건)를 거친 뒤의 수다. `basic` 이 없으면 한 건 는다. 하루 한도는 개발 단계 키로 1,000건이고 데스크톱과 같은 키를 쓰면 나눠 쓴다.
- 캐릭터 고르기의 `캐릭터 그림 채우기` 는 놓인 카드 가운데 그림을 모르는 캐릭터마다 `basic` 한 건을 부른다. 누르지 않으면 부르지 않는다.
- 소식, 주간 보스, 강화 통계, 캐릭터 비교, 매물 추옵 계산, 허수딜 기록은 캐릭터 탭이 아니라 사이드바 "도구"의 화면이다. 도구의 화면은 `app.js` 의 `toolScreens` 에 더한다. 모듈은 `open({ onRejectedKey })` 와 `clear()` 를 내보낸다. 뒤로 가기, F5, 키 지우기는 `app.js` 가 맡는다. 주간 보스처럼 캐릭터 목록이 있어야 쓰는 화면은 `needsList` 를 참으로 둔다. 목록이 없으면 고르기와 같은 빈 화면을 보이고, 목록이 오면 연다. 내 키가 있어야 쓰는 화면은 `needsKey` 를 참으로 두고, 머리 아래에 안내(`Guide`)를, 본문에 `own-key` 를 붙인다.
- 성장과 기록을 뺀 여덟 화면을 다 보면 한 명에 24건이고, 하루에 41명까지 본다(셈한 값). 절반은 스킬이 쓴다.

## 만드는 차례

모두 만들었다. 새 탭을 만들면 받기, 일부 실패, 개요 다시 그리기는 [common.md](common.md)의 것을 쓰고, `feature/` 브랜치와 PR 하나로 한다. 더하는 줄은 common.md 8절에 있다.

한 폴더에서 여럿이 동시에 만들면 브랜치를 나눌 수 없다. 그때는 브랜치 하나에 탭마다 커밋 하나로 하고, 공용 파일은 한 사람만 고친다.

시작할 때 [status.md](../status.md)의 "하는 중"에 적고, 끝나면 데스크톱과 다른 곳을 [design.md](../design.md)에, 앱에서 새로 가져다 쓰는 파일과 옮겨 적은 규칙을 status.md 의 "앱을 맡은 쪽에"에 더한다.

## 지키는 것

- **키와 식별자는 우리 서버로 보내지 않는다.** 키는 `sessionStorage`(그 창)와 `localStorage`(다음에 여는 창)의 `api-key` 에만 있고, `nexon.js` 와 새 창에 옮기는 `stored-key.js` 밖으로 나가지 않는다. `ocid`, `account_id` 는 조각의 본문, 주소, 저장소, 로그 어디에도 넣지 않는다. 키 없는 방문자의 `/nexon` 만 닉네임과 서버가 봉한 `ocid` 를 주소에 싣는다([design.md](../design.md#웹)).
- **받은 자료는 저장하지 않는다.** 서버도 브라우저도 그렇다. 키 없는 방문자에게 대신 받아 준 것만 서버의 메모리에 10분 둔다. 날짜별 기록은 브라우저에 30일까지, 카드의 그림 주소는 창을 닫을 때까지 둔다.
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

게시한 웹을 띄워 놓고, 다른 터미널에서 창 없는 Chrome 으로 써 본다. 위의 `Development` 로 띄운 웹에서는 첫 화면의 크기와 모듈의 캐시를 보는 두 건이 늘 실패한다. 넥슨은 가짜 서버로 대신해 키가 필요 없다. 탭 문서의 "브라우저로 볼 것"은 이 파일에 더한다. Chrome 과 `openssl` 이 있어야 한다. `web.yml` 을 손으로 돌리면 만든 이미지를 띄워 돌린다. `느림` 으로 시작하는 줄은 기다린 것이 끝내 오지 않은 자리다. 실패로 치지는 않지만 엉뚱한 것을 기다리는지 본다.

```bash
cd web
dotnet publish MapleDock.Web -c Release -o ../dist/web
(cd ../dist/web && dotnet MapleDock.Web.dll --urls http://localhost:5000)
```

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

- `1200x800/`, `1040x680/`, 가장 작은 창인 `1040x600/` 에 `1-3-Symbols.png` 처럼 탭마다 한 장씩 생긴다. 소식과 강화 통계는 `3-` 으로 시작한다. 빈 화면의 안내도 함께 나온다.
- 주소로 부르는 그림(장비, 스킬, 보스 얼굴)은 비어 있다.
- 자료는 `windows/MapleDock.Tests/App/ScreenCaptures.cs` 의 `Sample` 이다. 웹에도 같은 값을 넣으면 바로 견줄 수 있다.
- PowerShell 에서는 `$env:MAPLEDOCK_SHOTS = "…"` 로 먼저 정한다.

## 병합하기 전에 볼 것

1. 위의 빌드와 시험, `e2e.mjs`, 이미지 만들기
2. 데스크톱 그림과 견준 1200×800, 1040×680, 768, 360 폭의 화면
3. 처음 열 때의 넥슨 호출 수. 서체를 뺀 첫 화면의 전송량은 45KB 아래(`e2e.mjs` 가 본다). 탭의 모듈은 첫 화면에서 받지 않는다([common.md](common.md) 8절)
4. 512MiB 컨테이너에서 가장 큰 본문을 동시에 4건 보내도 죽지 않는지. 만료(짧은 항목 5,000개)는 아직 재지 않았다. 기록(2MiB 본문)은 컨테이너 대신 힙을 묶은 서버로 쟀다([history.md](history.md#post-fragmentshistory))

## 사용자가 정할 것

| 무엇 | 걸리는 화면 | 권하는 것 |
|---|---|---|
| 웹에만 있는 문구 | 성장, 기록 | history.md 의 "먼저 정할 것"에 있다 |
| 개요와 장비의 새로고침에도 15분 규칙을 걸까 | 모든 탭 | 건다. 데스크톱의 규칙이고 호출을 아낀다. 답이 없어 걸어 두었다 |
| 강화 이력도 브라우저에 남길까 | 강화 통계 | 날짜별 기록을 두기로 하면 같이 둔다. 지금은 남기지 않는다 |
