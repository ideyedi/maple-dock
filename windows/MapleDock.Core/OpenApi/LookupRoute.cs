using System.Collections.Concurrent;

namespace MapleDock.Core.OpenApi;

/// <summary>키 없이 볼 때 넥슨 대신 부르는 우리 서버. 봉한 ocid 만 보내고, 내 키로 받은 ocid 는 키의 일부가 들어 있을 수 있어 닉네임으로 다시 찾는다.</summary>
/// <param name="server"><see cref="KeylessLookup.ParseServer"/> 가 읽은 주소.</param>
/// <param name="nameOf">저장된 ocid 의 닉네임. 모르면 null.</param>
internal sealed class LookupRoute(Uri server, Func<string, Task<string?>> nameOf)
{
    /// <summary>다시 찾은 것. 저장된 ocid 는 그대로 두고 부를 때만 바꾼다.</summary>
    private readonly ConcurrentDictionary<string, string> found = new(StringComparer.Ordinal);

    public Uri Address { get; } = new(server, "nexon/");

    /// <summary>보내도 되는 ocid. 다시 찾아야 하면 null.</summary>
    public string? SealedOf(string ocid) => found.TryGetValue(ocid, out var again) ? again : KeylessLookup.IsSealed(ocid) ? ocid : null;

    public async Task<string> NameOfAsync(string ocid) =>
        await nameOf(ocid).ConfigureAwait(false) ?? throw new OpenApiException(OpenApiFailure.InvalidIdentifier);

    /// <summary>봉하지 않은 것이 오면 서버가 우리 것이 아니거나 고장 난 것이다. 저장하지 않는다.</summary>
    public string Remember(string ocid, string again)
    {
        if (!KeylessLookup.IsSealed(again)) throw new OpenApiException(OpenApiFailure.MalformedResponse);
        return found[ocid] = again;
    }

    /// <summary>표에 없는 것을 부르려 했으면 보내지 않는다.</summary>
    public static void ThrowIfNotAllowed<T>(Endpoint<T> endpoint)
    {
        if (!KeylessLookup.Queries.TryGetValue(endpoint.Path, out var name)) throw new OpenApiException(OpenApiFailure.KeyRequired);
        var isExpected = name is null ? endpoint.Query.Count == 0 : endpoint.Query is [var only] && only.Name == name;
        if (!isExpected) throw new OpenApiException(OpenApiFailure.KeyRequired);
        if (name == KeylessLookup.Name && !KeylessLookup.IsName(endpoint.Query[0].Value)) throw new OpenApiException(OpenApiFailure.InvalidParameter);
    }
}
