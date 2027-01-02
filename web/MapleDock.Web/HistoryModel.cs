using System.Buffers;
using System.Runtime.InteropServices;
using System.Text.Json;
using MapleDock.App.History;
using MapleDock.Core.Models;
using MapleDock.Core.Storage;

namespace MapleDock.Web;

/// <summary>기록 탭에 그릴 것. 브라우저가 저장해 둔 날짜별 기록에서 만든다.</summary>
/// <param name="Logs">최근 날부터.</param>
/// <param name="Missing">전투력이 달라졌는데 심볼·HEXA 를 받지 않은 날.</param>
/// <param name="Outdated">전투력을 견줄 날 가운데, 스탯과 추가옵션을 남기기 전에 받아 다시 받아야 하는 날.</param>
/// <param name="Lacking">조회할 수 있는 가장 최근 날의 기록이 없으면 그날.</param>
/// <param name="IsCut">한 번에 보내거나 그릴 수 있는 크기를 넘어 앞의 날을 뺐다.</param>
/// <param name="Last">조회할 수 있는 가장 최근 날. 기간은 여기서부터 센다.</param>
public sealed record HistoryModel(IReadOnlyList<DayLog> Logs, IReadOnlySet<GameDate> Missing, IReadOnlySet<GameDate> Outdated, GameDate? Lacking, bool IsCut, GameDate Last)
{
    /// <summary>바뀐 것 하나가 HTML 몇 줄이 된다. 작은 본문이 큰 화면으로 불어나지 않게 한다. 달라진 스탯은 하루에 열일곱까지고 짧은 한 줄이라 세지 않는다.</summary>
    internal const int MaxChanges = 5_000;

    /// <summary>줄에 적는 글자 수. 이름 하나를 여러 날이 되풀이해 가리킬 수 있어 따로 센다. 전체와 프리셋 셋에 그리고 바꿔 적는 글자는 여섯 배가 되어, HTML 은 이것의 24배까지 된다.</summary>
    internal const int MaxText = 1_000_000;

    /// <param name="body">`records` 에 records.js 의 pack 이 묶은 것이 든 본문.</param>
    /// <param name="last">조회할 수 있는 가장 최근 날.</param>
    /// <returns>너무 크면 null.</returns>
    public static HistoryModel? Read(byte[] body, GameDate last) => JsonReading.Parse(body, json =>
    {
        var records = json.OptionalObject("records") ?? throw new JsonException();
        var rows = new SortedDictionary<GameDate, JsonElement>();
        var saved = new HashSet<(string Resource, GameDate Date)>();
        var outdated = new HashSet<GameDate>();
        var absent = SavedDays.Read(records, last, (date, day) =>
        {
            if (SavedDays.HasRecord(day)) rows.Add(date, day);
            if (SavedDays.IsOutdated(day)) outdated.Add(date);
            saved.UnionWith(DetailsOf(date, day));
        });
        var packed = new PackedDays(records);
        // 하루씩 풀어 견주고 버린다. 모든 날의 장비를 한꺼번에 들지 않는다.
        var logs = DayLog.From(rows.Select(row => packed.Read(row.Key, row.Value)), saved);
        if (packed.IsTooLarge) return null;
        var (changes, text) = (0, 0L);
        var shown = logs.TakeWhile(log =>
        {
            changes += log.Gear.Count + log.Symbols.Count + log.Hexa.Count;
            text += LengthOf(log);
            return changes <= MaxChanges && text <= MaxText;
        }).ToList();
        // 가장 앞에 보이는 날도 뺀 날과 견준 것이라 모든 날로 찾는다.
        List<DailyRecord> history = [.. logs.Select(log => log.Record).Reverse()];
        var missing = PowerDetail.From(history, GameDate.FirstRecorded, last, absent, saved);
        var again = SavedDays.ToReceiveAgain(logs, GameDate.FirstRecorded, absent, outdated);
        return new HistoryModel(shown, missing.Select(detail => detail.Date).ToHashSet(), again, rows.ContainsKey(last) || absent.Contains(last) ? null : last, records.Flag("isCut") is true || shown.Count < logs.Count, last);
    });

    /// <summary>고른 두 날만 온다. 그날의 값으로만 견주므로 저장한 다른 날은 받지 않는다.</summary>
    /// <param name="last">조회할 수 있는 가장 최근 날.</param>
    /// <returns>너무 크면 null.</returns>
    public static DayComparison? Compare(byte[] body, GameDate last) => JsonReading.Parse(body, json =>
    {
        var records = json.OptionalObject("records") ?? throw new JsonException();
        var packed = new PackedDays(records);
        var saved = new HashSet<(string Resource, GameDate Date)>();
        List<DayState> days = [];
        SavedDays.Read(records, last, (date, day) =>
        {
            days.Add(packed.Read(date, day));
            saved.UnionWith(DetailsOf(date, day));
        });
        if (days is not [var one, var other]) throw new JsonException();
        if (packed.IsTooLarge) return null;
        var comparison = DayComparison.Between(one, other, saved);
        // 이름 하나를 여러 장비가 되풀이해 가리킬 수 있다.
        return comparison.Gear.Count > Fragments.MaxItems || LengthOf(DayComparisonModel.From(comparison).Changes) > MaxText ? null : comparison;
    });

    /// <summary>그날 받은 심볼·HEXA 의 종류.</summary>
    private static IEnumerable<(string Resource, GameDate Date)> DetailsOf(GameDate date, JsonElement day) =>
        Details.Where(detail => day.TryGetProperty(detail.Field, out _)).Select(detail => (detail.Name, date));

    /// <summary>데스크톱에는 없는 글이다. 데스크톱은 저장해 둔 응답에서 다시 뽑는다.</summary>
    internal static string? OutdatedText(int days) =>
        days > 0 ? $"{days}일은 예전에 받은 기록이라 스탯과 추가옵션을 견주지 못했고, 추가옵션은 원인에서 빠졌을 수 있습니다. 추이의 기록 채우기로 다시 받으면 보입니다." : null;

    /// <summary>까닭은 그날의 줄과, 기간 넷에서 가장 크게 오른 날의 글과 title 에 적는다. 전체와 그날의 프리셋에만 나와 모두 열여덟 번이고, 한도가 네 번 그리는 것으로 셈해 다섯이면 넉넉하다.</summary>
    private static long LengthOf(DayLog log) =>
        5L * (log.Gain is { } gain ? PowerWording.Cause(gain).Length : 0)
        + LengthOf(DayRowModel.From(log, null).Changes);

    private static long LengthOf(IEnumerable<ChangeLineModel> changes) =>
        changes.Sum(change => (long)change.Label.Length + change.Title.Length + change.Details.Sum(detail => detail.Length));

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

    private readonly byte[][] items;
    /// <summary>한 번 푼 장비. 한 곳만 바뀐 날에도 세 프리셋의 75벌이 모두 와, 날마다 다시 풀면 3년치에 메모리를 수백 MB 쓴다.</summary>
    private readonly (string Slot, GearState State)?[] gearItems;
    private readonly ArrayBufferWriter<byte> body = new();
    private readonly Part<(int?, double?)> level;
    private readonly Part<long?> power;
    private readonly Part<(int?, List<GearItem>?)> gear;
    private readonly Part<string?> stats, symbols, cores, hexaStats;
    private long unpacked;

    public PackedDays(JsonElement records)
    {
        if (records.OptionalObject("items") is not { ValueKind: JsonValueKind.Array } list || list.GetArrayLength() > Fragments.MaxRecordsObjects) throw new JsonException();
        items = [.. list.EnumerateArray().Select(item => JsonMarshal.GetRawUtf8Value(item).ToArray())];
        gearItems = new (string, GearState)?[items.Length];
        level = new(this, DaySummary.Level, "character_level", "character_exp_rate");
        power = new(this, DaySummary.CombatPower, "final_stat");
        stats = new(this, day => StatText.Read(day, "stats"), "stats");
        gear = new(this, ReadGear, "preset_no", "item_equipment_preset_1", "item_equipment_preset_2", "item_equipment_preset_3");
        symbols = new(this, LevelText.Symbols, "symbol");
        cores = new(this, LevelText.Cores, "character_hexa_core_equipment");
        hexaStats = new(this, LevelText.Stats, "character_hexa_stat_core", "character_hexa_stat_core_2", "character_hexa_stat_core_3", "character_hexa_stat_core_4");
    }

    public bool IsTooLarge => unpacked > MaxUnpacked;

    public DayState Read(GameDate date, JsonElement day)
    {
        var (number, rate) = level.Read(day);
        var (preset, worn) = gear.Read(day);
        return new DayState(new DailyRecord(date, number, rate, power.Read(day), preset), worn, symbols.Read(day), cores.Read(day), hexaStats.Read(day), stats.Read(day));
    }

    /// <summary>번호 그대로 읽는다. 풀리지 않는 장비가 있으면 그날의 장비를 통째로 모르는 것으로 둔다.</summary>
    private (int?, List<GearItem>?) ReadGear(JsonElement day, List<(string Name, JsonElement Value)> fields)
    {
        unpacked += fields.Where(field => field.Value.ValueKind == JsonValueKind.Array).Sum(field => Unpack(field.Value).Sum(item => (long)item.Length));
        try
        {
            return DaySummary.Gear(day, number =>
            {
                var at = number.GetInt32();
                return gearItems[at] ??= JsonReading.Parse(items[at], GearItem.ReadState);
            });
        }
        catch (JsonException)
        {
            return default;
        }
    }

    /// <summary>번호가 가리키는 항목들. 번호가 어긋나거나 너무 많으면 본문이 잘못된 것이다.</summary>
    private List<byte[]> Unpack(JsonElement numbers) => numbers.GetArrayLength() > MaxList ? throw new JsonException()
        : [.. numbers.EnumerateArray().Select(number => number.TryGetInt32(out var at) && at >= 0 && at < items.Length ? items[at] : throw new JsonException())];

    /// <summary>바이트 그대로 이어 붙인다. 글자로 바꾸어 이으면 장비가 자주 바뀐 3년치에서 메모리를 두 배로 쓴다.</summary>
    private byte[] Unpack(List<(string Name, JsonElement Value)> fields)
    {
        body.ResetWrittenCount();
        using var writer = new Utf8JsonWriter(body);
        writer.WriteStartObject();
        foreach (var (name, value) in fields)
        {
            writer.WritePropertyName(name);
            if (value.ValueKind != JsonValueKind.Array)
            {
                // WriteTo 는 글자를 풀다가 던질 수 있어, 값 하나 때문에 탭 전체가 열리지 않는다.
                writer.WriteRawValue(JsonMarshal.GetRawUtf8Value(value), skipInputValidation: true);
                continue;
            }
            writer.WriteStartArray();
            foreach (var item in Unpack(value)) writer.WriteRawValue(item, skipInputValidation: true);
            writer.WriteEndArray();
        }
        writer.WriteEndObject();
        writer.Flush();
        return body.WrittenSpan.ToArray();
    }

    private T? ReadUnpacked<T>(List<(string Name, JsonElement Value)> fields, Func<JsonElement, T> read)
    {
        var body = Unpack(fields);
        unpacked += body.Length;
        return JsonReading.ParseOrDefault(body, read);
    }

    /// <summary>응답 하나에서 온 필드들. 앞서 읽은 날과 번호가 같으면 다시 풀지 않는다. 그러면 장비도 같은 목록이라 <see cref="DayLog.From"/> 이 견주지 않는다.</summary>
    private sealed class Part<T>(PackedDays days, Func<JsonElement, List<(string Name, JsonElement Value)>, T?> read, params string[] names)
    {
        /// <summary>번호를 항목으로 되돌린 응답을 읽는다.</summary>
        public Part(PackedDays days, Func<JsonElement, T> read, params string[] names) : this(days, (_, fields) => days.ReadUnpacked(fields, read), names) { }

        private string? last;
        private T? value;

        public T? Read(JsonElement day)
        {
            var fields = names.Select(name => (Name: name, Value: day.TryGetProperty(name, out var field) ? field : default)).Where(field => field.Value.ValueKind != JsonValueKind.Undefined).ToList();
            var numbers = string.Join('\n', fields.Select(field => $"{field.Name}{field.Value.GetRawText()}"));
            if (numbers == last || days.IsTooLarge) return value;
            last = numbers;
            value = read(day, fields);
            return value;
        }
    }
}
