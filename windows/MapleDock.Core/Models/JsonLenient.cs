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

    public static int LenientInt(this JsonElement json, string name)
    {
        if (!json.TryGetProperty(name, out var value) || value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined) return 0;
        if (value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number)) return number;
        if (value.ValueKind == JsonValueKind.String)
        {
            var text = value.GetString()?.Trim();
            if (!string.IsNullOrEmpty(text) && int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed))
            {
                return parsed;
            }
        }
        return 0;
    }

    public static int PercentInt(this JsonElement json, string name)
    {
        if (!json.TryGetProperty(name, out var value) || value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined) return 0;
        if (value.ValueKind == JsonValueKind.Number)
        {
            if (value.TryGetInt32(out var number)) return number;
            if (value.TryGetDouble(out var d) && double.IsFinite(d)) return (int)Math.Round(d);
        }
        if (value.ValueKind == JsonValueKind.String)
        {
            var cleaned = value.GetString()?.Trim().Replace("%", "", StringComparison.Ordinal);
            if (string.IsNullOrEmpty(cleaned)) return 0;
            if (int.TryParse(cleaned, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed)) return parsed;
            if (double.TryParse(cleaned, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) && double.IsFinite(d))
            {
                return (int)Math.Round(d);
            }
        }
        return 0;
    }

    public static string StringOrInt(this JsonElement json, string name, string fallback = "")
    {
        if (!json.TryGetProperty(name, out var value)) return fallback;
        if (value.ValueKind == JsonValueKind.String && value.GetString() is { } text) return text;
        if (value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var num)) return num.ToString(CultureInfo.InvariantCulture);
        return fallback;
    }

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
