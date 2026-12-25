using System.Text.Json;
using MapleDock.Core.Models;
using MapleDock.Core.Storage;

namespace MapleDock.Web;

/// <summary>브라우저가 저장해 둔 날짜별 기록을 읽는 규칙. 성장과 기록이 함께 쓴다. 필드의 이름은 넥슨의 것이다.</summary>
internal static class SavedDays
{
    /// <summary>`days` 의 줄을 하루씩 read 에 넘기고, 서버에 기록이 없는 날을 돌려준다.</summary>
    /// <param name="last">조회할 수 있는 가장 최근 날.</param>
    public static HashSet<GameDate> Read(JsonElement json, GameDate last, Action<GameDate, JsonElement> read)
    {
        var absent = new HashSet<GameDate>();
        var seen = new HashSet<GameDate>();
        json.Items("days", day =>
        {
            var parsed = GameDate.Parse(day.Text("date"));
            // 조회할 수 없는 날의 줄은 버린다. 브라우저에 남은 줄 하나 때문에 탭이 계속 열리지 않는 일이 없게 한다.
            if (parsed is not { } date || date < GameDate.FirstRecorded || date > last) return parsed;
            // 날마다 한 줄이라 줄 수도 이것으로 묶인다.
            if (!seen.Add(date)) throw new JsonException();
            if (day.Flag("absent") is true) absent.Add(date);
            read(date, day);
            return date;
        });
        return absent;
    }

    /// <summary>
    /// 스탯과 추가옵션을 남기기 전에 받은 줄(outdated) 가운데 다시 받을 날. 전투력이 달라진 날과, 그것을 견준 같은 프리셋의 앞 기록이다.
    /// 심볼·HEXA 와 달리 프리셋을 바꿨다 돌아온 날도 고른다. 옛 줄마다 한 번만 받고 30일이면 옛 줄이 없어진다.
    /// </summary>
    /// <param name="first">
    /// 기간의 첫날. 기간 밖의 앞 기록은 바로 앞의 것만 고른다. 어느 기간이든 받을 날이 전체의 앞부분이라야 해서(records.js 의 planOf),
    /// 더 앞의 것은 긴 기간을 골라야 받는다.
    /// </param>
    public static HashSet<GameDate> ToReceiveAgain(IEnumerable<DayLog> logs, GameDate first, IReadOnlySet<GameDate> absent, IReadOnlySet<GameDate> outdated) =>
    [
        .. logs.Where(log => log.Gain is not null && log.Record.Date >= first)
            .SelectMany(log => new[] { log.Record.Date, log.PowerSince!.Value }.Where(date => date >= first || date == log.Previous!.Date))
            .Where(date => outdated.Contains(date) && !absent.Contains(date)),
    ];

    public static bool IsOutdated(JsonElement day) => day.Flag("outdated") is true;

    /// <summary>받은 날에는 값이 비어 왔어도 이름은 있다.</summary>
    public static bool HasRecord(JsonElement day) => day.TryGetProperty("character_level", out _);
}
