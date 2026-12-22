using System.Text.Json;

namespace MapleDock.Core.Models;

/// <summary>키를 발급받은 계정의 식별자. 강화 이력을 계정별로 나누는 데 쓴다. 로그나 오류 문구에 섞여도 값이 드러나지 않게 출력을 가린다.</summary>
[System.Diagnostics.DebuggerDisplay("AccountId(가림)")]
public sealed record AccountId
{
    private AccountId(string ouid) => Ouid = ouid;

    [System.Text.Json.Serialization.JsonIgnore]
    [System.Diagnostics.DebuggerBrowsable(System.Diagnostics.DebuggerBrowsableState.Never)]
    public string Ouid { get; }

    /// <summary>빈 값은 계정을 모르는 것이므로 null.</summary>
    public static AccountId? Parse(string? ouid) => string.IsNullOrEmpty(ouid) ? null : new AccountId(ouid);

    internal static AccountId Read(JsonElement json) => Parse(json.Text("ouid")) ?? throw new JsonException("ouid: 빈 식별자");

    public override string ToString() => "AccountId(가림)";
}
