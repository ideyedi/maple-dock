using System.Text;
using System.Text.Json;
using MapleDock.Core.Models;
using MapleDock.Core.Storage;

namespace MapleDock.Core.OpenApi;

/// <param name="Count">어느 키인지 모르는 횟수. 키마다 세기 전에 저장했거나 키를 정하지 않고 센 것이다.</param>
public sealed record DailyUsage(GameDate Day, int Count)
{
    /// <summary>키마다 쓴 횟수. 키 대신 이름표(SHA-256)로 적는다.</summary>
    public IReadOnlyDictionary<string, int> ByKey { get; init; } = new Dictionary<string, int>();
}

/// <summary>앱을 껐다 켜도 그날 쓴 횟수가 이어지게 한다.</summary>
public interface ICallUsageStore
{
    DailyUsage? Load();
    void Save(DailyUsage usage);
}

public sealed class FileCallUsageStore(string path) : ICallUsageStore
{
    // 요청마다 읽으므로 한 번 읽은 뒤에는 들고 있는다.
    private DailyUsage? cached;

    public DailyUsage? Load() => cached ??= Read();

    public void Save(DailyUsage usage)
    {
        // 파일에 쓰지 못해도 켜 둔 동안에는 들고 있는 값으로 센다.
        cached = usage;
        var byKey = "{" + string.Join(',', usage.ByKey.Select(item => $"\"{item.Key}\":{item.Value}")) + "}";
        SafeFile.TryWrite(path, Encoding.UTF8.GetBytes($$"""{"day":"{{usage.Day}}","count":{{usage.Count}},"byKey":{{byKey}}}"""));
    }

    private DailyUsage? Read()
    {
        if (!File.Exists(path)) return null;
        try
        {
            return JsonReading.Parse(File.ReadAllBytes(path), json =>
                GameDate.Parse(json.Text("day")) is { } day ? new DailyUsage(day, json.Integer("count")) { ByKey = ReadByKey(json) } : null);
        }
        catch (JsonException)
        {
            // 깨진 파일은 없는 것으로 본다. 잠겨서 읽지 못한 것은 덮어쓰지 않게 오류로 둔다.
            return null;
        }
    }

    private static Dictionary<string, int> ReadByKey(JsonElement json)
    {
        Dictionary<string, int> counts = [];
        if (json.OptionalObject("byKey") is not { } byKey) return counts;
        foreach (var item in byKey.EnumerateObject()) counts[item.Name] = byKey.Integer(item.Name);
        return counts;
    }
}
