# 리포 루트에서 만든다: docker build --platform linux/amd64 -f web/Dockerfile -t maple-dock-web .
# 다른 플랫폼의 코드도 만들 수 있으므로 빌드는 만드는 기기의 플랫폼에서 한다.
FROM --platform=$BUILDPLATFORM mcr.microsoft.com/dotnet/sdk:10.0.405-noble AS build
WORKDIR /src
ENV DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
COPY . .
# 서버가 꺼져 있다 켜질 때 빨리 뜨도록 linux-x64 의 기계어를 미리 만들어 넣는다(ReadyToRun).
# 플랫폼은 -r 대신 ImageRuntime 으로 넘긴다. -r 은 Core 에도 걸리는데, Core 의 잠금 파일에 없는 플랫폼이라 복원이 멈춘다.
RUN dotnet publish web/MapleDock.Web -c Release -o /app -p:RestoreLockedMode=true -p:UseAppHost=false -p:ImageRuntime=linux-x64 -p:PublishReadyToRun=true

# 셸과 패키지 관리자가 없고 root 가 아닌 사용자로 돈다.
FROM mcr.microsoft.com/dotnet/aspnet:10.0-noble-chiseled
WORKDIR /app
COPY --from=build /app .
ENTRYPOINT ["dotnet", "MapleDock.Web.dll"]
