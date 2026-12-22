using MapleDock.Core.Models;

namespace MapleDock.Core.Storage;

/// <summary>오늘 받지 않은 최신 값 하나.</summary>
/// <param name="Resource">저장할 때 쓴 이름.</param>
internal sealed record OutdatedLatest(string Ocid, string Resource);

public sealed partial class SnapshotStore
{
    /// <summary>저장해 둔 최신 값 중 받은 날이 <paramref name="today"/> 가 아닌 것을 오래된 것부터 고른다. 오늘 받지 못한 캐릭터는 뺀다.</summary>
    /// <remarks>받은 시각만 보므로 숨기거나 목록에서 뺀 캐릭터도 들어가고, 한 번도 조회하지 않은 것은 들어가지 않는다.</remarks>
    internal Task<List<OutdatedLatest>> OutdatedLatestAsync(GameDate today) => Run(() => database.Rows(
        """
        SELECT ocid, resource FROM latest WHERE (fetched_at < $start OR fetched_at >= $end) AND failed IS NOT $today
        ORDER BY fetched_at, ocid, resource
        """,
        row => new OutdatedLatest(row.GetString(0), row.GetString(1)),
        ("$start", today.Start.ToUnixTimeSeconds()), ("$end", today.AddDays(1).Start.ToUnixTimeSeconds()), ("$today", today.ToString())));

    /// <summary>이 캐릭터는 오늘 받지 못했다고 적어, 같은 날 다시 켜도 부르지 않게 한다.</summary>
    internal Task MarkRefreshFailedAsync(string ocid, GameDate today) => Run(() => database.Execute(
        "UPDATE latest SET failed = $today WHERE ocid = $ocid", ("$today", today.ToString()), ("$ocid", ocid)));
}
