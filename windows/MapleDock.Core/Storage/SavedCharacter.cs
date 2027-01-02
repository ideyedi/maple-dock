using MapleDock.Core.Models;

namespace MapleDock.Core.Storage;

public enum CharacterOrigin
{
    /// <summary>키를 발급받은 계정의 캐릭터.</summary>
    Account,
    /// <summary>닉네임으로 추가한 캐릭터.</summary>
    Manual,
}

/// <summary>목록에 올려 둔 캐릭터.</summary>
/// <param name="IsHidden">목록에서 숨겨 둔 캐릭터인지.</param>
/// <param name="IsAlsoAdded">계정의 캐릭터인데 닉네임으로도 추가했는지.</param>
public sealed record SavedCharacter(
    string Ocid, string Name, string World, string Job, int Level, CharacterOrigin Origin, bool IsHidden = false, bool IsAlsoAdded = false)
{
    public static SavedCharacter From(CharacterList.Character character) =>
        new(character.Ocid, character.Name, character.World, character.Job, character.Level, CharacterOrigin.Account);

    public static SavedCharacter From(string ocid, CharacterBasic basic, CharacterOrigin origin) =>
        new(ocid, basic.Name, basic.World, basic.Job, basic.Level, origin);
}

public sealed partial class SnapshotStore
{
    // 계정 목록을 새로 받으면 character 가 통째로 바뀌므로 숨긴 표시는 따로 둔다.
    // origin 은 account, manual, both(닉네임으로 추가했는데 지금 계정의 목록에도 있음) 가운데 하나다.
    private const string CharacterTables = """
        CREATE TABLE IF NOT EXISTS character (
            ocid TEXT NOT NULL PRIMARY KEY, name TEXT NOT NULL, world TEXT NOT NULL,
            job TEXT NOT NULL, level INTEGER NOT NULL, origin TEXT NOT NULL
        );
        CREATE TABLE IF NOT EXISTS hidden_character (ocid TEXT NOT NULL PRIMARY KEY)
        """;

    /// <summary>레벨이 높은 순서.</summary>
    public Task<List<SavedCharacter>> CharactersAsync() => Run(() => database.Rows(
        """
        SELECT ocid, name, world, job, level, origin, ocid IN (SELECT ocid FROM hidden_character)
        FROM character ORDER BY level DESC, name
        """,
        row => new SavedCharacter(
            row.GetString(0), row.GetString(1), row.GetString(2), row.GetString(3), row.GetInt32(4),
            row.GetString(5) == "manual" ? CharacterOrigin.Manual : CharacterOrigin.Account,
            row.GetBoolean(6), row.GetString(5) == "both")));

    /// <summary>목록에 있는 캐릭터의 닉네임. 없으면 null.</summary>
    public Task<string?> NameOfAsync(string ocid) => Run(() => database.FirstRow("SELECT name FROM character WHERE ocid = $ocid", row => row.GetString(0), ("$ocid", ocid)));

    public Task SaveCharacterAsync(SavedCharacter character) => Run(() => Insert(character));

    /// <summary>계정 캐릭터를 새 목록으로 바꾼다. 닉네임으로 추가한 캐릭터는 남긴다.</summary>
    public Task ReplaceAccountCharactersAsync(IReadOnlyCollection<SavedCharacter> characters) => Run(() => database.InTransaction(() =>
    {
        database.Execute("DELETE FROM character WHERE origin = 'account'");
        database.Execute("UPDATE character SET origin = 'manual' WHERE origin = 'both'");
        foreach (var character in characters) Insert(character);
    }));

    public Task SetHiddenAsync(bool isHidden, string ocid) => Run(() => database.Execute(
        isHidden
            ? "INSERT OR IGNORE INTO hidden_character (ocid) VALUES ($ocid)"
            : "DELETE FROM hidden_character WHERE ocid = $ocid",
        ("$ocid", ocid)));

    /// <summary>목록에서만 뺀다. 받아 둔 기록은 지우지 않는다.</summary>
    public Task RemoveCharacterAsync(string ocid) => Run(() =>
        database.Execute("DELETE FROM character WHERE ocid = $ocid", ("$ocid", ocid)));

    /// <summary>키 없이 추가한 캐릭터를 내 키로 다시 찾았을 때 ocid 를 바꾼다. 새 ocid 로 받아 둔 것이 이미 있으면 그것을 남긴다.</summary>
    /// <remarks>날짜별 기록은 내 키로만 받으므로 앞의 ocid 에는 없다.</remarks>
    public Task RenameCharacterAsync(string from, string to) => Run(() => database.InTransaction(() =>
    {
        // 계정의 캐릭터였으면 닉네임으로도 추가한 것으로 적는다.
        database.Execute("UPDATE character SET origin = 'both' WHERE ocid = $to AND origin = 'account' AND EXISTS (SELECT 1 FROM character WHERE ocid = $from)", ("$from", from), ("$to", to));
        // 허수딜의 앞의 것은 남기는 기록의 것만 둔다.
        database.Execute("DELETE FROM previous_dummy WHERE ocid = CASE WHEN EXISTS (SELECT 1 FROM dummy_damage WHERE ocid = $to) THEN $from ELSE $to END", ("$from", from), ("$to", to));
        foreach (var table in new[] { "character", "hidden_character", "latest", "dummy_damage", "previous_dummy", "symbol_daily" })
        {
            database.Execute($"UPDATE OR IGNORE {table} SET ocid = $to WHERE ocid = $from", ("$from", from), ("$to", to));
            database.Execute($"DELETE FROM {table} WHERE ocid = $from", ("$from", from));
        }
        foreach (var key in decodedLatest.Keys.Where(key => key.Ocid == from || key.Ocid == to).ToList()) decodedLatest.Remove(key);
    }));

    /// <summary>목록의 이름·직업·레벨이 계정을 불러온 때에 머물지 않게, 기본 정보를 받을 때마다 맞춘다. 목록에 없는 캐릭터는 그대로 둔다.</summary>
    private void UpdateListed(string ocid, byte[] body, CharacterResource<CharacterBasic> resource)
    {
        CharacterBasic basic;
        try
        {
            basic = JsonReading.Parse(body, resource.Read);
        }
        catch (System.Text.Json.JsonException)
        {
            // 값을 비워 보낸 응답이다. 목록은 알던 값으로 둔다.
            return;
        }
        database.Execute(
            "UPDATE character SET name = $name, world = $world, job = $job, level = $level WHERE ocid = $ocid",
            ("$ocid", ocid), ("$name", basic.Name), ("$world", basic.World), ("$job", basic.Job), ("$level", basic.Level));
    }

    private void Insert(SavedCharacter character) => database.Execute(
        """
        INSERT INTO character (ocid, name, world, job, level, origin) VALUES ($ocid, $name, $world, $job, $level, $origin)
        ON CONFLICT (ocid) DO UPDATE SET name = excluded.name, world = excluded.world, job = excluded.job, level = excluded.level,
            origin = CASE WHEN excluded.origin = 'account' AND origin <> 'account' THEN 'both' ELSE excluded.origin END
        """,
        ("$ocid", character.Ocid), ("$name", character.Name), ("$world", character.World), ("$job", character.Job),
        ("$level", character.Level), ("$origin", character.Origin == CharacterOrigin.Account ? "account" : "manual"));
}
