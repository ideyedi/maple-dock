using MapleDock.Core.Models;
using MapleDock.Core.OpenApi;

namespace MapleDock.Core.Storage;

/// <summary>오늘 받지 않은 최신 값 하나.</summary>
/// <param name="Resource">저장할 때 쓴 이름.</param>
internal sealed record OutdatedLatest(string Ocid, string Resource);

public sealed partial class SnapshotStore
{
    /// <summary>
    /// 목록에 보이지 않거나 열어 본 적 없는 캐릭터의 값은 이만큼 묵은 뒤에야 다시 받는다.
    /// 넥슨의 30일 갱신 고지는 지키되, 보지 않는 캐릭터에 매일 호출을 쓰지 않는다.
    /// </summary>
    internal const int UnlistedRefreshDays = 25;

    /// <summary>저절로 갱신하지 않는 값을 두는 날수.</summary>
    internal const int UnrefreshedKeepDays = 30;

    /// <summary>지금 키의 계정에 있는 캐릭터. 일정은 이들의 것만 오고, 다른 캐릭터의 것을 부르면 늘 실패한다.</summary>
    private const string InAccount = "ocid IN (SELECT ocid FROM character WHERE origin <> 'manual')";

    /// <summary>저장해 둔 최신 값 중 받은 날이 <paramref name="today"/> 가 아닌 것을 오래된 것부터 고른다. 오늘 받지 못한 것은 뺀다.</summary>
    /// <remarks>
    /// 목록에 보이는 캐릭터 가운데 열어 본(스탯이 있는) 것은 매일 들어간다. 고르기에서 그림만 받았거나 주간 보스에서 일정만 받은 캐릭터,
    /// 숨기거나 목록에서 뺀 캐릭터, 이전 계정의 캐릭터는 받은 지 <see cref="UnlistedRefreshDays"/>일이 넘었을 때만 들어간다.
    /// 한 번도 조회하지 않은 것은 들어가지 않는다. 일정은 지금 계정의 캐릭터의 것만 넣는다.
    /// 버튼을 눌러야만 받는 것(<see cref="CharacterResource.OnRequest"/>)은 들어가지 않는다.
    /// </remarks>
    internal async Task<List<OutdatedLatest>> OutdatedLatestAsync(GameDate today) => [.. (await Run(() => database.Rows(
        $"""
        SELECT ocid, resource FROM latest
        WHERE (fetched_at < $start OR fetched_at >= $end) AND failed IS NOT $today
          AND (resource <> $scheduler OR {InAccount})
          AND (fetched_at < $overdue OR fetched_at >= $end
               OR ocid IN (SELECT ocid FROM character WHERE ocid NOT IN (SELECT ocid FROM hidden_character))
                  AND ocid IN (SELECT ocid FROM latest WHERE resource = $stat))
        ORDER BY fetched_at, ocid, resource
        """,
        row => new OutdatedLatest(row.GetString(0), row.GetString(1)),
        ("$start", today.Start.ToUnixTimeSeconds()), ("$end", today.AddDays(1).Start.ToUnixTimeSeconds()),
        ("$overdue", today.AddDays(1 - UnlistedRefreshDays).Start.ToUnixTimeSeconds()), ("$today", today.ToString()),
        ("$scheduler", CharacterResource.Scheduler.Name), ("$stat", CharacterResource.Stat.Name))).ConfigureAwait(false))
        .Where(item => !CharacterResource.OnRequest.Contains(item.Resource))];

    /// <summary>버튼을 눌러야만 받는 값과 지금 계정에 없는 캐릭터의 일정은 저절로 갱신하지 않으므로, 넥슨의 30일 갱신 고지에 맞춰 그만큼 묵으면 지운다.</summary>
    internal Task DiscardUnrefreshedAsync(GameDate today) => Run(() =>
    {
        var overdue = ("$overdue", (object)today.AddDays(1 - UnrefreshedKeepDays).Start.ToUnixTimeSeconds());
        foreach (var resource in CharacterResource.OnRequest)
        {
            database.Execute("DELETE FROM latest WHERE resource = $resource AND fetched_at < $overdue", ("$resource", resource), overdue);
        }
        var scheduler = CharacterResource.Scheduler.Name;
        database.Execute($"DELETE FROM latest WHERE resource = $resource AND fetched_at < $overdue AND NOT {InAccount}", ("$resource", scheduler), overdue);
        foreach (var key in decodedLatest.Keys.Where(key => key.Resource == scheduler || CharacterResource.OnRequest.Contains(key.Resource)).ToList()) decodedLatest.Remove(key);
    });

    /// <summary>키 없이 받은 것은 저절로 갱신하지 않으므로 같은 고지에 맞춰 지운다. 캐릭터는 목록에 남고, 열면 다시 받는다.</summary>
    public Task DiscardKeylessAsync(GameDate today) => Run(() =>
    {
        database.Execute(
            "DELETE FROM latest WHERE substr(ocid, 1, length($sealed)) = $sealed AND fetched_at < $overdue",
            ("$sealed", KeylessLookup.SealedPrefix), ("$overdue", today.AddDays(1 - UnrefreshedKeepDays).Start.ToUnixTimeSeconds()));
        foreach (var key in decodedLatest.Keys.Where(key => KeylessLookup.IsSealed(key.Ocid)).ToList()) decodedLatest.Remove(key);
    });

    /// <summary>오늘 받지 못했다고 적어, 같은 날 다시 켜도 부르지 않게 한다.</summary>
    internal Task MarkRefreshFailedAsync(OutdatedLatest item, GameDate today) => Run(() => database.Execute(
        "UPDATE latest SET failed = $today WHERE ocid = $ocid AND resource = $resource",
        ("$today", today.ToString()), ("$ocid", item.Ocid), ("$resource", item.Resource)));

    /// <summary>캐릭터를 찾지 못했으면 어느 종류를 불러도 실패하므로 그 캐릭터의 것을 모두 미룬다.</summary>
    internal Task MarkRefreshFailedAsync(string ocid, GameDate today) => Run(() => database.Execute(
        "UPDATE latest SET failed = $today WHERE ocid = $ocid", ("$today", today.ToString()), ("$ocid", ocid)));
}
