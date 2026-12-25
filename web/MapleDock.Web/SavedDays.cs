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
    /// 스탯과 추가옵션을 남기기 전에 받은 줄(outdated) 가운데 다시 받을 날. 전투력이 달라져 그것을 견줄 날과 그 앞 기록이고, 최근 날부터다.
    /// 심볼·HEXA 를 받을 날과 같은 규칙이다. 그것은 레벨에 따라 빠지므로 레벨을 비워 넘긴다.
    /// </summary>
    public static IEnumerable<GameDate> ToReceiveAgain(
        IEnumerable<DailyRecord> records, GameDate first, GameDate last, IReadOnlySet<GameDate> absent, IReadOnlySet<GameDate> outdated) =>
        outdated.Count == 0 ? [] : PowerDetail.From([.. records.Select(record => record with { Level = null })], first, last, absent, new HashSet<(string, GameDate)>())
            .Select(detail => detail.Date).Where(outdated.Contains);

    public static bool IsOutdated(JsonElement day) => day.Flag("outdated") is true;

    /// <summary>받은 날에는 값이 비어 왔어도 이름은 있다.</summary>
    public static bool HasRecord(JsonElement day) => day.TryGetProperty("character_level", out _);
}
