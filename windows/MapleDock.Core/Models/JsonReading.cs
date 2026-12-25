using System.Globalization;
using System.Text.Json;

namespace MapleDock.Core.Models;

/// <summary>응답을 읽는 규칙. 형식이 어긋나면 모두 <see cref="JsonException"/> 으로 알린다.</summary>
internal static class JsonReading
{
    public static T Parse<T>(byte[] body, Func<JsonElement, T> read)
    {
        using var document = JsonDocument.Parse(body);
        try
        {
            return read(document.RootElement);
        }
        catch (InvalidOperationException)
        {
            // 짝이 없는 서로게이트처럼 글자로 바꿀 수 없는 값은 꺼낼 때에야 드러난다.
            throw new JsonException("글자로 바꿀 수 없는 값");
        }
    }

    /// <summary>풀리지 않으면 비워 둔다.</summary>
    public static T? ParseOrDefault<T>(byte[] body, Func<JsonElement, T> read)
    {
        try
        {
            return Parse(body, read);
        }
        catch (JsonException)
        {
            return default;
        }
    }

    /// <summary>비어 온 값은 정상이라 항목까지는 보지 않는다.</summary>
    public static bool IsObject(byte[] body)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            return document.RootElement.ValueKind == JsonValueKind.Object;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    public static string Text(this JsonElement element, string name) =>
        element.OptionalText(name) ?? throw Missing(name);

    public static string? OptionalText(this JsonElement element, string name) => element.Find(name) switch
    {
        null => null,
        { ValueKind: JsonValueKind.String } value => value.GetString(),
        _ => throw new JsonException($"{name}: 글자가 아닌 값"),
    };

    public static int Integer(this JsonElement element, string name) =>
        element.OptionalInteger(name) ?? throw Missing(name);

    public static int? OptionalInteger(this JsonElement element, string name) => element.Find(name) switch
    {
        null => null,
        { ValueKind: JsonValueKind.Number } value when value.TryGetInt32(out var number) => number,
        _ => throw new JsonException($"{name}: 정수가 아닌 값"),
    };

    /// <summary>게임에 나올 수 없는 크기라 이보다 크면 받지 않는다.</summary>
    internal const int FlexibleLimit = 1_000_000_000;

    /// <summary>같은 뜻의 수치가 항목에 따라 숫자로도, 숫자 문자열로도 온다. 값이 없거나 빈 글자면 null.</summary>
    public static int? FlexibleInteger(this JsonElement element, string name)
    {
        int? number = element.Find(name) is { ValueKind: JsonValueKind.String } value
            ? value.GetString() is { Length: > 0 } text
                ? int.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var parsed)
                    ? parsed
                    : throw new JsonException($"{name}: 정수가 아닌 값")
                : null
            : element.OptionalInteger(name);
        return number is null or (>= -FlexibleLimit and <= FlexibleLimit) ? number : throw new JsonException($"{name}: 너무 큰 값");
    }

    public static Uri? OptionalUri(this JsonElement element, string name) =>
        Uri.TryCreate(element.OptionalText(name), UriKind.Absolute, out var uri) ? uri : null;

    public static JsonElement? OptionalObject(this JsonElement element, string name) => element.Find(name);

    public static List<T> Items<T>(this JsonElement element, string name, Func<JsonElement, T> read) =>
        element.OptionalItems(name, read) ?? throw Missing(name);

    /// <summary>목록이 없거나 null 이면 null. null 인 항목은 뺀다.</summary>
    public static List<T>? OptionalItems<T>(this JsonElement element, string name, Func<JsonElement, T> read) => element.Find(name) switch
    {
        null => null,
        { ValueKind: JsonValueKind.Array } value => value.EnumerateArray().Where(item => item.ValueKind != JsonValueKind.Null).Select(read).ToList(),
        _ => throw new JsonException($"{name}: 목록이 아닌 값"),
    };

    /// <summary>null 로 온 것은 빈 것이고, 이름이 아예 없으면 형식이 다른 것이다.</summary>
    public static JsonElement? Present(this JsonElement element, string name) =>
        element.Find(name) ?? (element.TryGetProperty(name, out _) ? (JsonElement?)null : throw Missing(name));

    /// <summary>null 이면 비우고, 이름이 아예 없으면 형식이 다른 것이다.</summary>
    public static List<T> PresentItems<T>(this JsonElement element, string name, Func<JsonElement, T> read) =>
        element.Present(name) is null ? [] : element.Items(name, read);

    private static JsonElement? Find(this JsonElement element, string name)
    {
        if (element.ValueKind != JsonValueKind.Object) throw new JsonException($"{name}: 묶음이 아닌 곳에서 찾음");
        return element.TryGetProperty(name, out var value) && value.ValueKind != JsonValueKind.Null ? value : null;
    }

    private static JsonException Missing(string name) => new($"{name}: 값이 없음");
}
