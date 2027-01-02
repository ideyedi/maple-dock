using System.Text.Json;
using System.Text.Json.Serialization;
using MapleDock.Core.Bosses;
using MapleDock.Core.Models;

namespace MapleDock.Core.Storage;

/// <summary>캐릭터마다 두는 허수딜 기록과 바로 앞의 것.</summary>
/// <param name="Date">저장한 날.</param>
/// <param name="State">저장할 때의 스탯. 받지 못했으면 null 이고, 받았지만 읽지 못했으면 값이 모두 null 이다.</param>
public sealed record SavedDummy(DummyEntry Entry, GameDate Date, DummyState? State)
{
    /// <summary>바로 앞에 잰 것. 없으면 null 이고, 그것의 앞은 두지 않는다.</summary>
    public SavedDummy? Previous { get; init; }

    /// <summary>다음에 next 를 저장하면 그 앞의 것. 같은 측정이면 그대로 두고, 같은 날 다시 저장한 것은 고쳐 적은 것으로 본다. 웹의 dummy-damage.js 와 같다.</summary>
    public SavedDummy? PreviousFor(DummyEntry next, GameDate today) => Entry == next || Date == today ? Previous : this with { Previous = null };

    /// <summary>앞의 것과 견준 한 줄. 앞의 것이 없거나 읽지 못하면 null.</summary>
    public string? ChangeText(GameDate today) =>
        Previous is { } last && last.Entry.Record(last.State) is { } before && Entry.Record(State) is { } now ? new DummyDamageModel(now).ChangeSince(before, last.Date, today) : null;
}

public sealed partial class SnapshotStore
{
    // 설정 파일에 두면 이 값을 모르는 옛 버전이 설정을 저장할 때 지운다.
    private const string DummyTable = """
        CREATE TABLE IF NOT EXISTS dummy_damage (
            ocid TEXT NOT NULL PRIMARY KEY, damage TEXT NOT NULL, time TEXT NOT NULL,
            date TEXT NOT NULL, state TEXT
        )
        """;

    // 앞의 표에 열을 더하면 옛 버전이 저장할 때(REPLACE) 비운다.
    private const string PreviousDummyTable = """
        CREATE TABLE IF NOT EXISTS previous_dummy (
            ocid TEXT NOT NULL PRIMARY KEY, damage TEXT NOT NULL, time TEXT NOT NULL,
            date TEXT NOT NULL, state TEXT
        )
        """;

    public Task<SavedDummy?> DummyAsync(string ocid) => Run(() => Dummy(ocid));

    public Task SaveDummyAsync(string ocid, SavedDummy dummy) => Run(() => database.InTransaction(() =>
    {
        WriteDummy("dummy_damage", ocid, dummy);
        if (dummy.Previous is { } previous) WriteDummy("previous_dummy", ocid, previous);
        else RemoveDummy("previous_dummy", ocid);
    }));

    public Task RemoveDummyAsync(string ocid) => Run(() => database.InTransaction(() =>
    {
        RemoveDummy("dummy_damage", ocid);
        RemoveDummy("previous_dummy", ocid);
    }));

    private void WriteDummy(string table, string ocid, SavedDummy dummy) => database.Execute(
        $"INSERT OR REPLACE INTO {table} (ocid, damage, time, date, state) VALUES ($ocid, $damage, $time, $date, $state)",
        ("$ocid", ocid), ("$damage", dummy.Entry.Damage), ("$time", dummy.Entry.Time), ("$date", dummy.Date.ToString()),
        ("$state", dummy.State is { } state ? JsonSerializer.Serialize(state, DummyJson.Default.DummyState) : null));

    private void RemoveDummy(string table, string ocid) => database.Execute($"DELETE FROM {table} WHERE ocid = $ocid", ("$ocid", ocid));

    /// <summary>옛 버전이 기록만 지워 앞의 것만 남았으면 기록이 없는 것이다.</summary>
    private SavedDummy? Dummy(string ocid) => ReadDummy("dummy_damage", ocid) is { } dummy ? dummy with { Previous = ReadDummy("previous_dummy", ocid) } : null;

    private SavedDummy? ReadDummy(string table, string ocid) => database.FirstRow(
        $"SELECT damage, time, date, state FROM {table} WHERE ocid = $ocid",
        row => GameDate.Parse(row.GetString(2)) is { } date
            ? new SavedDummy(new DummyEntry(row.GetString(0), row.GetString(1)), date, row.IsDBNull(3) ? null : ReadState(row.GetString(3)))
            : null,
        ("$ocid", ocid));

    /// <summary>깨진 스탯은 받지 못한 것으로 보고, 사람이 적은 글자는 살린다.</summary>
    private static DummyState? ReadState(string json)
    {
        try
        {
            return JsonSerializer.Deserialize(json, DummyJson.Default.DummyState) is { IsBroken: false } state ? state : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}

[JsonSerializable(typeof(DummyState))]
internal sealed partial class DummyJson : JsonSerializerContext;
