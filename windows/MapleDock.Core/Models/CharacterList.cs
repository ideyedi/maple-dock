using System.Text.Json;

namespace MapleDock.Core.Models;

/// <summary>키를 발급받은 계정의 캐릭터 목록.</summary>
public sealed record CharacterList(IReadOnlyList<CharacterList.Account> Accounts)
{
    public sealed record Account(string Id, IReadOnlyList<Character> Characters);

    public sealed record Character(string Ocid, string Name, string World, string Job, int Level);

    internal static CharacterList Read(JsonElement json) => new(
        json.Items("account_list", account => new Account(
            account.Text("account_id"),
            account.Items("character_list", character => new Character(
                character.Text("ocid"),
                character.Text("character_name"),
                character.Text("world_name"),
                character.Text("character_class"),
                (int)character.Integer("character_level"))))));
}

public sealed record CharacterId(string Ocid)
{
    internal static CharacterId Read(JsonElement json) => new(json.Text("ocid"));
}
