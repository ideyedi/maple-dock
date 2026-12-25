using System.Text.Json;
using MapleDock.Core.Models;

namespace MapleDock.Core.Storage;

/// <summary>레벨이 달라진 심볼이나 HEXA 코어 하나.</summary>
/// <param name="Before">앞 기록에 없었으면 null.</param>
/// <param name="After">없어졌으면 null.</param>
public sealed record LevelChange(string Name, int? Before, int? After);

/// <summary>하루치 심볼·HEXA 레벨을 "이름 탭 레벨" 줄로 적어 둔 글. 같은 상태면 늘 같은 글이 된다.</summary>
internal static class LevelText
{
    private const string Spectrum = " 스펙트럼 ";

    /// <summary>하나도 오지 않았으면 null. 접속하지 않은 날의 빈 응답을 모두 없어진 것으로 보지 않게 한다.</summary>
    public static string? Symbols(JsonElement json) => Write(
        [.. SymbolEquipment.Read(json).Symbols.Select(symbol => (symbol.Name, symbol.Level)), .. Spectrums(json)]);

    /// <summary>어센틱 스펙트럼. 실제 값을 보지 못해, 명세와 다르면 심볼까지 버리지 않고 스펙트럼만 뺀다.</summary>
    private static IEnumerable<(string Name, int Level)> Spectrums(JsonElement json) =>
        from symbol in json.OptionalItems("symbol", symbol => symbol) ?? []
        where symbol.TryGetProperty("symbol_authentic_spectrum", out var list) && list.ValueKind == JsonValueKind.Array
        from stat in symbol.GetProperty("symbol_authentic_spectrum").EnumerateArray()
        where stat.ValueKind == JsonValueKind.Object
        let name = stat.StringOrInt("stat_name")
        let level = stat.LenientInt("stat_level")
        where name.Length > 0 && level > 0
        select ($"{symbol.OptionalText("symbol_name")}{Spectrum}{name}", level);

    public static string? Cores(JsonElement json) => Write(HexaMatrix.Read(json).Cores.Select(core => (core.Name, core.Level)));

    public static string? Stats(JsonElement json) => Write(HexaMatrixStat.Read(json).ActiveCores.SelectMany((core, index) => new[]
    {
        (Name(index, core.MainStatName), core.MainStatLevel),
        (Name(index, core.SubStatName1), core.SubStatLevel1),
        (Name(index, core.SubStatName2), core.SubStatLevel2),
    }));

    private static string Name(int index, string stat) => stat.Length == 0 ? "" : $"HEXA 스탯 {index + 1} {stat}";

    private static string? Write(IEnumerable<(string Name, int Level)> items)
    {
        List<string> lines = [.. items.Where(item => item.Name.Length > 0)
            .Select(item => $"{item.Name.ReplaceLineEndings(" ").Replace('\t', ' ')}\t{item.Level}").Order(StringComparer.Ordinal)];
        return lines.Count == 0 ? null : string.Join('\n', lines);
    }

    /// <summary>한쪽이라도 모르면 견주지 않는다. 한쪽에만 있는 스펙트럼은 새로 생긴 것인지 그 전에는 오지 않은 것인지 몰라 뺀다.</summary>
    public static IEnumerable<LevelChange> Between(string? before, string? after)
    {
        if (before is null || after is null || before == after) return [];
        var (old, current) = (Parse(before), Parse(after));
        return old.Keys.Union(current.Keys)
            .Select(name => new LevelChange(name, Level(old, name), Level(current, name)))
            .Where(change => change.Before != change.After
                && (change is { Before: not null, After: not null } || !change.Name.Contains(Spectrum, StringComparison.Ordinal)));
    }

    private static int? Level(Dictionary<string, int> levels, string name) => levels.TryGetValue(name, out var level) ? level : null;

    private static Dictionary<string, int> Parse(string text)
    {
        var levels = new Dictionary<string, int>();
        foreach (var line in text.Split('\n'))
        {
            var tab = line.LastIndexOf('\t');
            levels.TryAdd(line[..tab], int.Parse(line[(tab + 1)..]));
        }
        return levels;
    }
}

/// <summary>전투력이 왜 달라졌는지 가르는 데 더 받을 하루.</summary>
internal sealed record PowerDetail(GameDate Date, bool Symbols, bool Hexa, bool HexaStat)
{
    // 심볼은 200, HEXA 는 260 레벨부터 있다. 그 아래에서는 부르지 않는다.
    private const int SymbolLevel = 200, HexaLevel = 260;

    public int CallCount => (Symbols ? 1 : 0) + (Hexa ? 1 : 0) + (HexaStat ? 1 : 0);

    /// <summary>모든 날을 받으면 호출이 두 배가 되므로, 전투력이 달라진 날과 바로 앞 기록만 최근 날짜부터 고른다.</summary>
    /// <remarks>다른 프리셋을 쓰다 돌아온 날은 고르지 않는다. 프리셋을 자주 바꾸면 거의 모든 날이 들어 호출이 크게 는다.</remarks>
    /// <param name="records">날짜순의 모든 기록. 기간의 첫날과 견줄 앞 기록은 기간 밖에 있을 수 있다.</param>
    /// <param name="absent">서버에 기록이 없는 날.</param>
    /// <param name="saved">이미 받은 심볼·HEXA 의 종류와 날짜.</param>
    public static List<PowerDetail> From(
        IReadOnlyList<DailyRecord> records, GameDate first, GameDate last,
        IReadOnlySet<GameDate> absent, IReadOnlySet<(string Resource, GameDate Date)> saved)
    {
        var needed = new Dictionary<GameDate, DailyRecord>();
        foreach (var (before, after) in records.Zip(records.Skip(1)))
        {
            if (after.Date < first || after.Date > last || !PowerGain.IsComparable(before, after)) continue;
            needed[before.Date] = before;
            needed[after.Date] = after;
        }
        return
        [
            .. needed.Values
                .Where(record => !absent.Contains(record.Date))
                .Select(record => Missing(record, saved))
                .OfType<PowerDetail>()
                .OrderByDescending(detail => detail.Date),
        ];
    }

    /// <summary>그날 받지 않은 심볼·HEXA. 다 받았거나 아직 없는 레벨이면 null.</summary>
    public static PowerDetail? Missing(DailyRecord record, IReadOnlySet<(string Resource, GameDate Date)> saved)
    {
        var detail = new PowerDetail(
            record.Date,
            Misses(CharacterResource.SymbolEquipment.Name, SymbolLevel),
            Misses(CharacterResource.HexaMatrix.Name, HexaLevel),
            Misses(CharacterResource.HexaMatrixStat.Name, HexaLevel));
        return detail.CallCount > 0 ? detail : null;

        bool Misses(string resource, int level) => !(record.Level < level) && !saved.Contains((resource, record.Date));
    }
}

public sealed partial class SnapshotStore
{
    /// <summary>전투력이 달라졌는데 심볼·HEXA 기록을 받지 않은 날. 성장 화면에서 채울 수 있는 기간만 본다.</summary>
    public Task<HashSet<GameDate>> PowerDetailDaysAsync(string ocid, GameDate? today = null) => RunSummarized(Records, ocid, () =>
        PowerDetails(ocid, GameDate.FirstRecorded, GameDate.LatestRecorded(DateTimeOffset.UtcNow), today).Select(detail => detail.Date).ToHashSet());

    internal Task<List<PowerDetail>> PowerDetailsAsync(string ocid, GameDate first, GameDate last, GameDate? today = null) =>
        RunSummarized(Records, ocid, () => PowerDetails(ocid, first, last, today));

    private List<PowerDetail> PowerDetails(string ocid, GameDate first, GameDate last, GameDate? today) => PowerDetail.From(
        History(ocid, GameDate.FirstRecorded), first, last, AbsentDays(ocid, today), SavedDetails(ocid));

    /// <summary>이미 받은 심볼·HEXA 의 종류와 날짜.</summary>
    private HashSet<(string Resource, GameDate Date)> SavedDetails(string ocid) => database.Rows(
        "SELECT resource, date FROM record WHERE ocid = $ocid AND resource IN ($symbols, $hexa, $stat)",
        row => (row.GetString(0), GameDate.Parse(row.GetString(1))!.Value),
        ("$ocid", ocid), ("$symbols", CharacterResource.SymbolEquipment.Name),
        ("$hexa", CharacterResource.HexaMatrix.Name), ("$stat", CharacterResource.HexaMatrixStat.Name)).ToHashSet();
}
