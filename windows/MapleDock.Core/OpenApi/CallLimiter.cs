using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using MapleDock.Core.Models;

namespace MapleDock.Core.OpenApi;

public sealed record CallLimits
{
    /// <summary>개발 단계 키의 한도.</summary>
    public static CallLimits Development { get; } = new(perSecond: 5, perDay: 1000);

    public CallLimits(int perSecond, int perDay)
    {
        PerSecond = Math.Max(1, perSecond);
        PerDay = Math.Max(0, perDay);
    }

    public int PerSecond { get; }
    public int PerDay { get; }

    /// <summary>한꺼번에 많이 부르는 일이 하루에 쓸 수 있는 횟수. 바로 볼 때 쓸 몫을 남긴다.</summary>
    public int BackgroundPerDay => PerDay - Math.Min(30, PerDay / 10);
}

/// <summary>호출의 급한 정도.</summary>
public enum CallPriority
{
    /// <summary>사용자가 바로 결과를 기다린다.</summary>
    UserInitiated,
    /// <summary>한꺼번에 많이 부른다. 하루 한도를 다 쓰지 않고 바로 볼 때 쓸 몫을 남긴다.</summary>
    Background,
}

/// <summary>모든 요청이 지나는 제한기. 입력한 초당·일일 한도를 넘지 않게 한다.</summary>
public sealed class CallLimiter(CallLimits limits, ICallUsageStore usageStore, TimeProvider? time = null)
{
    private Lock gate = new();
    private readonly TimeProvider time = time ?? TimeProvider.System;
    private CallLimits limits = limits;
    /// <summary>지금 키의 이름표. 키가 없으면 null.</summary>
    private string? label;
    private long nextSlot = Stopwatch.GetTimestamp();

    /// <summary>
    /// 1초에 더하는 여유. 초당 5건을 꼭 0.2초마다 보내면 여섯째가 첫째의 1초 뒤에 닿는데, 가는 시간이 조금만 달라도
    /// 서버에는 1초 안에 여섯 건이 된다. 실제로 스킬처럼 열두 건을 잇달아 받을 때 자주 거절됐다.
    /// </summary>
    private static readonly TimeSpan Slack = TimeSpan.FromMilliseconds(150);

    /// <summary>서버가 호출량 초과로 거절한 뒤 다음 호출을 미루는 시간. 초당 한도는 1초 단위로 풀린다.</summary>
    internal TimeSpan Cooldown { get; init; } = TimeSpan.FromSeconds(1);

    public void Update(CallLimits limits)
    {
        lock (gate) this.limits = limits;
    }

    /// <summary>쓰는 키를 바꾼다. 한도가 키마다라 횟수도 따로 세고, 앞서 쓰던 키로 돌아오면 이어서 센다.</summary>
    public void Use(ApiKey? key)
    {
        var label = key is null ? null : Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(key.Value)));
        lock (gate) this.label = label;
    }

    /// <summary>쓰던 키는 두고 다른 키로 따로 센다. 적는 곳이 같아 잠금도 함께 쓴다.</summary>
    public CallLimiter For(ApiKey key)
    {
        lock (gate)
        {
            var other = new CallLimiter(limits, usageStore, time) { gate = gate, Cooldown = Cooldown };
            other.Use(key);
            return other;
        }
    }

    public int UsedToday
    {
        get { lock (gate) return CountOf(UsageToday()); }
    }

    /// <summary>보낼 차례가 될 때까지 기다린다. 기다리다 취소돼도 쓴 횟수로 남겨 한도를 넘는 쪽으로 틀리지 않게 한다.</summary>
    internal async Task AcquireAsync(CallPriority priority = CallPriority.UserInitiated, CancellationToken cancellation = default)
    {
        cancellation.ThrowIfCancellationRequested();
        var slot = Reserve(priority);
        // 타이머가 조금 일찍 깨어날 수 있어 차례가 될 때까지 다시 기다린다.
        while (Stopwatch.GetElapsedTime(Stopwatch.GetTimestamp(), slot) is var wait && wait > TimeSpan.Zero)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(Math.Ceiling(wait.TotalMilliseconds)), cancellation).ConfigureAwait(false);
        }
    }

    /// <summary>서버가 호출량 초과로 거절했다. 기다리던 호출과 다음 호출을 잠시 미룬다.</summary>
    internal void Hold()
    {
        lock (gate) nextSlot = Math.Max(nextSlot, Stopwatch.GetTimestamp() + (long)(Cooldown.TotalSeconds * Stopwatch.Frequency));
    }

    private long Reserve(CallPriority priority)
    {
        lock (gate)
        {
            var usage = UsageToday();
            var count = CountOf(usage);
            if (count >= (priority == CallPriority.Background ? limits.BackgroundPerDay : limits.PerDay)) throw new OpenApiException(OpenApiFailure.DailyLimitReached);
            usageStore.Save(label is null
                ? usage with { Count = count + 1 }
                : usage with { Count = 0, ByKey = new Dictionary<string, int>(usage.ByKey) { [label] = count + 1 } });

            // 서버가 1초를 어떻게 끊는지 알려져 있지 않아 몰아 보내지 않고 고르게 띄운다.
            var slot = Math.Max(Stopwatch.GetTimestamp(), nextSlot);
            nextSlot = slot + (long)((1 + Slack.TotalSeconds) * Stopwatch.Frequency / limits.PerSecond);
            return slot;
        }
    }

    /// <summary>지금 키로 쓴 횟수. 어느 키인지 모르는 횟수도 지금 키의 것으로 본다.</summary>
    private int CountOf(DailyUsage usage) => usage.Count + (label is null ? 0 : usage.ByKey.GetValueOrDefault(label));

    // 일일 한도가 초기화되는 시각은 문서에 없다. 한국 자정으로 보고 세며, 어긋나면 서버의 429 가 기준이다.
    private DailyUsage UsageToday()
    {
        var today = GameDate.Containing(time.GetUtcNow());
        return usageStore.Load() is { } saved && saved.Day == today ? saved : new DailyUsage(today, 0);
    }
}
