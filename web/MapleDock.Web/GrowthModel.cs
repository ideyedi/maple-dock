using System.Text.Json;
using MapleDock.App.Growth;
using MapleDock.App.Shared;
using MapleDock.Core.Models;
using MapleDock.Core.Storage;

namespace MapleDock.Web;

/// <summary>성장 탭에 그릴 것. 브라우저가 저장해 둔 날짜별 기록에서 만든다.</summary>
/// <param name="Days">전체 기간의 빈 날. 최근 날부터다.</param>
/// <param name="Details">전체 기간에서 심볼·HEXA 를 더 받을 날. 최근 날부터이고, `2026-12-20 symbol-equipment hexamatrix` 처럼 받을 응답의 이름을 뒤에 적는다.</param>
/// <param name="Ranges">기간마다 하나. 화면에서는 고른 것만 보인다.</param>
public sealed record GrowthModel(IReadOnlyList<GameDate> Days, IReadOnlyList<string> Details, IReadOnlyList<GrowthRange> Ranges)
{
    /// <summary>하루를 채우는 데 부르는 응답의 수. 기본 정보, 스탯, 장비다.</summary>
    internal const int CallsPerDay = 3;

    /// <param name="body">`days` 에 하루 한 줄씩 든 본문.</param>
    /// <param name="last">조회할 수 있는 가장 최근 날.</param>
    public static GrowthModel Read(byte[] body, GameDate? createdOn, GameDate last)
    {
        var records = new SortedDictionary<GameDate, DailyRecord>();
        var absent = new HashSet<GameDate>();
        var saved = new HashSet<(string Resource, GameDate Date)>();
        var seen = new HashSet<GameDate>();
        JsonReading.Parse(body, json => json.Items("days", day =>
        {
            var parsed = GameDate.Parse(day.Text("date"));
            // 조회할 수 없는 날의 줄은 버린다. 브라우저에 남은 줄 하나 때문에 탭이 계속 열리지 않는 일이 없게 한다.
            if (parsed is not { } date || date < GameDate.FirstRecorded || date > last) return parsed;
            // 날마다 한 줄이라 줄 수도 이것으로 묶인다.
            if (!seen.Add(date)) throw new JsonException();
            if (day.Flag("absent") is true) absent.Add(date);
            // 받은 날에는 값이 비어 왔어도 이름은 있다.
            if (day.TryGetProperty("character_level", out _)) records.Add(date, Record(date, day));
            foreach (var name in day.OptionalItems("details", item => item.GetString()!) ?? []) saved.Add((name, date));
            return date;
        }));

        var earliest = createdOn is { } created && created > GameDate.FirstRecorded ? created : GameDate.FirstRecorded;
        List<DailyRecord> history = [.. records.Values];
        List<GameDate> days = [];
        for (var day = last; day >= earliest; day = day.AddDays(-1))
        {
            if (!records.ContainsKey(day) && !absent.Contains(day)) days.Add(day);
        }
        // 기간으로 먼저 자르면 첫날의 성장량이 빠진다.
        var growth = DailyGrowth.From(history);
        List<PowerDetail> Details(GameDate first) => PowerDetail.From(history, first, last, absent, saved);
        return new GrowthModel(days, [.. Details(earliest).Select(NamesOf)],
        [
            .. HistoryRangeExtensions.AllRanges.Select(range =>
            {
                var first = range.FirstDay(last, earliest);
                var details = Details(first);
                return new GrowthRange(
                    range,
                    [.. history.Where(record => record.Date >= first)],
                    [.. growth.Where(item => item.Date >= first)],
                    days.Count(day => day >= first),
                    details.Count,
                    details.Sum(detail => detail.CallCount));
            }),
        ]);
    }

    /// <summary>읽지 못한 값은 비워 둔다. 한 줄 때문에 탭 전체가 열리지 않는 일이 없게 한다.</summary>
    private static DailyRecord Record(GameDate date, JsonElement day)
    {
        var body = JsonSerializer.SerializeToUtf8Bytes(day);
        var (level, rate) = JsonReading.ParseOrDefault(body, DaySummary.Level);
        return new DailyRecord(date, level, rate, JsonReading.ParseOrDefault(body, DaySummary.CombatPower), JsonReading.ParseOrDefault(body, DaySummary.Gear).Preset);
    }

    private static string NamesOf(PowerDetail detail) => string.Join(' ', new[]
    {
        detail.Date.ToString(),
        detail.Symbols ? CharacterResource.SymbolEquipment.Name : null,
        detail.Hexa ? CharacterResource.HexaMatrix.Name : null,
        detail.HexaStat ? CharacterResource.HexaMatrixStat.Name : null,
    }.OfType<string>());
}

/// <summary>기간 하나. 데스크톱의 Growth/GrowthModel.cs 와 같은 규칙과 글이다.</summary>
/// <param name="Days">빈 날의 수.</param>
/// <param name="DetailDays">심볼·HEXA 를 더 받을 날의 수.</param>
/// <param name="DetailCalls">그것을 받는 호출의 수.</param>
public sealed record GrowthRange(HistoryRange Range, IReadOnlyList<DailyRecord> Records, IReadOnlyList<DailyGrowth> Growth, int Days, int DetailDays, int DetailCalls)
{
    /// <summary>빈 날을 채우다 전투력이 달라진 날이 나오면 그날의 심볼·HEXA 도 받으므로 더 들 수 있다.</summary>
    public string Status => Days > 0 ? $"빈 날 {Days}일, 호출 {Days * GrowthModel.CallsPerDay + DetailCalls}건 이상"
        : DetailDays > 0 ? $"심볼·HEXA 기록이 없는 날 {DetailDays}일, 호출 {DetailCalls}건"
        : "이 기간의 기록이 모두 있습니다.";

    public string LevelSummary => Records.Where(record => DailyGrowth.Height(record) is not null).ToList() is { Count: > 0 } levels
        ? $"{LevelText(levels[0])} → {LevelText(levels[^1])}"
        : "기록 없음";

    public string GrowthSummary =>
        $"하루 평균 +{GameDateText.DecimalOne(Growth.Average(item => item.Levels) * 100)}% (기간 합계 +{GameDateText.DecimalOne(Growth.Sum(item => item.Levels) * 100)}%)";

    private static string LevelText(DailyRecord record) => $"Lv.{record.Level} {GameDateText.DecimalOne(record.ExperienceRate ?? 0)}%";
}
