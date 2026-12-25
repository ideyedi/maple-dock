using System.Globalization;
using System.Text.Json;

namespace MapleDock.Core.Models;

/// <summary>실제 Open API 응답의 느슨한 형식(`""`, `"5%"`, 숫자/문자열 혼용, 불리언 문자열 등)을 읽는 공용 도우미.</summary>
internal static class JsonLenient
{
    public static Uri? OptionalNonEmptyUri(this JsonElement json, string name)
    {
        var text = json.OptionalText(name);
        return string.IsNullOrWhiteSpace(text) ? null : Uri.TryCreate(text, UriKind.Absolute, out var uri) ? uri : null;
    }

    /// <summary>비었거나 정수가 아니면 0.</summary>
    public static int LenientInt(this JsonElement json, string name) =>
        json.LenientNumber(name) is { } number && double.IsInteger(number) ? (int)number : 0;

    /// <summary>`"5%"` 처럼 오는 수치. 소수는 반올림하고, 비었거나 숫자가 아니면 0.</summary>
    public static int PercentInt(this JsonElement json, string name) => (int)Math.Round(json.LenientNumber(name) ?? 0);

    /// <summary>게임에 나올 수 없는 크기는 다른 수치와 같이 오류로 본다. 0 으로 바꾸면 틀린 값이 조용히 보인다.</summary>
    private static double? LenientNumber(this JsonElement json, string name)
    {
        if (!json.TryGetProperty(name, out var value)) return null;
        double number;
        if (value.ValueKind == JsonValueKind.Number)
        {
            number = value.GetDouble();
        }
        else if (value.ValueKind != JsonValueKind.String
            || !double.TryParse(value.GetString()!.Replace("%", "", StringComparison.Ordinal), NumberStyles.Float, CultureInfo.InvariantCulture, out number)
            || double.IsNaN(number))
        {
            return null;
        }
        return Math.Abs(number) <= JsonReading.FlexibleLimit ? number : throw new JsonException($"{name}: 너무 큰 값");
    }

    public static string StringOrInt(this JsonElement json, string name, string fallback = "")
    {
        if (!json.TryGetProperty(name, out var value)) return fallback;
        if (value.ValueKind == JsonValueKind.String && value.GetString() is { } text) return text;
        if (value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var num)) return num.ToString(CultureInfo.InvariantCulture);
        return fallback;
    }

    /// <summary>글자로도 숫자로도 오는 값을 온 그대로. 없으면 빈칸.</summary>
    public static string FlexibleText(this JsonElement json, string name) => json.OptionalObject(name) switch
    {
        null => "",
        { ValueKind: JsonValueKind.String } value => value.GetString()!,
        { ValueKind: JsonValueKind.Number } value => value.GetRawText(),
        _ => throw new JsonException($"{name}: 글자가 아닌 값"),
    };

    /// <summary>항목의 이름. null 이면 빈칸이고, 이름이 아예 없으면 형식이 다른 것이다.</summary>
    public static string PresentText(this JsonElement json, string name) => json.Present(name) is null ? "" : json.FlexibleText(name);

    /// <summary>적용 중인 프리셋 번호(1~3). 다른 값이면 모르는 것으로 본다.</summary>
    public static int? PresetNumber(this JsonElement json, string name) => json.LenientInt(name) is >= 1 and <= 3 and var number ? number : null;

    public static bool? Flag(this JsonElement json, string name)
    {
        if (!json.TryGetProperty(name, out var value) || value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined) return null;
        if (value.ValueKind == JsonValueKind.True) return true;
        if (value.ValueKind == JsonValueKind.False) return false;
        if (value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var num)) return num != 0;
        if (value.ValueKind == JsonValueKind.String)
        {
            return value.GetString()?.Trim().ToLowerInvariant() switch
            {
                "true" or "1" or "y" or "yes" => true,
                "false" or "0" or "n" or "no" => false,
                _ => null,
            };
        }
        return null;
    }
}
