using System.Text.Json;
using MapleDock.Core.Models;
using MapleDock.Core.OpenApi;
using MapleDock.Core.Storage;

namespace MapleDock.Core.Sync;

public sealed partial class SnapshotLoader
{
    /// <summary>저장해 둔 최신 값을 하루에 한 번 다시 받는다. 넥슨은 받은 데이터를 30일 안에 갱신하도록 요구한다.</summary>
    /// <remarks>
    /// 오늘 받은 것은 부르지 않으므로 중간에 멈춰도 다음에 남은 것부터 이어진다.
    /// 그 종류만의 오류면 그것만, 없는 캐릭터면 그 캐릭터의 것을 모두 내일로 미루고, 계속해도 소용없는 오류는 던진다.
    /// </remarks>
    /// <param name="refreshed">새로 받은 캐릭터의 ocid.</param>
    public async Task RefreshOutdatedAsync(IProgress<string>? refreshed = null, GameDate? today = null, CancellationToken cancellation = default)
    {
        var now = today ?? GameDate.Containing(DateTimeOffset.UtcNow);
        await store.DiscardOldOnRequestAsync(now).ConfigureAwait(false);
        var unknown = new HashSet<string>();
        foreach (var item in await store.OutdatedLatestAsync(now).ConfigureAwait(false))
        {
            if (unknown.Contains(item.Ocid)) continue;
            try
            {
                if (await RefreshAsync(item, now, cancellation).ConfigureAwait(false)) refreshed?.Report(item.Ocid);
            }
            catch (OpenApiException error) when (error.Failure == OpenApiFailure.InvalidIdentifier)
            {
                unknown.Add(item.Ocid);
                await store.MarkRefreshFailedAsync(item.Ocid, now).ConfigureAwait(false);
            }
            catch (Exception error) when (IsLimitedToResource(error))
            {
                await store.MarkRefreshFailedAsync(item, now).ConfigureAwait(false);
            }
        }
    }

    /// <summary>저장된 이름에 맞는 종류로 다시 받는다. 모르는 이름이면 부르지 않는다.</summary>
    private Task<bool> RefreshAsync(OutdatedLatest item, GameDate today, CancellationToken cancellation)
    {
        return Match(CharacterResource.Basic)
            ?? Match(CharacterResource.Stat)
            ?? Match(CharacterResource.ItemEquipment)
            ?? Match(CharacterResource.LinkSkills)
            ?? Match(CharacterResource.SymbolEquipment)
            ?? Match(CharacterResource.HexaMatrix)
            ?? Match(CharacterResource.HexaMatrixStat)
            ?? Match(CharacterResource.HyperStat)
            ?? Match(CharacterResource.Ability)
            ?? Match(CharacterResource.SetEffect)
            ?? Match(CharacterResource.PetEquipment)
            ?? Match(CharacterResource.CashItemEquipment)
            ?? Match(CharacterResource.Scheduler)
            ?? AllSkillGradeKeys.Select(grade => Match(CharacterResource.Skills(grade))).FirstOrDefault(task => task is not null)
            ?? Task.FromResult(false);

        Task<bool>? Match<T>(CharacterResource<T> resource) =>
            resource.Name == item.Resource ? RefreshOnceAsync(resource, item.Ocid, today, cancellation) : null;
    }

    private async Task<bool> RefreshOnceAsync<T>(CharacterResource<T> resource, string ocid, GameDate today, CancellationToken cancellation)
    {
        // 차례를 기다리는 사이 사용자가 새로고침했을 수 있다.
        if (await store.LatestFetchDateAsync(resource, ocid).ConfigureAwait(false) is { } fetchedAt && GameDate.Containing(fetchedAt) == today) return false;
        var endpoint = Endpoint.Character(resource, ocid);
        var body = await client.GetAsync(endpoint, CallPriority.Background, cancellation).ConfigureAwait(false);
        // 접속하지 않은 캐릭터는 값이 비어 올 수 있다. 사용자가 부르지 않은 갱신이 보이던 값을 지우지 않게 한다.
        if (resource.IsEmpty(endpoint.Decode(body)) && await store.HasContentAsync(resource, ocid).ConfigureAwait(false))
        {
            throw new OpenApiException(OpenApiFailure.DataNotReady);
        }
        await store.SaveLatestAsync(body, resource, ocid, DateTimeOffset.UtcNow).ConfigureAwait(false);
        return true;
    }

    /// <summary>그 캐릭터만의 오류라 다른 캐릭터는 계속 받아도 되는지.</summary>
    public static bool IsLimitedToCharacter(Exception error) =>
        error is OpenApiException { Failure: OpenApiFailure.InvalidIdentifier } || IsLimitedToResource(error);

    /// <summary>
    /// 가장 오래된 값부터 부르므로, 한 종류의 오류에 전체를 멈추면 그 뒤의 것은 끝내 갱신되지 않는다.
    /// 문서에 없는 오류는 키나 서버의 문제로 보고 멈춘다.
    /// </summary>
    private static bool IsLimitedToResource(Exception error) => error is JsonException or OpenApiException
    {
        Failure: OpenApiFailure.InvalidParameter or OpenApiFailure.DataNotReady or OpenApiFailure.MalformedResponse,
    };
}
