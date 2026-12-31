using System.Net;
using System.Net.Sockets;
using MapleDock.Core.Models;
using MapleDock.Core.OpenApi;

namespace MapleDock.Web;

/// <summary>
/// 기본 키의 호출을 센다. 모두 합친 초당·한 시간·하루의 수와, 방문자마다의 1분·하루의 수와 찾지 못한 닉네임의 수다.
/// 메모리에서만 세므로 인스턴스가 하나일 때만 맞는다(web/infra 의 max_instance_count). 꺼졌다 켜지면 0부터 다시 세고, 그때 넥슨의 한도를 넘으면 넥슨이 429 로 막는다.
/// </summary>
internal sealed class LookupLimits(CallLimits shared, TimeProvider time)
{
    /// <summary>한 명을 다 여는 데 열두 건이라 두 명(24건)과 소식이 들어간다. 저장해 둔 것을 받아 간 것도 센다.</summary>
    public const int VisitorPerMinute = 30;

    /// <summary>하루에 처음 보는 캐릭터를 모든 탭까지 다섯 명, 개요만이면 스물세 명이다. 넥슨을 부른 것만 센다.</summary>
    public const int VisitorPerDay = 70;

    /// <summary>모두 합쳐 한 시간에 넥슨을 부르는 수. 여럿이 나눠 불러도 하루 몫이 몇 분 만에 없어지지 않는다.</summary>
    public const int SharedPerHour = 100;

    /// <summary>한 방문자가 한 시간에 없는 닉네임을 찾을 수 있는 수. 넘으면 찾기만 멈춘다. 저장해 둔 것을 다시 찾은 것도 센다.</summary>
    public const int UnknownPerHour = 5;

    /// <summary>주소를 바꿔 가며 불러도 메모리가 늘지 않게 한다. 차면 넥슨을 부르지 않은 방문자를 잊는다.</summary>
    public const int MaxVisitors = 10_000;

    /// <summary>초당 한도에 걸린 호출이 기다리는 시간. 넥슨의 응답(<see cref="Lookup.Timeout"/>)까지 더해도 브라우저가 끊는 15초보다 짧다.</summary>
    public static readonly TimeSpan MaxWait = TimeSpan.FromSeconds(5);

    /// <summary>1초에 더하는 여유. 까닭은 데스크톱의 CallLimiter 에 있다.</summary>
    private const double Second = 1 + 0.15;

    private readonly Lock gate = new();
    private readonly Dictionary<IPAddress, Visitor> visitors = [];
    private readonly long start = time.GetTimestamp();
    private readonly Window hour = new(TimeSpan.FromHours(1));
    private GameDate today;
    private int calls;
    /// <summary>다음 호출을 보내도 되는 때. start 부터 잰다.</summary>
    private TimeSpan nextSlot;

    private sealed class Visitor
    {
        public Window Minute { get; } = new(TimeSpan.FromMinutes(1));
        public Window Unknown { get; } = new(TimeSpan.FromHours(1));
        public int Calls { get; set; }
    }

    /// <summary>처음 센 때부터 length 동안의 수. 지나면 0부터 다시 센다.</summary>
    private sealed class Window(TimeSpan length)
    {
        private TimeSpan start;
        private int count;

        public int CountAt(TimeSpan now) => now - start < length ? count : 0;

        public void Add(TimeSpan now)
        {
            count = CountAt(now) + 1;
            if (count == 1) start = now;
        }

        public void Remove(TimeSpan now) => count = Math.Max(0, CountAt(now) - 1);
    }

    private TimeSpan Now => time.GetElapsedTime(start);

    /// <summary>방문자가 물었다. 1분에 물을 수 있는 수를 넘었으면 거짓이다.</summary>
    public bool TryAsk(IPAddress address)
    {
        lock (gate)
        {
            var (minute, now) = (Find(address).Minute, Now);
            if (minute.CountAt(now) >= VisitorPerMinute) return false;
            minute.Add(now);
            return true;
        }
    }

    /// <summary>넥슨을 부를 차례를 잡는다. wait 만큼 기다렸다 보낸다. 거절하면 까닭을 돌려주고 세지 않는다. 닉네임을 찾는 것(isSearch)은 답이 오기 전에 여럿을 한꺼번에 보내도 넘지 않게 없는 것으로 먼저 세고, 찾으면 <see cref="CountFound"/> 가 뺀다.</summary>
    public LookupAnswer? TryCall(IPAddress address, bool isSearch, out TimeSpan wait)
    {
        lock (gate)
        {
            wait = default;
            var (visitor, now) = (Find(address), Now);
            if (isSearch && visitor.Unknown.CountAt(now) >= UnknownPerHour) return LookupAnswer.SearchLimit;
            if (visitor.Calls >= VisitorPerDay) return LookupAnswer.DayLimit;
            if (calls >= shared.PerDay) return LookupAnswer.SharedDayLimit;
            if (hour.CountAt(now) >= SharedPerHour) return LookupAnswer.SharedHourLimit;
            // 몰아 보내지 않고 고르게 띄운다.
            var slot = nextSlot > now ? nextSlot : now;
            if (slot - now > MaxWait) return LookupAnswer.Busy;
            nextSlot = slot + TimeSpan.FromSeconds(Second / shared.PerSecond);
            if (isSearch) visitor.Unknown.Add(now);
            visitor.Calls++;
            hour.Add(now);
            calls++;
            wait = slot - now;
            return null;
        }
    }

    /// <summary>찾은 닉네임이다. 없는 것으로 먼저 센 것을 뺀다.</summary>
    public void CountFound(IPAddress address)
    {
        lock (gate) Find(address).Unknown.Remove(Now);
    }

    /// <summary>넥슨을 부르지 않고 없는 닉네임이라는 답을 받았다.</summary>
    public void CountUnknown(IPAddress address)
    {
        lock (gate) Find(address).Unknown.Add(Now);
    }

    /// <summary>넥슨이 호출량 초과로 거절했다. 초당 한도는 1초 단위로 풀리므로 다음 호출을 그만큼 미룬다.</summary>
    public void Hold()
    {
        lock (gate)
        {
            var end = Now + TimeSpan.FromSeconds(1);
            if (end > nextSlot) nextSlot = end;
        }
    }

    /// <summary>한국 자정이 지났으면 방문자를 모두 지우고 새로 센다. 넥슨이 새로 세는 시각은 문서에 없다.</summary>
    private Visitor Find(IPAddress address)
    {
        var day = GameDate.Containing(time.GetUtcNow());
        if (day != today)
        {
            (today, calls) = (day, 0);
            visitors.Clear();
        }
        if (!visitors.ContainsKey(address) && visitors.Count >= MaxVisitors)
        {
            // 저장해 둔 답만 받아 간 사람은 잊어도 넥슨의 몫이 줄지 않는다. 넥슨을 부른 사람은 SharedPerHour 때문에 하루에 이만큼 되지 않아 늘 자리가 난다.
            foreach (var (idle, _) in visitors.Where(item => item.Value.Calls == 0)) visitors.Remove(idle);
        }
        if (!visitors.TryGetValue(address, out var visitor)) visitors[address] = visitor = new();
        return visitor;
    }

    /// <summary>
    /// 방문자를 가르는 주소. Cloud Run 은 받은 X-Forwarded-For 의 맨 끝에 자기가 본 주소를 붙이고, 그 앞은 방문자가 꾸며 보낼 수 있다.
    /// 공식 문서에는 이 차례가 없고 써 본 사람들의 글로만 확인했다. 앞단을 거치면 맨 끝이 Cloudflare 의 주소라, 앞단의 비밀값을 정해 두면 앞단이 적은 방문자의 주소로 바뀌어 온다(FrontGate.cs).
    /// </summary>
    public static IPAddress VisitorOf(HttpContext context)
    {
        var last = context.Request.Headers["X-Forwarded-For"] is [.., { } forwarded] ? forwarded.Split(',')[^1].Trim() : null;
        var address = last is null ? context.Connection.RemoteIpAddress : IPAddress.TryParse(last, out var parsed) ? parsed : null;
        // 알 수 없는 방문자들은 한 사람으로 센다.
        if (address is null) return IPAddress.None;
        if (address.IsIPv4MappedToIPv6) return address.MapToIPv4();
        if (address.AddressFamily != AddressFamily.InterNetworkV6) return address;
        // IPv6 는 한 집에 /64 하나를 통째로 주어, 뒤의 절반은 마음대로 바꿀 수 있다.
        var bytes = address.GetAddressBytes();
        bytes.AsSpan(8).Clear();
        return new(bytes);
    }
}
