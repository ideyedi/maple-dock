using System.Text;
using System.Text.Json;
using MapleDock.Core.Models;
using MapleDock.Core.Storage;

namespace MapleDock.Web;

/// <summary>기록 탭에 그릴 것. 브라우저가 저장해 둔 날짜별 기록에서 만든다.</summary>
/// <param name="Logs">최근 날부터.</param>
/// <param name="Missing">전투력이 달라졌는데 심볼·HEXA 를 받지 않은 날.</param>
/// <param name="IsCut">한 번에 보낼 수 있는 크기를 넘어 앞의 날을 뺐다.</param>
public sealed record HistoryModel(IReadOnlyList<DayLog> Logs, IReadOnlySet<GameDate> Missing, bool IsCut)
{
    /// <summary>바뀐 것 하나가 HTML 몇 줄이 된다. 작은 본문이 큰 화면으로 불어나지 않게 한다.</summary>
    internal const int MaxChanges = 10_000;

    /// <param name="body">`records` 에 records.js 의 pack 이 묶은 것이 든 본문.</param>
    /// <param name="last">조회할 수 있는 가장 최근 날.</param>
    /// <returns>너무 크면 null.</returns>
    public static HistoryModel? Read(byte[] body, GameDate last) => JsonReading.Parse(body, json =>
    {
        var records = json.OptionalObject("records") ?? throw new JsonException();
        var rows = new SortedDictionary<GameDate, JsonElement>();
        var saved = new HashSet<(string Resource, GameDate Date)>();
        var absent = SavedDays.Read(records, last, (date, day) =>
        {
            if (SavedDays.HasRecord(day)) rows.Add(date, day);
            foreach (var (name, field) in Details)
            {
                if (day.TryGetProperty(field, out _)) saved.Add((name, date));
            }
        });
        var packed = new PackedDays(records);
        // 하루씩 풀어 견주고 버린다. 모든 날의 장비를 한꺼번에 들지 않는다.
        var logs = DayLog.From(rows.Select(row => packed.Read(row.Key, row.Value)), saved);
        if (packed.IsTooLarge || logs.Sum(log => log.Gear.Count + log.Symbols.Count + log.Hexa.Count) > MaxChanges) return null;
        var missing = PowerDetail.From([.. logs.Select(log => log.Record).Reverse()], GameDate.FirstRecorded, last, absent, saved);
        return new HistoryModel(logs, missing.Select(detail => detail.Date).ToHashSet(), records.Flag("isCut") is true);
    });

    /// <summary>받았으면 줄에 이 이름이 있다. records.js 의 KEPT 에서 첫 필드다.</summary>
    private static readonly (string Name, string Field)[] Details =
    [
        (CharacterResource.SymbolEquipment.Name, "symbol"),
        (CharacterResource.HexaMatrix.Name, "character_hexa_core_equipment"),
        (CharacterResource.HexaMatrixStat.Name, "character_hexa_stat_core"),
    ];
}

/// <summary>장비처럼 날마다 되풀이되는 항목을 한 번만 적고 번호로 가리킨 날들. 응답을 읽는 함수는 데스크톱이 저장할 때 쓰는 것이다.</summary>
internal sealed class PackedDays
{
    /// <summary>한 프리셋이 서른 자리쯤이다.</summary>
    internal const int MaxList = 100;

    /// <summary>번호는 짧아 작은 본문이 크게 불어날 수 있다. 전체 기간의 장비가 날마다 바뀌어도 이보다 작다.</summary>
    private const int MaxUnpacked = 64 * 1024 * 1024;

    private readonly string[] items;
    private readonly Part<(int?, double?)> level;
    private readonly Part<long?> power;
    private readonly Part<(int?, List<GearItem>?)> gear;
    private readonly Part<string?> symbols, cores, stats;
    private long unpacked;

    public PackedDays(JsonElement records)
    {
        if (records.OptionalObject("items") is not { ValueKind: JsonValueKind.Array } list || list.GetArrayLength() > Fragments.MaxRecordsObjects) throw new JsonException();
        items = [.. list.EnumerateArray().Select(item => item.GetRawText())];
        level = new(this, DaySummary.Level, "character_level", "character_exp_rate");
        power = new(this, DaySummary.CombatPower, "final_stat");
        gear = new(this, DaySummary.Gear, "preset_no", "item_equipment_preset_1", "item_equipment_preset_2", "item_equipment_preset_3");
        symbols = new(this, LevelText.Symbols, "symbol");
        cores = new(this, LevelText.Cores, "character_hexa_core_equipment");
        stats = new(this, LevelText.Stats, "character_hexa_stat_core", "character_hexa_stat_core_2", "character_hexa_stat_core_3", "character_hexa_stat_core_4");
    }

    public bool IsTooLarge => unpacked > MaxUnpacked;

    public DayState Read(GameDate date, JsonElement day)
    {
        var (number, rate) = level.Read(day);
        var (preset, worn) = gear.Read(day);
        return new DayState(new DailyRecord(date, number, rate, power.Read(day), preset), worn, symbols.Read(day), cores.Read(day), stats.Read(day));
    }

    private string Unpack(JsonElement value)
    {
        if (value.ValueKind != JsonValueKind.Array) return value.GetRawText();
        if (value.GetArrayLength() > MaxList) throw new JsonException();
        return $"[{string.Join(',', value.EnumerateArray().Select(number => number.TryGetInt32(out var at) && at >= 0 && at < items.Length ? items[at] : throw new JsonException()))}]";
    }

    /// <summary>응답 하나에서 온 필드들. 앞서 읽은 날과 번호가 같으면 다시 풀지 않는다. 그러면 장비도 같은 목록이라 <see cref="DayLog.From"/> 이 견주지 않는다.</summary>
    private sealed class Part<T>(PackedDays days, Func<JsonElement, T> read, params string[] names)
    {
        private string? last;
        private T? value;

        public T? Read(JsonElement day)
        {
            var fields = names.Select(name => (Name: name, Value: day.TryGetProperty(name, out var field) ? field : default)).Where(field => field.Value.ValueKind != JsonValueKind.Undefined).ToList();
            var numbers = string.Join('\n', fields.Select(field => $"{field.Name}{field.Value.GetRawText()}"));
            if (numbers == last || days.IsTooLarge) return value;
            last = numbers;
            var body = Encoding.UTF8.GetBytes($"{{{string.Join(',', fields.Select(field => $"\"{field.Name}\":{days.Unpack(field.Value)}"))}}}");
            days.unpacked += body.Length;
            value = JsonReading.ParseOrDefault(body, read);
            return value;
        }
    }
}
