# MapleDock 웹

메이플스토리 캐릭터의 개요, 장비, 스킬, 심볼, HEXA, 세팅, 성장, 날짜별 기록, 만료일, 일정과 여러 캐릭터의 주간 보스, 계정의 강화 통계, 홈페이지의 소식을 브라우저에서 보고, 매물의 추가옵션이 몇 급인지 계산하는 웹 버전(가칭)입니다. 응답을 읽는 코드는 데스크톱과 같은 `windows/MapleDock.Core` 를, 그림과 서체와 표시 규칙은 `windows/MapleDock.App` 의 파일을 그대로 씁니다.

## 구조

- **방문자의 키는 서버로 오지 않습니다.** 방문자의 NEXON Open API 키는 브라우저에만 저장해 키 지우기를 누를 때까지 다음에도 쓰고, 넥슨도 브라우저가 직접 부릅니다.
- **키가 없으면 서버가 대신 부릅니다.** 서버에 기본 키를 두면 키 없는 방문자도 닉네임으로 캐릭터의 개요, 장비, 심볼, HEXA를 봅니다. 나머지는 누르면 키를 넣는 창이 뜹니다. 이때만 닉네임과 `ocid` 가 서버를 거쳐 넥슨으로 갑니다. 받은 것은 서버의 메모리에만 10분 두고 로그에 남기지 않습니다. 서버는 이 화면에 쓰는 일곱 가지 호출만 받고, 방문자 한 명과 전체의 호출 수에 한도를 둡니다([기준과 한도](../docs/design.md#웹)). 키를 넣은 방문자는 이 길을 쓰지 않습니다.
- **앞에는 Cloudflare Workers 가 섭니다.** 파일은 앞단이 바로 주고, 첫 화면과 화면 조각, 키 없는 방문자의 조회만 서버로 넘깁니다. 비밀값을 정해 두면 서버는 앞단이 보낸 요청만 받고, 앞단이 적은 주소로 방문자를 가릅니다. 앞단은 로그를 남기지 않고, 한 주소에서 1분에 지나치게 많이 부르면 막습니다.
- **화면은 서버가 그립니다.** 브라우저가 넥슨 응답을 보내면 HTML 조각으로 돌려주고, 저장하거나 로그에 남기지 않습니다.
- **`ocid` 는 받은 곳에만 돌려보냅니다.** `ocid` 에는 키의 일부가 들어 있을 수 있습니다. 방문자의 키로 받은 것은 넥슨에만 보내고, 서버가 기본 키로 받은 것은 봉해서 줍니다. 키를 넣거나 지우면 추가한 캐릭터를 닉네임으로 다시 찾습니다.
- **그릴 때는 식별자를 보내지 않습니다.** `ocid` 에는 키의 일부가 들어 있을 수 있어 브라우저가 번호로 바꿔 보내고, `account_id` 는 뺍니다. 유니온은 화면에 쓰는 값만 골라 보내고, 챔피언으로 둔 캐릭터의 이름은 뺍니다.
- **화면은 데스크톱과 같습니다.** 서버가 Razor 로 그린 HTML 에 작은 ES 모듈(`wwwroot`)이 동작을 붙입니다. 프레임워크와 번들러는 쓰지 않습니다.
- **닉네임으로 추가한 캐릭터도 브라우저에만 있습니다.** 다시 열 때 쓰려고 `ocid`, 이름, 월드, 직업, 레벨을 키처럼 `localStorage` 에 두고, 키 지우기를 누르면 함께 지웁니다.
- **즐겨찾기와 숨긴 캐릭터, 주간 보스와 강화 통계에서 고른 것은 브라우저에만 있습니다.** `ocid` 대신 되돌릴 수 없게 바꾼 값을 `localStorage` 에 둡니다.
- **일정의 거르기와 보스컷에서 켠 물약도 브라우저에 저장합니다.** 일정을 그릴 때 물약의 이름을 서버로 보내 셈하고, 서버에는 남기지 않습니다. 키 지우기를 누르면 지웁니다.
- **매물 캡처는 브라우저가 읽습니다.** 매물 추옵 계산에 붙여넣은 그림은 보내지 않고, 읽은 숫자와 고른 주스탯만 서버로 보내 급을 셉니다. 클립보드는 붙여넣을 때만 읽습니다. 글자 인식기(`wwwroot/ocr`, 약 7.5MB)는 처음 쓸 때만 우리 서버에서 받습니다. [Tesseract.js](https://github.com/naptha/tesseract.js) 7.0.0 과 core 7.0.0, `@tesseract.js-data` 의 kor·eng 1.0.0(`4.0.0_best_int`)을 고치지 않고 넣었습니다.
- **성장과 기록 탭의 날짜별 기록도 브라우저에만 있습니다.** IndexedDB 에 30일까지 두고, 키 지우기를 누르면 함께 지웁니다. 캐릭터 이름과 `ocid` 는 넣지 않습니다.
- **유니온은 버튼을 눌러야 받습니다.** 세팅 탭의 버튼에 호출 수(4건)를 적고, 받은 것은 그 창에만 있어 새로고침하면 사라집니다.
- **캐릭터 그림의 주소도 브라우저에만 있습니다.** 카드에 쓰려고 창을 닫거나 키를 지울 때까지 `sessionStorage` 에 둡니다.
- **뒤로 가기와 새로고침으로 보던 화면에 돌아옵니다.** 보던 캐릭터는 주소에 적지 않고, 같은 값으로 바꿔 브라우저의 방문 기록에만 둡니다.

## 실행

```bash
cd web
ASPNETCORE_ENVIRONMENT=Development dotnet run --project MapleDock.Web  # http://localhost:5000, 화면을 고치며 볼 때
dotnet run --project MapleDock.Web.Tests
node --test MapleDock.Web.Tests/*.test.mjs
```

브라우저 시험(`e2e.mjs`)은 웹을 창 없는 Chrome 으로 써 봅니다. 배포할 때처럼 게시한 웹을 띄워 놓고 다른 터미널에서 돌립니다. 위의 `Development` 로 띄운 웹은 파일을 압축하거나 브라우저에 오래 두지 않아, 첫 화면의 크기와 모듈의 캐시를 보는 두 건이 늘 실패합니다.

```bash
cd web
dotnet publish MapleDock.Web -c Release -o ../dist/web
(cd ../dist/web && dotnet MapleDock.Web.dll --urls http://localhost:5000)
```

```bash
node web/MapleDock.Web.Tests/e2e.mjs http://localhost:5000
```

`e2e.mjs` 는 Chrome 과 `openssl` 이 있어야 합니다. CI 에서는 만든 이미지를 띄워 돌립니다. 넥슨 Open API 는 가짜 서버로 대신하므로 키가 필요 없습니다. 환경 변수 `CI` 가 있으면 홈페이지의 월드와 직업 그림도 부르지 않습니다. Chrome 이 macOS 의 기본 위치에 없으면 `CHROME` 에 실행 파일 경로를 적고, 스크린샷을 남기려면 주소 뒤에 폴더를 적습니다. 서버의 마지막 기록 날짜가 한국 시각 02:00 에 바뀌므로, 성장과 기록을 보는 사이에 02:00 이 지나겠으면 지날 때까지(6분 아래) 기다렸다가 봅니다.

이미지는 리포 루트에서 만듭니다. `PORT` 로 받은 포트(없으면 8080)로 듣습니다.

```bash
docker build --platform linux/amd64 -f web/Dockerfile -t maple-dock-web .
docker run --rm -p 8080:8080 maple-dock-web
```

앞단(`edge`)은 웹을 게시해 띄운 채로 이 컴퓨터에서 돌려 봅니다. Cloudflare 계정은 필요 없습니다.

```bash
cd web/edge
npm ci --ignore-scripts
node files.mjs ../../dist/web http://localhost:5000
WRANGLER_SEND_METRICS=false npx wrangler dev --var ORIGIN:http://localhost:5000  # http://localhost:8787
```

`FRONT_SECRET` 이 없다는 경고는 웹을 잠그지 않았으면 지나쳐도 됩니다. 잠근 채로 보려면 `files.mjs` 를 돌린 뒤 웹은 `Front__Secret`, 앞단은 `FRONT_SECRET` 환경 변수에 같은 값(32자부터)을 주고 다시 띄웁니다.

이 주소로도 `e2e.mjs` 를 돌릴 수 있습니다. 이 컴퓨터의 앞단은 파일을 약하게 압축해, 첫 화면의 크기를 보는 한 건은 늘 실패합니다.

배포는 [infra](infra) 에 있습니다.
