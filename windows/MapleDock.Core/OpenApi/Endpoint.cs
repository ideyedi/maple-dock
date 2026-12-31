using System.Text.Json;
using MapleDock.Core.Models;

namespace MapleDock.Core.OpenApi;

/// <summary>요청 하나와 그 응답 형식. 응답은 원본으로 저장하고 읽을 때 풀기 때문에 호출과 해석을 나눠 둔다.</summary>
public sealed class Endpoint<T>
{
    private readonly Func<JsonElement, T> read;

    internal Endpoint(string path, Func<JsonElement, T> read, params (string Name, string Value)[] query)
    {
        this.read = read;
        (Path, Query) = (path, query);
    }

    internal string Path { get; }

    internal IReadOnlyList<(string Name, string Value)> Query { get; }

    internal string PathAndQuery
    {
        get
        {
            var text = string.Join('&', Query.Select(item => $"{item.Name}={Uri.EscapeDataString(item.Value)}"));
            return text.Length == 0 ? Path : $"{Path}?{text}";
        }
    }

    /// <summary>부를 캐릭터. 캐릭터의 것이 아니면 null.</summary>
    internal string? Ocid => Query.FirstOrDefault(item => item.Name == KeylessLookup.Ocid).Value;

    /// <summary>캐릭터만 바꾼 요청.</summary>
    internal Endpoint<T> With(string ocid) => new(Path, read, [.. Query.Select(item => item.Name == KeylessLookup.Ocid ? (item.Name, ocid) : item)]);

    /// <exception cref="JsonException">응답이 예상한 형식이 아니다.</exception>
    public T Decode(byte[] body) => JsonReading.Parse(body, read);
}

public static class Endpoint
{
    /// <summary>키를 발급받은 계정의 캐릭터 목록.</summary>
    public static Endpoint<CharacterList> CharacterList { get; } = new("character/list", Models.CharacterList.Read);

    /// <summary>키를 발급받은 계정.</summary>
    internal static Endpoint<AccountId> AccountId { get; } = new("ouid", Models.AccountId.Read);

    public static Endpoint<CharacterId> CharacterId(string name) => new(KeylessLookup.CharacterId, Models.CharacterId.Read, (KeylessLookup.Name, name));

    /// <summary>홈페이지의 이벤트, 업데이트, 공지. 캐릭터나 계정과 상관없다.</summary>
    public static Endpoint<NoticeList> Notices(NoticeSection section) => new(section.Name, section.Read);

    /// <summary>날짜를 생략하면 최신 값이 온다. 오늘 날짜를 넣으면 오류가 난다.</summary>
    public static Endpoint<T> Character<T>(CharacterResource<T> resource, string ocid, GameDate? date = null)
    {
        List<(string, string)> query = [(KeylessLookup.Ocid, ocid)];
        if (date is { } day) query.Add(("date", day.ToString()));
        return new(resource.FullPath, resource.Read, [.. query, .. resource.Query]);
    }

    /// <summary>키를 발급받은 계정의 강화 이력. 다음 장은 cursor 로만 부른다.</summary>
    internal static Endpoint<EnhancementPage> Enhancements(EnhancementKind kind, GameDate date, string? cursor) => new(
        $"history/{kind.Name()}",
        EnhancementPage.Read,
        ("count", "1000"),
        cursor is null ? ("date", date.ToString()) : ("cursor", cursor));
}
