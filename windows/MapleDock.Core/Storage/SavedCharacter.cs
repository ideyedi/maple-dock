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
public sealed record SavedCharacter(
    string Ocid, string Name, string World, string Job, int Level, CharacterOrigin Origin, bool IsHidden = false)
{
    public static SavedCharacter From(CharacterList.Character character) =>
        new(character.Ocid, character.Name, character.World, character.Job, character.Level, CharacterOrigin.Account);

    public static SavedCharacter From(string ocid, CharacterBasic basic, CharacterOrigin origin) =>
        new(ocid, basic.Name, basic.World, basic.Job, basic.Level, origin);
}

public sealed partial class SnapshotStore
{
    // 계정 목록을 새로 받으면 character 가 통째로 바뀌므로 숨긴 표시는 따로 둔다.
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
            row.GetString(5) == "account" ? CharacterOrigin.Account : CharacterOrigin.Manual,
            row.GetBoolean(6))));

    public Task SaveCharacterAsync(SavedCharacter character) => Run(() => Insert(character));

    /// <summary>계정 캐릭터를 새 목록으로 바꾼다. 닉네임으로 추가한 캐릭터는 남긴다.</summary>
    public Task ReplaceAccountCharactersAsync(IReadOnlyCollection<SavedCharacter> characters) => Run(() => database.InTransaction(() =>
    {
        database.Execute("DELETE FROM character WHERE origin = 'account'");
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

    private void Insert(SavedCharacter character) => database.Execute(
        "INSERT OR REPLACE INTO character (ocid, name, world, job, level, origin) VALUES ($ocid, $name, $world, $job, $level, $origin)",
        ("$ocid", character.Ocid), ("$name", character.Name), ("$world", character.World), ("$job", character.Job),
        ("$level", character.Level), ("$origin", character.Origin == CharacterOrigin.Account ? "account" : "manual"));
}
