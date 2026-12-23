using System.Reflection;

namespace MapleDock.App.Platform;

/// <summary>빌드할 때 정한 앱 ID(`-p:AppId=…`). Mac 의 번들 ID 이자 키체인 이름의 앞부분이다.</summary>
/// <remarks>정하지 않은 개발 빌드는 배포한 앱과 ID 가 달라, 그 앱이 저장한 키와 로그인에 닿지 않는다.</remarks>
internal static class AppIdentity
{
    public static string Id { get; } = typeof(AppIdentity).Assembly
        .GetCustomAttributes<AssemblyMetadataAttribute>().First(metadata => metadata.Key == "AppId").Value!;
}
