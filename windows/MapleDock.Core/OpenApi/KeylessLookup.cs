using System.Text.RegularExpressions;
using MapleDock.Core.Models;

namespace MapleDock.Core.OpenApi;

/// <summary>
/// 키 없이 볼 때 우리 서버가 대신 불러 주는 넥슨 주소. 닉네임 찾기, 개요, 장비, 심볼, HEXA, 세팅, 만료에 쓰는 열둘과 소식 셋뿐이다.
/// 서버는 이 표로 거절하고(LookupAddress.cs), 앱은 이 표에 없는 것을 보내지 않는다.
/// </summary>
public static partial class KeylessLookup
{
    /// <summary>닉네임으로 캐릭터를 찾는 경로.</summary>
    public const string CharacterId = "id";

    public const string Name = "character_name";
    public const string Ocid = "ocid";

    /// <summary>앱이 붙이는 머리글. 브라우저로 연 다른 사이트는 서버가 허락하지 않으면 붙이지 못한다.</summary>
    public const string AppHeader = "X-MapleDock-App";

    /// <summary>서버가 봉해서 준 ocid 의 첫머리. 넥슨은 모르는 값이다.</summary>
    public const string SealedPrefix = "sealed.";

    /// <summary>경로마다 받는 쿼리의 이름. 그것 하나만 있어야 부른다. null 이면 쿼리가 없어야 한다.</summary>
    public static IReadOnlyDictionary<string, string?> Queries { get; } = new Dictionary<string, string?>(StringComparer.Ordinal)
    {
        [CharacterId] = Name,
        [CharacterResource.Basic.FullPath] = Ocid,
        [CharacterResource.Stat.FullPath] = Ocid,
        [CharacterResource.ItemEquipment.FullPath] = Ocid,
        [CharacterResource.SymbolEquipment.FullPath] = Ocid,
        [CharacterResource.HexaMatrix.FullPath] = Ocid,
        [CharacterResource.HexaMatrixStat.FullPath] = Ocid,
        [CharacterResource.PetEquipment.FullPath] = Ocid,
        [CharacterResource.CashItemEquipment.FullPath] = Ocid,
        [CharacterResource.HyperStat.FullPath] = Ocid,
        [CharacterResource.Ability.FullPath] = Ocid,
        [CharacterResource.SetEffect.FullPath] = Ocid,
        [NoticeSection.Events.Name] = null,
        [NoticeSection.Updates.Name] = null,
        [NoticeSection.Notices.Name] = null,
    };

    public static bool IsSealed(string ocid) => ocid.StartsWith(SealedPrefix, StringComparison.Ordinal);

    /// <summary>게임의 이름은 띄어쓰기와 기호 없이 열두 글자까지다.</summary>
    public static bool IsName(string text) => CharacterName().IsMatch(text);

    /// <summary>서버의 주소로 읽는다. https 여야 하고, 이 기기에서 띄운 시험 서버만 http 도 된다. 쓸 수 없으면 null.</summary>
    public static Uri? ParseServer(string? text) =>
        Uri.TryCreate(text?.Trim(), UriKind.Absolute, out var address)
        && (address.Scheme == Uri.UriSchemeHttps || address.Scheme == Uri.UriSchemeHttp && address.IsLoopback)
        && address is { UserInfo: "", AbsolutePath: "/", Query: "", Fragment: "" }
            ? address
            : null;

    [GeneratedRegex(@"\A[\p{L}\p{Nd}]{1,12}\z")]
    private static partial Regex CharacterName();
}
