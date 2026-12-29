using System.Text.Json;
using System.Text.Json.Serialization;
using MapleDock.Core.Bosses;
using MapleDock.Core.Models;

namespace MapleDock.Core.Storage;

/// <summary>캐릭터마다 하나 두는 허수딜 기록.</summary>
/// <param name="Date">저장한 날.</param>
/// <param name="State">저장할 때의 스탯. 받지 못했으면 null 이고, 받았지만 읽지 못했으면 값이 모두 null 이다.</param>
public sealed record SavedDummy(DummyEntry Entry, GameDate Date, DummyState? State);

public sealed partial class SnapshotStore
{
    // 설정 파일에 두면 이 값을 모르는 옛 버전이 설정을 저장할 때 지운다.
    private const string DummyTable = """
        CREATE TABLE IF NOT EXISTS dummy_damage (
            ocid TEXT NOT NULL PRIMARY KEY, damage TEXT NOT NULL, time TEXT NOT NULL,
            date TEXT NOT NULL, state TEXT
        )
        """;

    public Task<SavedDummy?> DummyAsync(string ocid) => Run(() => Dummy(ocid));

    public Task SaveDummyAsync(string ocid, SavedDummy dummy) => Run(() => database.Execute(
        "INSERT OR REPLACE INTO dummy_damage (ocid, damage, time, date, state) VALUES ($ocid, $damage, $time, $date, $state)",
        ("$ocid", ocid), ("$damage", dummy.Entry.Damage), ("$time", dummy.Entry.Time), ("$date", dummy.Date.ToString()),
        ("$state", dummy.State is { } state ? JsonSerializer.Serialize(state, DummyJson.Default.DummyState) : null)));

    public Task RemoveDummyAsync(string ocid) => Run(() =>
        database.Execute("DELETE FROM dummy_damage WHERE ocid = $ocid", ("$ocid", ocid)));

    private SavedDummy? Dummy(string ocid) => database.FirstRow(
        "SELECT damage, time, date, state FROM dummy_damage WHERE ocid = $ocid",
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
