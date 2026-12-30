using System.Text.RegularExpressions;
using MapleDock.Core.Models;

namespace MapleDock.Web;

/// <summary>
/// 키 없는 방문자에게 서버의 기본 키로 대신 불러 줄 넥슨 주소. 닉네임 찾기, 개요, 장비, 심볼, HEXA 에 쓰는 일곱뿐이고 한 명을 모두 여는 데 일곱 건이다.
/// 나머지는 방문자의 키로만 부른다. 계정의 것(character/list, ouid, legacy/ouid, user/achievement, history, scheduler)을 부르면 기본 키 주인의 것이 나온다.
/// </summary>
internal static partial class LookupAddress
{
    /// <summary>닉네임으로 캐릭터를 찾는 경로.</summary>
    public const string CharacterId = "id";

    private const string Name = "character_name";
    private const string Ocid = "ocid";

    /// <summary>경로마다 받는 쿼리의 이름. 그것 하나만 있어야 부른다.</summary>
    private static readonly Dictionary<string, string> Queries = new(StringComparer.Ordinal)
    {
        [CharacterId] = Name,
        [CharacterResource.Basic.FullPath] = Ocid,
        [CharacterResource.Stat.FullPath] = Ocid,
        [CharacterResource.ItemEquipment.FullPath] = Ocid,
        [CharacterResource.SymbolEquipment.FullPath] = Ocid,
        [CharacterResource.HexaMatrix.FullPath] = Ocid,
        [CharacterResource.HexaMatrixStat.FullPath] = Ocid,
    };

    /// <summary>대소문자까지 같아야 한다. 경로는 Kestrel 이 `..` 과 퍼센트 인코딩을 푼 뒤의 것이다.</summary>
    public static bool IsAllowed(string path) => Queries.ContainsKey(path);

    /// <summary>넥슨에 보낼 주소(address)를 짓는다. 방문자가 적은 글을 그대로 붙이지 않고 표의 이름과 확인한 값으로 짓는다. 모르는 쿼리(date 포함)가 있거나 형식이 다르거나 이 서버가 봉한 ocid 가 아니면 거절하는 답을 돌려준다.</summary>
    public static LookupAnswer? Read(string path, IQueryCollection query, OcidSeal seal, out string address)
    {
        address = "";
        var name = Queries[path];
        // 이름으로 찾으면 대소문자를 가리지 않아 직접 견준다.
        if (query.Count != 1 || query.Single() is not { Key: var key, Value: [{ } value] } || key != name) return LookupAnswer.Invalid;
        if (name == Ocid)
        {
            if (seal.Open(value) is not { } ocid) return LookupAnswer.Outdated;
            value = ocid;
        }
        else if (!CharacterName().IsMatch(value)) return LookupAnswer.Invalid;
        address = $"{path}?{name}={Uri.EscapeDataString(value)}";
        return null;
    }

    /// <summary>게임의 이름은 띄어쓰기와 기호 없이 열두 글자까지다.</summary>
    [GeneratedRegex(@"\A[\p{L}\p{Nd}]{1,12}\z")]
    private static partial Regex CharacterName();
}
