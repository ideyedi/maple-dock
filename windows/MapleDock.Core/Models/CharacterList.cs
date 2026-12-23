using System.Text.Json;

namespace MapleDock.Core.Models;

/// <summary>키를 발급받은 계정의 캐릭터 목록.</summary>
public sealed record CharacterList(IReadOnlyList<CharacterList.Account> Accounts)
{
    public sealed record Account(IReadOnlyList<Character> Characters);

    public sealed record Character(string Ocid, string Name, string World, string Job, int Level);

    /// <summary>식별자나 이름이 비어 온 캐릭터는 조회하거나 고를 수 없어 뺀다.</summary>
    internal static CharacterList Read(JsonElement json) => new(
        json.Items("account_list", account => new Account(
            [.. (account.OptionalItems("character_list", character => new Character(
                character.OptionalText("ocid") ?? "",
                character.OptionalText("character_name") ?? "",
                character.OptionalText("world_name") ?? "",
                character.OptionalText("character_class") ?? "",
                character.OptionalInteger("character_level") ?? 0)) ?? [])
                .Where(character => character.Ocid.Length > 0 && character.Name.Length > 0)])));
}

public sealed record CharacterId(string Ocid)
{
    internal static CharacterId Read(JsonElement json) => new(json.Text("ocid"));
}
