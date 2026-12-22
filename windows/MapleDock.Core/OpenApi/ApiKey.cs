namespace MapleDock.Core.OpenApi;

/// <summary>사용자가 발급받은 Open API 키. 로그나 오류 문구에 섞여도 값이 드러나지 않게 출력을 가린다.</summary>
/// <remarks>record 로 만들면 ToString 이 값을 그대로 찍으므로 쓰지 않는다.</remarks>
[System.Diagnostics.DebuggerDisplay("ApiKey(가림)")]
public sealed class ApiKey
{
    private const int MaxLength = 512;

    [System.Text.Json.Serialization.JsonIgnore]
    [System.Diagnostics.DebuggerBrowsable(System.Diagnostics.DebuggerBrowsableState.Never)]
    public string Value { get; }

    private ApiKey(string value) => Value = value;

    /// <summary>붙여 넣을 때 딸려 온 앞뒤 공백은 버린다. 비었거나, 너무 길거나, 헤더에 실을 수 없는 문자가 있으면 null.</summary>
    public static ApiKey? Parse(string text)
    {
        var trimmed = text.Trim();
        return trimmed.Length is > 0 and <= MaxLength && trimmed.All(c => c is >= '\x21' and <= '\x7E') ? new ApiKey(trimmed) : null;
    }

    public override string ToString() => "ApiKey(가림)";
}
