using System.Globalization;
using System.Text.Json;

namespace MapleDock.Core.Models;

/// <summary>응답을 읽는 규칙. 형식이 어긋나면 모두 <see cref="JsonException"/> 으로 알린다.</summary>
internal static class JsonReading
{
    public static T Parse<T>(byte[] body, Func<JsonElement, T> read)
    {
        using var document = JsonDocument.Parse(body);
        return read(document.RootElement);
    }

    public static string Text(this JsonElement element, string name) =>
        element.OptionalText(name) ?? throw Missing(name);

    public static string? OptionalText(this JsonElement element, string name) => element.Find(name) switch
    {
        null => null,
        { ValueKind: JsonValueKind.String } value => value.GetString(),
        _ => throw new JsonException($"{name}: 글자가 아닌 값"),
    };

    public static long Integer(this JsonElement element, string name) =>
        element.OptionalInteger(name) ?? throw Missing(name);

    public static long? OptionalInteger(this JsonElement element, string name) => element.Find(name) switch
    {
        null => null,
        { ValueKind: JsonValueKind.Number } value when value.TryGetInt64(out var number) => number,
        _ => throw new JsonException($"{name}: 정수가 아닌 값"),
    };

    /// <summary>같은 뜻의 수치가 항목에 따라 숫자로도, 숫자 문자열로도 온다. 값이 없으면 null.</summary>
    public static int? FlexibleInteger(this JsonElement element, string name)
    {
        if (element.Find(name) is not { ValueKind: JsonValueKind.String } value) return (int?)element.OptionalInteger(name);
        return int.TryParse(value.GetString(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var number)
            ? number
            : throw new JsonException($"{name}: 정수가 아닌 값");
    }

    public static Uri? OptionalUri(this JsonElement element, string name) =>
        Uri.TryCreate(element.OptionalText(name), UriKind.Absolute, out var uri) ? uri : null;

    public static JsonElement? OptionalObject(this JsonElement element, string name) => element.Find(name);

    public static List<T> Items<T>(this JsonElement element, string name, Func<JsonElement, T> read) =>
        element.OptionalItems(name, read) ?? throw Missing(name);

    /// <summary>목록이 없거나 null 이면 null.</summary>
    public static List<T>? OptionalItems<T>(this JsonElement element, string name, Func<JsonElement, T> read) => element.Find(name) switch
    {
        null => null,
        { ValueKind: JsonValueKind.Array } value => value.EnumerateArray().Select(read).ToList(),
        _ => throw new JsonException($"{name}: 목록이 아닌 값"),
    };

    private static JsonElement? Find(this JsonElement element, string name)
    {
        if (element.ValueKind != JsonValueKind.Object) throw new JsonException($"{name}: 묶음이 아닌 곳에서 찾음");
        return element.TryGetProperty(name, out var value) && value.ValueKind != JsonValueKind.Null ? value : null;
    }

    private static JsonException Missing(string name) => new($"{name}: 값이 없음");
}
