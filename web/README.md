# MapleDock 웹

메이플스토리 캐릭터의 개요와 장비를 브라우저에서 보는 웹 버전(가칭)입니다. 응답을 읽는 코드는 데스크톱과 같은 `windows/MapleDock.Core` 를, 그림과 서체와 표시 규칙은 `windows/MapleDock.App` 의 파일을 그대로 씁니다.

## 구조

- **키는 서버로 오지 않습니다.** 방문자의 NEXON Open API 키는 브라우저(`sessionStorage`)에만 두고, 넥슨도 브라우저가 직접 부릅니다.
- **서버는 그리기만 합니다.** 브라우저가 넥슨 응답을 보내면 HTML 조각으로 돌려주고, 저장하거나 로그에 남기지 않습니다.
- **식별자도 보내지 않습니다.** `ocid` 에는 키의 일부가 들어 있을 수 있어 브라우저가 번호로 바꿔 보내고, `account_id` 는 뺍니다.
- **화면은 데스크톱과 같습니다.** 서버가 Razor 로 그린 HTML 에 작은 ES 모듈(`wwwroot`)이 동작을 붙입니다. 프레임워크와 번들러는 쓰지 않습니다.
- **대표와 숨긴 캐릭터는 브라우저에만 있습니다.** `ocid` 대신 되돌릴 수 없게 바꾼 값을 `localStorage` 에 둡니다.

## 실행

```bash
cd web
ASPNETCORE_ENVIRONMENT=Development dotnet run --project MapleDock.Web  # http://localhost:5000
dotnet run --project MapleDock.Web.Tests
node --test MapleDock.Web.Tests/*.test.mjs
```

이미지는 리포 루트에서 만듭니다. `PORT` 로 받은 포트(없으면 8080)로 듣습니다.

```bash
docker build --platform linux/amd64 -f web/Dockerfile -t maple-dock-web .
docker run --rm -p 8080:8080 maple-dock-web
```

배포는 [infra](infra) 에 있습니다.
