# 리포 루트에서 만든다: docker build --platform linux/amd64 -f web/Dockerfile -t maple-dock-web .
# 어느 CPU 에서나 도는 코드로 게시하므로 빌드는 만드는 기기의 플랫폼에서 한다.
FROM --platform=$BUILDPLATFORM mcr.microsoft.com/dotnet/sdk:10.0.405-noble AS build
WORKDIR /src
ENV DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
COPY . .
# 플랫폼(-r)을 넘기지 않는다. Core 의 잠금 파일에 없는 플랫폼이라 복원이 멈춘다.
RUN dotnet publish web/MapleDock.Web -c Release -o /app -p:RestoreLockedMode=true -p:UseAppHost=false

# 셸과 패키지 관리자가 없고 root 가 아닌 사용자로 돈다.
FROM mcr.microsoft.com/dotnet/aspnet:10.0-noble-chiseled
WORKDIR /app
COPY --from=build /app .
ENTRYPOINT ["dotnet", "MapleDock.Web.dll"]
