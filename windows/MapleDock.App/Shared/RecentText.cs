using MapleDock.Core.OpenApi;
using MapleDock.Core.Sync;

namespace MapleDock.App.Shared;

internal static class RecentText
{
    /// <summary>받은 지 얼마 안 돼 새로고침해도 부르지 않았을 때.</summary>
    public static string For(OpenApiClient client) => $"받은 지 {SnapshotLoader.IntervalOf(client).TotalMinutes:0}분이 안 돼 다시 부르지 않았습니다.";
}
