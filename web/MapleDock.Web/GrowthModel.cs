using System.Text.Json;
using MapleDock.App.Growth;
using MapleDock.App.Shared;
using MapleDock.Core.Models;
using MapleDock.Core.Storage;

namespace MapleDock.Web;

/// <summary>성장 탭에 그릴 것. 브라우저가 저장해 둔 날짜별 기록에서 만든다.</summary>
/// <param name="Days">전체 기간의 빈 날. 최근 날부터다.</param>
/// <param name="Details">전체 기간에서 심볼·HEXA 나, 앞서 남기지 않은 스탯과 추가옵션을 더 받을 날. 최근 날부터이고, `2026-12-20 stat item-equipment symbol-equipment` 처럼 받을 응답의 이름을 뒤에 적는다.</param>
/// <param name="Forecast">다음 레벨까지의 예상. 기간과 관계없이 모든 기록에서 셈하고, 예상할 수 없으면 null 이다.</param>
/// <param name="Values">차트에서 고를 수 있는 날마다 한 줄. `2026-12-21;전투력;프리셋;레벨;하루 성장량` 이고, 값이 비어 온 칸은 빈 글자다.</param>
/// <param name="Ranges">기간마다 하나. 화면에서는 고른 것만 보인다.</param>
public sealed record GrowthModel(IReadOnlyList<GameDate> Days, IReadOnlyList<string> Details, string? Forecast, string Values, IReadOnlyList<GrowthRange> Ranges)
{
    /// <summary>하루를 채우는 데 부르는 응답의 수. 기본 정보, 스탯, 장비다.</summary>
    internal const int CallsPerDay = 3;

    /// <summary>앞서 남기지 않은 값을 다시 받는 데 부르는 응답의 수. 스탯과 장비다.</summary>
    private const int CallsPerAgain = 2;

    /// <param name="body">`days` 에 하루 한 줄씩 든 본문.</param>
    /// <param name="last">조회할 수 있는 가장 최근 날.</param>
    public static GrowthModel Read(byte[] body, GameDate? createdOn, GameDate last)
    {
        var records = new SortedDictionary<GameDate, DailyRecord>();
        var saved = new HashSet<(string Resource, GameDate Date)>();
        var outdated = new HashSet<GameDate>();
        var absent = JsonReading.Parse(body, json => SavedDays.Read(json, last, (date, day) =>
        {
            if (SavedDays.HasRecord(day)) records.Add(date, Record(date, day));
            foreach (var name in day.OptionalItems("details", item => item.GetString()!) ?? []) saved.Add((name, date));
            if (SavedDays.IsOutdated(day)) outdated.Add(date);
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
        var logs = DayLog.From(history.Select(record => new DayState(record, null, null, null, null)), saved);
        HashSet<GameDate> Again(GameDate first) => SavedDays.ToReceiveAgain(logs, first, absent, outdated);
        return new GrowthModel(days, Lines(Details(earliest), Again(earliest)), GrowthText.Forecast(LevelForecast.From(history, last)), ValuesOf(history, growth),
        [
            .. HistoryRangeExtensions.AllRanges.Select(range =>
            {
                var first = range.FirstDay(last, earliest);
                var (details, again) = (Details(first), Again(first));
                return new GrowthRange(
                    range,
                    [.. history.Where(record => record.Date >= first)],
                    [.. growth.Where(item => item.Date >= first)],
                    days.Count(day => day >= first),
                    details.Count,
                    again.Count,
                    details.Select(detail => detail.Date).Union(again).Count(),
                    details.Sum(detail => detail.CallCount) + again.Count * CallsPerAgain);
            }),
        ]);
    }

    private static string ValuesOf(List<DailyRecord> history, IReadOnlyList<DailyGrowth> growth)
    {
        var (power, level, daily) = (Texts(ChartDay.Power(history)), Texts(ChartDay.Level(history)), Texts(ChartDay.Daily(growth)));
        return string.Join('|', history.Select(record =>
            string.Join(';', record.Date, power.GetValueOrDefault(record.Date), record.Preset, level.GetValueOrDefault(record.Date), daily.GetValueOrDefault(record.Date))));

        static Dictionary<GameDate, string> Texts(List<ChartDay> days) => days.ToDictionary(day => day.Date, day => day.Text);
    }

    /// <summary>읽지 못한 값은 비워 둔다. 한 줄 때문에 탭 전체가 열리지 않는 일이 없게 한다.</summary>
    private static DailyRecord Record(GameDate date, JsonElement day)
    {
        var body = JsonSerializer.SerializeToUtf8Bytes(day);
        var (level, rate) = JsonReading.ParseOrDefault(body, DaySummary.Level);
        return new DailyRecord(date, level, rate, JsonReading.ParseOrDefault(body, DaySummary.CombatPower), JsonReading.ParseOrDefault(body, DaySummary.Gear).Preset,
            JsonReading.ParseOrDefault(body, DaySummary.Experience));
    }

    private static List<string> Lines(List<PowerDetail> details, HashSet<GameDate> again) =>
    [
        .. again.Select(date => (Date: date, Names: (IEnumerable<string>)[CharacterResource.Stat.Name, CharacterResource.ItemEquipment.Name]))
            .Concat(details.Select(detail => (detail.Date, Names: NamesOf(detail))))
            .GroupBy(day => day.Date, day => day.Names).OrderByDescending(day => day.Key)
            .Select(day => string.Join(' ', day.SelectMany(names => names).Prepend(day.Key.ToString()))),
    ];

    private static IEnumerable<string> NamesOf(PowerDetail detail) => new[]
    {
        detail.Symbols ? CharacterResource.SymbolEquipment.Name : null,
        detail.Hexa ? CharacterResource.HexaMatrix.Name : null,
        detail.HexaStat ? CharacterResource.HexaMatrixStat.Name : null,
    }.OfType<string>();
}

/// <summary>기간 하나. 데스크톱의 Growth/GrowthModel.cs 와 같은 규칙과 글이다.</summary>
/// <param name="Days">빈 날의 수.</param>
/// <param name="LevelDays">심볼·HEXA 를 더 받을 날의 수.</param>
/// <param name="AgainDays">스탯과 추가옵션을 다시 받을 날의 수.</param>
/// <param name="DetailDays">둘 가운데 하나라도 받을 날의 수.</param>
/// <param name="DetailCalls">그것을 받는 호출의 수.</param>
public sealed record GrowthRange(HistoryRange Range, IReadOnlyList<DailyRecord> Records, IReadOnlyList<DailyGrowth> Growth, int Days, int LevelDays, int AgainDays, int DetailDays, int DetailCalls)
{
    /// <summary>빈 날을 받는 호출의 수.</summary>
    public int DayCalls => Days * GrowthModel.CallsPerDay;

    /// <summary>빈 날을 채우다 전투력이 달라진 날이 나오면 그날의 심볼·HEXA 도 받으므로 더 들 수 있다. 스탯·추가옵션은 데스크톱에 없는 말이다. 데스크톱은 저장해 둔 응답에서 다시 뽑는다.</summary>
    public string Status
    {
        get
        {
            string[] missing =
            [
                Days > 0 ? $"빈 날 {Days}일" : LevelDays > 0 ? $"심볼·HEXA 기록이 없는 날 {LevelDays}일" : "",
                AgainDays > 0 ? $"스탯·추가옵션이 없는 날 {AgainDays}일" : "",
            ];
            var text = string.Join(", ", missing.Where(part => part.Length > 0));
            return text.Length == 0 ? "이 기간의 기록이 모두 있습니다." : $"{text}, 호출 {DayCalls + DetailCalls}건{(Days > 0 ? " 이상" : "")}";
        }
    }

    public string LevelSummary => GrowthText.Level(Records);

    public string GrowthSummary => GrowthText.Daily(Records, Growth);
}
