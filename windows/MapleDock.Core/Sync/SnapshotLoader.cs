using System.Runtime.ExceptionServices;
using System.Text.Json;
using MapleDock.Core.Models;
using MapleDock.Core.OpenApi;
using MapleDock.Core.Storage;

namespace MapleDock.Core.Sync;

/// <param name="Finished">지나온 날짜 수. 건너뛴 날도 들어간다.</param>
/// <param name="Skipped">서버가 그날의 기록을 주지 않아 건너뛴 날짜 수.</param>
/// <param name="DetailTotal">빈 날을 다 채운 뒤 심볼·HEXA 를 더 받을 날짜 수. 그 전에는 0.</param>
public sealed record BackfillProgress(int Finished = 0, int Skipped = 0, int DetailFinished = 0, int DetailTotal = 0);

/// <summary>서버에서 받아 저장소에 넣는다. 저장된 것을 읽을 때는 키가 필요 없으므로 <see cref="SnapshotStore"/> 를 바로 쓴다.</summary>
public sealed partial class SnapshotLoader(OpenApiClient client, SnapshotStore store)
{
    /// <summary>스킬 화면에 쓰는 전직 차수. 높은 차수부터.</summary>
    public static IReadOnlyList<int> SkillGrades { get; } = [6, 5, 4];

    /// <summary>모든 스킬 차수(0~6 + 1.5/2.5 + 하이퍼). 기존 저장 키(`skill-4/5/6`)와 호환된다.</summary>
    public static IReadOnlyList<string> AllSkillGradeKeys { get; } = ["6", "5", "hyperactive", "hyperpassive", "4", "3", "2.5", "2", "1.5", "1", "0"];

    /// <summary>서버 데이터는 평균 15분 뒤에 반영된다. 그 안에 다시 불러도 같은 값이 온다.</summary>
    public static readonly TimeSpan UpdateInterval = TimeSpan.FromMinutes(15);

    /// <summary>받은 지 이만큼은 다시 부르지 않는다. 키 없이 볼 때는 우리 서버가 받은 것을 두는 10분이 지나면 새로 받을 수 있다.</summary>
    public static TimeSpan IntervalOf(OpenApiClient client) => client.IsKeyless ? TimeSpan.FromMinutes(10) : UpdateInterval;

    private readonly Lock gate = new();
    private readonly Dictionary<(string Ocid, string Resource, GameDate Date), Task> loading = [];

    /// <summary>화면에 쓰는 최신 값 중 오래된 것만 다시 받는다. 받은 것이 있으면 true.</summary>
    public Task<bool> RefreshStaleAsync(string ocid, DateTimeOffset? now = null, CancellationToken cancellation = default) => RefreshEachAsync(
        () => RefreshIfStaleAsync(CharacterResource.Basic, ocid, now, cancellation),
        () => RefreshIfStaleAsync(CharacterResource.Stat, ocid, now, cancellation),
        () => RefreshIfStaleAsync(CharacterResource.ItemEquipment, ocid, now, cancellation));

    /// <summary>스킬은 그 화면을 열 때만 받는다. 받은 것이 있으면 true.</summary>
    /// <param name="received">열두 건이라 오래 걸려, 한 건을 저장할 때마다 부르고 끝나기를 기다린다.</param>
    public Task<bool> RefreshStaleSkillsAsync(
        string ocid, DateTimeOffset? now = null, Func<Task>? received = null, CancellationToken cancellation = default)
    {
        return RefreshEachAsync(
        [
            .. AllSkillGradeKeys.Select(grade => (Func<Task<bool>>)(() => Refresh(CharacterResource.Skills(grade)))),
            () => Refresh(CharacterResource.LinkSkills),
        ]);

        async Task<bool> Refresh<T>(CharacterResource<T> resource)
        {
            if (!await RefreshIfStaleAsync(resource, ocid, now, cancellation).ConfigureAwait(false)) return false;
            if (received is not null) await received().ConfigureAwait(false);
            return true;
        }
    }

    public Task<bool> RefreshStaleSymbolsAsync(string ocid, DateTimeOffset? now = null, CancellationToken cancellation = default) =>
        RefreshIfStaleAsync(CharacterResource.SymbolEquipment, ocid, now, cancellation);

    public Task<bool> RefreshStaleHexaAsync(string ocid, DateTimeOffset? now = null, CancellationToken cancellation = default) => RefreshEachAsync(
        () => RefreshIfStaleAsync(CharacterResource.HexaMatrix, ocid, now, cancellation),
        () => RefreshIfStaleAsync(CharacterResource.HexaMatrixStat, ocid, now, cancellation));

    public Task<bool> RefreshStaleLoadoutAsync(string ocid, DateTimeOffset? now = null, CancellationToken cancellation = default) => RefreshEachAsync(
        () => RefreshIfStaleAsync(CharacterResource.HyperStat, ocid, now, cancellation),
        () => RefreshIfStaleAsync(CharacterResource.Ability, ocid, now, cancellation),
        () => RefreshIfStaleAsync(CharacterResource.SetEffect, ocid, now, cancellation));

    /// <summary>유니온은 버튼을 누를 때만 받는다.</summary>
    public Task<bool> RefreshStaleUnionAsync(string ocid, DateTimeOffset? now = null, CancellationToken cancellation = default) => RefreshEachAsync(
        () => RefreshIfStaleAsync(CharacterResource.Union, ocid, now, cancellation),
        () => RefreshIfStaleAsync(CharacterResource.UnionRaider, ocid, now, cancellation),
        () => RefreshIfStaleAsync(CharacterResource.UnionArtifact, ocid, now, cancellation),
        () => RefreshIfStaleAsync(CharacterResource.UnionChampion, ocid, now, cancellation));

    public Task<bool> RefreshStaleExpirationAsync(string ocid, DateTimeOffset? now = null, CancellationToken cancellation = default) => RefreshEachAsync(
        () => RefreshIfStaleAsync(CharacterResource.ItemEquipment, ocid, now, cancellation),
        () => RefreshIfStaleAsync(CharacterResource.PetEquipment, ocid, now, cancellation),
        () => RefreshIfStaleAsync(CharacterResource.CashItemEquipment, ocid, now, cancellation));

    /// <summary>일정은 자정에 새로 시작하므로, 받은 지 얼마 안 됐어도 날짜가 바뀌었으면 다시 받는다.</summary>
    /// <param name="keepsContent">사용자가 부르지 않았을 때. 빈 값이 와도 저장된 일정을 지우지 않는다.</param>
    public Task<bool> RefreshStaleSchedulerAsync(
        string ocid, DateTimeOffset? now = null, CancellationToken cancellation = default, bool keepsContent = false) =>
        RefreshIfStaleAsync(CharacterResource.Scheduler, ocid, now, cancellation, resetsDaily: true, keepsContent);

    /// <summary>일정과, 그 화면의 보스컷이 쓰는 레벨·스탯.</summary>
    public Task<bool> RefreshStaleBossCutAsync(string ocid, DateTimeOffset? now = null, CancellationToken cancellation = default, bool keepsContent = false) => RefreshEachAsync(
        () => RefreshStaleSchedulerAsync(ocid, now, cancellation, keepsContent),
        () => RefreshIfStaleAsync(CharacterResource.Basic, ocid, now, cancellation),
        () => RefreshIfStaleAsync(CharacterResource.Stat, ocid, now, cancellation));

    /// <summary>최신 값을 받아 덮어쓴다. 풀리지 않는 응답은 저장하지 않아 보이던 값이 남는다.</summary>
    /// <param name="keepsContent">빈 값이 오면 저장된 값을 덮지 않는다.</param>
    public async Task RefreshAsync<T>(
        CharacterResource<T> resource, string ocid, CancellationToken cancellation = default, CallPriority priority = CallPriority.UserInitiated, bool keepsContent = false)
    {
        var endpoint = Endpoint.Character(resource, ocid);
        var (body, at) = await client.ReceiveAsync(endpoint, priority, cancellation).ConfigureAwait(false);
        var isEmpty = resource.IsEmpty(endpoint.Decode(body));
        if (keepsContent && isEmpty && await store.HasContentAsync(resource, ocid).ConfigureAwait(false)) return;
        await store.SaveLatestAsync(body, resource, ocid, at).ConfigureAwait(false);
    }

    /// <summary>그날의 기록을 저장소에 채운다. 이미 있으면 부르지 않고, 같은 기록을 받는 중이면 그 결과를 함께 기다린다.</summary>
    /// <remarks>함께 기다리는 쪽이 있을 수 있어, 취소하면 기다리기만 멈추고 받던 것은 끝까지 받는다.</remarks>
    public Task LoadRecordAsync<T>(
        CharacterResource<T> resource,
        string ocid,
        GameDate date,
        CallPriority priority = CallPriority.UserInitiated,
        CancellationToken cancellation = default)
    {
        cancellation.ThrowIfCancellationRequested();
        var key = (ocid, resource.Name, date);
        Task task;
        lock (gate)
        {
            if (!loading.TryGetValue(key, out task!))
            {
                loading[key] = task = Task.Run(LoadAsync, CancellationToken.None);
                // 모두 기다리기를 멈춘 뒤에 실패하면 볼 쪽이 없다. 봐 두지 않으면 앱이 처리하지 못한 오류로 알린다.
                task.ContinueWith(
                    failed => _ = failed.Exception, CancellationToken.None,
                    TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
            }
        }
        return task.WaitAsync(cancellation);

        async Task LoadAsync()
        {
            try
            {
                if (await store.HasRecordAsync(resource, ocid, date).ConfigureAwait(false)) return;
                var body = await client.GetAsync(Endpoint.Character(resource, ocid, date), priority, CancellationToken.None).ConfigureAwait(false);
                await store.SaveRecordAsync(body, resource, ocid, date).ConfigureAwait(false);
            }
            finally
            {
                lock (gate) loading.Remove(key);
            }
        }
    }

    /// <summary>하루씩 채운다. 그날의 기록만 없는 오류는 건너뛰고, 한도 초과처럼 계속해도 소용없는 오류는 던진다.</summary>
    /// <remarks>받은 날은 바로 저장되므로 중간에 멈춰도 다음에 남은 날부터 이어진다.</remarks>
    public async Task BackfillAsync(
        BackfillPlan plan,
        string ocid,
        IProgress<BackfillProgress>? progress = null,
        GameDate? today = null,
        CancellationToken cancellation = default)
    {
        var current = new BackfillProgress();
        var now = today ?? GameDate.Containing(DateTimeOffset.UtcNow);
        foreach (var day in plan.Days)
        {
            try
            {
                await LoadRecordAsync(CharacterResource.Basic, ocid, day, CallPriority.Background, cancellation).ConfigureAwait(false);
                await LoadRecordAsync(CharacterResource.Stat, ocid, day, CallPriority.Background, cancellation).ConfigureAwait(false);
                await LoadRecordAsync(CharacterResource.ItemEquipment, ocid, day, CallPriority.Background, cancellation).ConfigureAwait(false);
            }
            catch (OpenApiException error) when (error.Failure is OpenApiFailure.DataNotReady or OpenApiFailure.InvalidParameter)
            {
                current = current with { Skipped = current.Skipped + 1 };
                // 갓 지난 날은 곧 준비될 수 있다. 일주일이 지나도 없으면 없는 날로 본다.
                if (day < now.AddDays(-7)) await store.MarkAbsentAsync(ocid, day, now).ConfigureAwait(false);
            }
            current = current with { Finished = current.Finished + 1 };
            progress?.Report(current);
        }

        // 어느 날의 전투력이 달라졌는지는 빈 날을 다 채워야 안다.
        var details = await store.PowerDetailsAsync(ocid, plan.First, plan.Last, now).ConfigureAwait(false);
        current = current with { DetailTotal = details.Count };
        foreach (var detail in details)
        {
            try
            {
                if (detail.Symbols) await LoadRecordAsync(CharacterResource.SymbolEquipment, ocid, detail.Date, CallPriority.Background, cancellation).ConfigureAwait(false);
                if (detail.Hexa) await LoadRecordAsync(CharacterResource.HexaMatrix, ocid, detail.Date, CallPriority.Background, cancellation).ConfigureAwait(false);
                if (detail.HexaStat) await LoadRecordAsync(CharacterResource.HexaMatrixStat, ocid, detail.Date, CallPriority.Background, cancellation).ConfigureAwait(false);
            }
            catch (OpenApiException error) when (error.Failure is OpenApiFailure.DataNotReady or OpenApiFailure.InvalidParameter)
            {
                if (detail.Date < now.AddDays(-7)) await store.MarkAbsentAsync(ocid, detail.Date, now).ConfigureAwait(false);
            }
            current = current with { DetailFinished = current.DetailFinished + 1 };
            progress?.Report(current);
        }
    }

    /// <summary>키를 발급받은 계정을 알아낸다.</summary>
    public async Task<AccountId> LoadAccountAsync(CancellationToken cancellation = default) =>
        Endpoint.AccountId.Decode(await client.GetAsync(Endpoint.AccountId, cancellation: cancellation).ConfigureAwait(false));

    /// <summary>최근 날짜부터 채운다. 하루치를 다 받아야 저장하므로 멈춰도 다음에 남은 것부터 이어진다.</summary>
    public async Task LoadEnhancementsAsync(EnhancementPlan plan, IProgress<int>? finished = null, CancellationToken cancellation = default)
    {
        foreach (var (index, (kind, date)) in plan.Items.Index())
        {
            var pages = await EnhancementPagesAsync(kind, date, cancellation).ConfigureAwait(false);
            await store.SaveEnhancementsAsync(pages, plan.Account, kind, date).ConfigureAwait(false);
            finished?.Report(index + 1);
        }
    }

    /// <summary>한 장이 1,000건이라 하루에 이만큼 쓸 수 없다. 넘으면 cursor 가 끝나지 않는 것이다.</summary>
    private const int MaxEnhancementPages = 50;

    /// <summary>다음 장이 같은 날로 끝나는지 앞의 날로 이어지는지 문서에 없어, 다른 날이 나오면 거기서 멈춘다.</summary>
    private async Task<List<(byte[] Body, EnhancementPage Page)>> EnhancementPagesAsync(
        EnhancementKind kind, GameDate date, CancellationToken cancellation)
    {
        var day = date.ToString();
        var pages = new List<(byte[], EnhancementPage)>();
        string? cursor = null;
        var seen = new HashSet<string>();
        do
        {
            var endpoint = Endpoint.Enhancements(kind, date, cursor);
            var body = await client.GetAsync(endpoint, CallPriority.Background, cancellation).ConfigureAwait(false);
            var page = endpoint.Decode(body);
            // 건수는 있는데 그날의 것이 하나도 없으면 날짜 형식이 예상과 다른 것이다. 0건으로 저장하면 안 된다.
            if (pages.Count == 0 && page.Count > 0 && !page.Dates.Contains(day)) throw new JsonException("물어본 날의 이력이 없음");
            pages.Add((body, page));
            if (!page.Dates.Any() || page.Dates.Any(other => other != day)) break;
            cursor = page.NextCursor;
            if (cursor is not null && (!seen.Add(cursor) || pages.Count == MaxEnhancementPages))
            {
                throw new OpenApiException(OpenApiFailure.MalformedResponse);
            }
        } while (cursor is not null);
        return pages;
    }

    /// <summary>차례로 받는다. 그 종류만의 오류면 나머지를 마저 받은 뒤에 던지고, 계속해도 소용없는 오류면 바로 멈춘다.</summary>
    private static async Task<bool> RefreshEachAsync(params IReadOnlyList<Func<Task<bool>>> refreshes)
    {
        var fetched = false;
        ExceptionDispatchInfo? failure = null;
        foreach (var refresh in refreshes)
        {
            try
            {
                fetched |= await refresh().ConfigureAwait(false);
            }
            catch (Exception error) when (IsLimitedToResource(error))
            {
                failure ??= ExceptionDispatchInfo.Capture(error);
            }
        }
        failure?.Throw();
        return fetched;
    }

    /// <summary>점검에서 빠진 자료를 차례로 받는다. 그 자료만의 오류면 나머지를 마저 받고, 계속해도 소용없는 오류면 멈춘다.</summary>
    /// <returns>받지 못한 것의 이름과 오류. 멈춰서 부르지 않은 것에는 멈춘 오류를 적는다.</returns>
    public static async Task<IReadOnlyList<(string Name, Exception Error)>> RefreshNamedAsync(IReadOnlyList<(string Name, Func<Task> Refresh)> refreshes)
    {
        var failures = new List<(string, Exception)>();
        foreach (var (index, (name, refresh)) in refreshes.Index())
        {
            try
            {
                await refresh().ConfigureAwait(false);
            }
            catch (Exception error) when (IsLimitedToResource(error))
            {
                failures.Add((name, error));
            }
            catch (Exception error) when (error is not OperationCanceledException)
            {
                return [.. failures, .. refreshes.Skip(index).Select(left => (left.Name, error))];
            }
        }
        return failures;
    }

    /// <summary>받은 지 얼마 안 됐으면 부르지 않는다. 불렀으면 true.</summary>
    public async Task<bool> RefreshIfStaleAsync<T>(
        CharacterResource<T> resource, string ocid, DateTimeOffset? now = null, CancellationToken cancellation = default, bool resetsDaily = false, bool keepsContent = false)
    {
        var at = now ?? DateTimeOffset.UtcNow;
        if (await store.LatestFetchDateAsync(resource, ocid).ConfigureAwait(false) is { } fetchedAt
            // 앞선 시계로 받은 것은 앞날의 시각으로 남는다. 시계를 바로잡은 뒤에도 막히지 않게 양쪽으로 잰다.
            && (at - fetchedAt).Duration() < IntervalOf(client)
            && !(resetsDaily && GameDate.Containing(fetchedAt) != GameDate.Containing(at))) return false;
        await RefreshAsync(resource, ocid, cancellation, keepsContent: keepsContent).ConfigureAwait(false);
        return true;
    }
}
